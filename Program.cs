using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Savepoint;

static class Program
{
    [STAThread]
    static void Main(string[] args) {
        ApplicationConfiguration.Initialize();
        Application.Run(new Client(args));
    }
}

sealed class Client : Form
{
    const string AppSite="https://savepoint.local/";
    static readonly string Notices=Path.Combine(AppContext.BaseDirectory,"THIRD-PARTY-NOTICES.txt");
    static readonly string VersionLabel=typeof(Client).Assembly.GetName().Version!.ToString(3);
    readonly WebView2 view=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(255,213,74)};
    readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Savepoint");
    readonly JsonSerializerOptions json=new(JsonSerializerDefaults.Web);
    Repository repo=null!;
    bool running,refreshing,closeAfterRefresh;
    Process? login;
    readonly string[] arguments;
    string Recent=>Path.Combine(home,"recent.json");
    List<string> recent=[];
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wp, int lp);
    public Client(string[] args) {
        arguments=args;
        Text="SAVEPOINT";
        FormBorderStyle=FormBorderStyle.None;
        BackColor=Color.FromArgb(255,213,74);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        var screen=Screen.PrimaryScreen!.WorkingArea;
        ClientSize=new Size(Math.Min(1200,screen.Width-48), Math.Min(800,screen.Height-38));
        MinimumSize=new Size(820,565);
        Controls.Add(view);
        if (args.Contains("--preview")) {
            home=Path.Combine(Path.GetTempPath(),"SavepointPreview-"+Guid.NewGuid().ToString("N"));
            ClientSize=new Size(1200,800);
        }
        Shown+=async (_,_)=> {
            try {await Init();}
            catch(Exception ex) when(arguments.Contains("--preview")) {
                File.WriteAllText("preview-error.txt",ex.ToString());Environment.ExitCode=1;Close();
            }
            catch(WebView2RuntimeNotFoundException) {
                OfferDownload("Microsoft Edge WebView2 Runtime","https://developer.microsoft.com/microsoft-edge/webview2/");
            }
            catch(Exception ex) {MessageBox.Show(this,ex.Message,"Could not open SAVEPOINT");Close();}
        };
        FormClosing+=(_,e)=>{
            if(!running || e.CloseReason!=CloseReason.UserClosing)return;
            e.Cancel=true;
            // A background scan can overlap the close button or the last preview frame.
            if(refreshing)closeAfterRefresh=true;
        };
    }
    void OfferDownload(string dependency,string url) {
        if(MessageBox.Show(this,$"SAVEPOINT needs {dependency}. Install it and reopen SAVEPOINT.\n\nOpen the download page?",
            "Set up SAVEPOINT",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
        Close();
    }
    void Zoom() {
        MaximizedBounds=Screen.FromControl(this).WorkingArea;
        WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
    }
    async Task Init() {
        Directory.CreateDirectory(home);
        try {await Commands.Git(home,"--version");}
        catch(System.ComponentModel.Win32Exception ex) when(ex.NativeErrorCode==2 && !arguments.Contains("--preview")){
            OfferDownload("Git for Windows on your PATH","https://git-scm.com/downloads/win");
            return;
        }
        if(File.Exists(Recent)) {
            try {recent=JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Recent))??[];}catch(JsonException){}
        }
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(home,"WebView"));
        await view.EnsureCoreWebView2Async(env);
        var web=view.CoreWebView2;
        Commands.Log=entry=>web.PostWebMessageAsJson(JsonSerializer.Serialize(new {op="command",entry},json));
        web.Settings.AreDefaultContextMenusEnabled=false;
        web.Settings.AreDevToolsEnabled=false;
        web.Settings.IsZoomControlEnabled=false;
        web.Settings.AreBrowserAcceleratorKeysEnabled=false;
        web.Settings.IsStatusBarEnabled=false;
        web.SetVirtualHostNameToFolderMapping("savepoint.local",Path.Combine(AppContext.BaseDirectory,"ui"),CoreWebView2HostResourceAccessKind.Deny);
        web.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=AppSite+"index.html";
        web.NewWindowRequested+=(_,e)=>e.Handled=true;
        web.WebMessageReceived+=async (_,e)=>{
            if (e.Source!=AppSite+"index.html") return;
            using var doc=JsonDocument.Parse(e.WebMessageAsJson);
            var m=doc.RootElement;
            string Field(string key)=>m.TryGetProperty(key,out var v)?v.GetString()??"":"";
            var op=Field("op");
            switch(op){
                case "close": Close();return;
                case "min":WindowState=FormWindowState.Minimized;return;
                case "zoom":Zoom();return;
                case "drag":ReleaseCapture();SendMessage(Handle,0xA1,2,0);return;
                case "size":if(WindowState==FormWindowState.Normal && int.TryParse(Field("value"),out var edge) && edge>=10 && edge<=17) {ReleaseCapture();SendMessage(Handle,0xA1,edge,0);}return;
            }
            if(running) return;
            running=true;
            refreshing=op=="refresh";
            try {
                var result=await Act(op,Field("id"),Field("value"));
                web.PostWebMessageAsJson(JsonSerializer.Serialize(new {op,result},json));
            } catch (DivergedException) {
                web.PostWebMessageAsJson(JsonSerializer.Serialize(new {op,result=new {diverged=true}},json));
            } catch (Exception ex) {
                web.PostWebMessageAsJson(JsonSerializer.Serialize(new {op,error=Commands.Clean(ex.Message)},json));
            } finally {
                running=refreshing=false;
                if(closeAfterRefresh)Close();
            }
        };
        web.Navigate(AppSite+"index.html");
        if (arguments.Contains("--preview")) await Preview(web);
    }

    async Task Preview(CoreWebView2 web) {
        for(int i=0;i<120;i++) {
            await Task.Delay(250);
            if(await web.ExecuteScriptAsync("document.body?.dataset.ready")=="\"yes\"")break;
        }
        async Task Snap(string name) {
            await Task.Delay(500);
            using var file=File.Create(Path.Combine(Environment.CurrentDirectory,name+".png"));
            await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        }
        async Task Click(string script) {
            await web.ExecuteScriptAsync(script);
            await Task.Delay(180);
            for(int i=0;i<160 && running;i++)await Task.Delay(150);
        }
        if(repo==null || !repo.Practice || !repo.Root.StartsWith(home+Path.DirectorySeparatorChar)) {Close();return;}
        await Snap("preview");
        if(File.Exists(Notices)){
            if(!File.Exists(GitHubCli.Bundled)||GitHubCli.Find()!=GitHubCli.Bundled)
                throw new Exception("GitHub CLI is missing from the release.");
            // Exercise a first launch without touching the tester's GitHub account.
            Environment.SetEnvironmentVariable("GH_CONFIG_DIR",Path.Combine(home,"empty-gh"));
            Environment.SetEnvironmentVariable("GH_TOKEN",null);
            Environment.SetEnvironmentVariable("GITHUB_TOKEN",null);
            // Start the same login executable without requesting a device code.
            var probe=GitHubCli.Login(home,GitHubCli.Bundled);
            probe.ArgumentList.Add("--help");
            probe.CreateNoWindow=true;
            probe.RedirectStandardInput=probe.RedirectStandardOutput=probe.RedirectStandardError=true;
            await Commands.Run(probe);
            await Click("$('#connection').click()");
            if(await web.ExecuteScriptAsync("!!$('#signIn')")!="true")throw new Exception("GitHub sign-in unavailable.");
            await Snap("github-setup");
            await Click("dialog.close()");
            await Click("credits();$('#notices').click()");
            if(await web.ExecuteScriptAsync("document.querySelector('#panel pre')?.textContent.includes('Microsoft.Web.WebView2')")!="true")
                throw new Exception("Could not read the bundled notices.");
            await Click("dialog.close()");
        }
        await Click("$('#settings').click();$('#night').click();dialog.close()");
        await Snap("night");
        await Click("$('#links').click()");
        await Snap("linked-projects");
        await Click("dialog.close();$('#backpack').click()");
        await Click("$('#packName').value='Meadow sketches';$('#packName').oninput();$('#packNow').click()");
        await Click("$('#backpack').click()");
        await Snap("backpack");
        await Click("$('.pocket').click();$('#unpackNow').click()");
        if((await repo.Scan()).Parts.Sum(p=>p.Files.Count)!=11 || (await repo.Backpack()).Length>0)
            throw new Exception("Backpack round trip failed.");
        await Click("$('#profile').click();$('#playerName').value='Pierre';$('#gallery button:nth-child(9)').click()");
        await Snap("profile");
        await Click("$('#roll').click();$('#playerName').value='Trail Rider';$('#applyProfile').click()");
        var chosen=await web.ExecuteScriptAsync("$('#avatar img').src");
        web.Reload();
        await Task.Delay(450);
        for(int i=0;i<120;i++) {
            if(await web.ExecuteScriptAsync("document.body?.dataset.ready")=="\"yes\"")break;
            await Task.Delay(250);
        }
        if(await web.ExecuteScriptAsync("document.querySelector('#profile > span')?.textContent")!="\"Trail Rider\"" ||
           await web.ExecuteScriptAsync("document.querySelector('#avatar img')?.src")!=chosen ||
           await Commands.Git(repo.Root,"config","user.name")!="Pierre")throw new Exception("Profile persistence check failed.");
        await Snap("profile-saved");
        if(await web.ExecuteScriptAsync("document.documentElement.classList.contains('night')")!="true")
            throw new Exception("Theme persistence check failed.");
        await Click("$('#settings').click();$('#night').click();dialog.close()");
        await Click("$('#profile').click();$('#playerName').value='';$('#previous').click();$('#classic').click();$('#applyProfile').click()");
        await Click("$('#review').click();$('#pickNone').click();document.querySelectorAll('.fileItem input')[0].click();document.querySelectorAll('.fileItem input')[8].click()");
        await Snap("review");
        await Click("$('#pickDone').click();$('#consoleToggle').click();$('#emptyLog').click();$('#message').value='Plan the mountain trail';$('#save').click()");
        await Snap("console");
        await Click("$('#consoleToggle').click();$('#review').click();$('#pickAll').click();$('#pickDone').click();$('#message').value='Add the meadow and summit paths';$('#save').click()");
        await Snap("saved");
        ClientSize=new Size(835,580);
        await Snap("compact");
        ClientSize=new Size(1200,800);
        await Click("$('#history').click()");
        await Snap("history");
        await Click("dialog.close()");
        // Create isolated local branches and exercise the preferred rebase flow.
        var trail=Path.Combine(repo.Root,"Notes.txt");
        await Commands.Git(repo.Root,"switch","-c","sunset");
        File.WriteAllText(trail,"Trail to the summit\n\nMeet at the bridge.\nPack a lantern for the way home.\n");
        await repo.Save("Evening plan");
        await Commands.Git(repo.Root,"switch","main");
        File.WriteAllText(trail,"Trail to the summit\n\nMeet at the meadow.\nPack a picnic for the way home.\n");
        await repo.Save("Morning plan");
        await Commands.Git(repo.Root,"push","origin","sunset:main");
        await Click("request('update')");
        await Snap("rebase");
        await Click("$('#panel button.action').click()");
        await Click("request('refresh')");
        await Click("if(!dialog.open)$('#save').click();$('#panel button').click()");
        await Snap("conflicts");
        await Click("$('#editByHand').click();$('#mergeText').value='Meet at the meadow.\\nPack a lantern for the way home.\\n';$('#mergeText').oninput()");
        await Snap("edit-merge");
        await Click("$('.mergeActions .action').click()");
        await Snap("review-merge");
        await Click("$('.mergeActions .action').click()");
        await Click("$('#panel button.action').click()");
        if(!(await Commands.Git(repo.Root,"show","HEAD:Notes.txt")).Contains("lantern") ||
           !(await Commands.Git(repo.Root,"show","HEAD:Notes.txt")).Contains("meadow") ||
           await Commands.Git(repo.Root,"rev-parse","HEAD^")!=await Commands.Git(repo.Root,"rev-parse","sunset"))
            throw new Exception("Rebase UI check failed.");
        await Snap("merged");
        await Click("$('#history').click()");
        await Click("$('.fileChange').click()");
        await Snap("history-diff");
        await Click("$('.diffNav button').click();$('.undoSave').click()");
        await Snap("undo");
        await Click("$('#keepChanges').click()");
        if(await Commands.Git(repo.Root,"rev-parse","HEAD")!=await Commands.Git(repo.Root,"rev-parse","sunset") ||
            !File.ReadAllText(trail).Contains("meadow"))throw new Exception("Undo did not preserve files.");
        await repo.Save("Combine trail plans");
        await Click("request('refresh')");
        await Click("$('#history').click()");
        await Click("document.querySelectorAll('.point')[1].click()");
        await Click("$('.fileChange').click()");
        await Click("$('.restoreFile').click();$('#confirmRestore').click()");
        if(!File.ReadAllText(trail).Contains("bridge"))throw new Exception("Individual restore did not apply.");
        await Snap("restored");
        await Click("$('#settings').click();$('#night').click();dialog.close();$('#history').click()");
        await Click("$('.timeMachine').click()");
        await Click("$('#findFile').value='Notes.txt';$('#findFile').oninput();$('.browseList button').click()");
        await Snap("time-machine");
        if(await web.ExecuteScriptAsync("document.querySelectorAll('.point').length")!="3")throw new Exception("File timeline did not open.");
        File.AppendAllText(trail,"Take the lantern to camp.\n");
        await Click("dialog.close();$('#amend').click()");
        await Snap("amend");
        await Click("$('#save').click();$('#confirmSave').click()");
        if(await Commands.Git(repo.Root,"log","-1","--format=%s")!="Combine trail plans"||
           !(await Commands.Git(repo.Root,"show","HEAD:Notes.txt")).Contains("lantern to camp"))throw new Exception("Amend failed.");
        await Click("$('#history').click()");
        await Click("$('.historyEnd button').click()");
        await Click("$('#panel textarea').value='Lantern walk';$('#panel textarea').oninput();$('#panel .action').click()");
        if(await Commands.Git(repo.Root,"log","-1","--format=%s")!="Lantern walk")throw new Exception("Description edit failed.");
        File.WriteAllText(Path.Combine(repo.Root,"Map [summer].tmp"),"Scratch");
        await Click("request('refresh')");
        await Click("$('#review').click();$('.fileItem button').click()");
        await Click("$('#ignoreFile').click()");
        await Snap("ignore");
        await Click("$('#confirmIgnore').click()");
        if(await Commands.Git(repo.Root,"check-ignore","Map [summer].tmp")=="")throw new Exception("Ignore failed.");
        await Snap("tools-verified");
        Close();
    }

    string? Folder(string title) {
        using var dialog=new FolderBrowserDialog {UseDescriptionForTitle=true,Description=title};
        return dialog.ShowDialog(this)==DialogResult.OK?dialog.SelectedPath:null;
    }
    object State(string note="")=>new {state=repo.Current,recent,note,version=VersionLabel,hasNotices=File.Exists(Notices)};
    async Task<object> Open(Repository next) {
        await next.Scan();
        repo=next;
        recent.RemoveAll(x=>x.Equals(next.Root,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(x));
        recent.Insert(0,next.Root);
        recent=recent.Take(8).ToList();
        File.WriteAllText(Recent,JsonSerializer.Serialize(recent));
        return State();
    }

    async Task<object> GitHub(bool signIn) {
        var cli=GitHubCli.Find();
        if(cli==null)return new {missing=true};
        try {
            if(login is { HasExited:false })return new {signingIn=true};
            if(signIn){
                var process=Process.Start(GitHubCli.Login(home,cli));
                if(process==null)return new {missing=true};
                login=process;
                _=WatchLogin(process);
                return new {signingIn=true};
            }
            var user=await Commands.Account(home,cli);
            var items=user==""?"[]":await GitHubCli.Query(home,cli,"repo","list","--limit","80","--json","nameWithOwner,isPrivate");
            return new {user,items=JsonSerializer.Deserialize<JsonElement>(items)};
        } catch(System.ComponentModel.Win32Exception) {
            return new {missing=true};
        } catch(CommandFailure) {
            return new {unreachable=true};
        }
    }

    async Task WatchLogin(Process process) {
        try {
            await process.WaitForExitAsync();
            if(!IsDisposed && !Disposing && login==process)
                view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new {op="loginFinished",success=process.ExitCode==0}));
        } finally {
            if(login==process)login=null;
            process.Dispose();
        }
    }

    async Task<object> Act(string op,string id,string value) {
        string practiceRoot=Path.Combine(home,"Practice","Yagi");
        Repository Local(string path)=>new(path,path.Equals(practiceRoot,StringComparison.OrdinalIgnoreCase));
        HistoricalRequest HistoryInput()=>JsonSerializer.Deserialize<HistoricalRequest>(value,json)
            ?? throw new Exception("Choose a file or a save.");
        switch(op) {
            case "start":
                if(!arguments.Contains("--preview") && arguments.Length>0 && Directory.Exists(arguments[0])) return await Open(Local(arguments[0]));
                if(recent.Count>0 && Directory.Exists(recent[0])) {
                    try {return await Open(Local(recent[0]));} catch(Exception) {}
                }
                return await Open(await Practice.Create(home));
            case "practice":return await Open(await Practice.Create(home));
            case "open":
                var path=Folder("Open a trusted Git project");
                return path==null?new {cancel=true}:await Open(Local(path));
            case "recent":
                if(!recent.Contains(value))throw new Exception("Choose a recent project.");
                return await Open(Local(value));
            case "github" or "login":return await GitHub(op=="login");
            case "clone":
                var slug=Regex.Replace(value.Trim(),@"^https://github.com/","",RegexOptions.IgnoreCase).TrimEnd('/');
                if(slug.EndsWith(".git"))slug=slug[..^4];
                if(!Regex.IsMatch(slug,@"^[a-zA-Z0-9][\w-]*/[\w.-]+$")||slug.Split('/')[1] is "." or "..")throw new Exception("Enter a GitHub project like owner/project.");
                var parent=Folder("Choose where to download "+slug);
                if(parent==null)return new {cancel=true};
                var target=Path.Combine(parent,slug.Split('/')[1]);
                if(Path.Exists(target)) throw new Exception("That folder already exists. Open it locally or choose another folder.");
                await Commands.Network(parent,"clone","--recurse-submodules","--","https://github.com/"+slug+".git",target);
                return await Open(new Repository(target));
            case "history":return new {items=await repo.History(id,int.TryParse(value,out var skip)?skip:0)};
            case "timeline":return new {items=await repo.Timeline(id,JsonSerializer.Deserialize<FileQuery>(value,json)!)};
            case "fileNames":return new {files=await repo.FileNames(id)};
            case "tracked":return new {tracked=await repo.IsTracked(id,value)};
            case "backpack":return new {items=await repo.Backpack()};
            case "links":return new {items=await repo.Links()};
            case "lastSave":
                var main=repo.Current.Parts[0];
                if(main.Head==""||!await repo.LocalTip("",main.Head))
                    throw new Exception("Only the latest local save can be updated.");
                return new {item=(await repo.History("")).First()};
            case "description":
                if(!await repo.LocalTip("",value))throw new Exception("Choose the latest local save.");
                return new {text=await Commands.Git(repo.Root,"log","-1","--format=%B",value,"--")};
            case "details":return new {detail=await repo.Details(id,value),local=await repo.LocalTip(id,value)};
            case "historicalDiff":return new {text=await repo.PreviewChange(id,HistoryInput())};
            case "diff":return new {text=await repo.Diff(id,value)};
            case "compare":return await repo.Compare(id,value);
            case "link":
                var url=value switch {
                    "githubCli"=>"https://cli.github.com/",
                    "goat"=>"https://opengameart.org/content/mountain-goat-sprites",
                    "license"=>"https://creativecommons.org/licenses/by/4.0/",
                    "kenney"=>"https://kenney.nl/assets/pixel-platformer",
                    "avatars"=>"https://www.dicebear.com/styles/pixel-art/",
                    "mountains"=>"https://opengameart.org/content/background-clouds-and-mountains-parallax",
                    _=>repo.Current.Parts[0].Github};
                if(url!=null)Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
                return new {};
            case "notices":return new {text=await File.ReadAllTextAsync(Notices)};
            case "folder":
                Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={repo.Root}});
                return new {};
        }
        async Task<string> SaveSelection(){
            var req=JsonSerializer.Deserialize<SaveRequest>(value,json)??throw new Exception("Choose files first.");
            return await repo.Save(req.Message,req.Files??[],req.Amend,req.Prepare);
        }
        string note=op switch {
            "save"=>await SaveSelection(),
            "renameSave"=>await repo.RenameSave(id,value),
            "ignore"=>await repo.Ignore(id,JsonSerializer.Deserialize<IgnoreChoice>(value,json)!),
            "pack"=>await repo.Pack(value),
            "unpack" or "discardPack"=>await repo.Unpack(JsonSerializer.Deserialize<Pocket[]>(value,json)!,op=="discardPack"),
            "prepare"=>await repo.Prepare(id,value),
            "loadLinks"=>await repo.LoadLinks(),
            "restore"=>await repo.Restore(id,HistoryInput()),
            "undo"=>await repo.Undo(id,HistoryInput()),
            "cancelUndo"=>await repo.CancelUndo(id),
            "resolve"=>await repo.Resolve(id,JsonSerializer.Deserialize<Choice>(value,json)!),
            "finish"=>await repo.Finish(id),
            "combine"=>await repo.Update(value=="merge"?UpdateMode.Merge:UpdateMode.Rebase),
            "abortRebase"=>await repo.AbortRebase(id),
            "share"=>await repo.Share(),
            "connect"=>await repo.Connect(value),
            "update"=>await repo.Update(),
            "switch" or "create"=>await repo.Version(id,value,op=="create"),
            "refresh"=>"",
            _=>throw new Exception("Unsupported action.")
        };
        await repo.Scan();
        return State(note);
    }
}
