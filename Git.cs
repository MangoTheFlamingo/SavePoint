using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Savepoint;

record Change(string Path, string Kind);
record Pick(string Id, string Path);
record SaveRequest(string Message, Pick[] Files,string Amend="",bool Prepare=false);
enum UpdateMode { Ask, Rebase, Merge }
record Part(string Id, string Name, string Branch, string Head, string[] Branches,
    List<Change> Files, bool Missing, bool Conflict, bool Linked, string? Github, int Ahead, int Behind,
    bool Merging=false, bool Rebasing=false, bool Reverting=false, bool Unpacking=false);
record Project(string Root, string Name, List<Part> Parts, bool Practice, string User,bool CanAmend=false);
sealed class CommandFailure(int code,string message) : Exception(message) {
    public int ExitCode {get;}=code;
}

static class GitHubCli
{
    public static string Bundled=>Path.Combine(AppContext.BaseDirectory,"github-cli","gh.exe");

    public static string? Find() => FindIn(Bundled,[
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"GitHub CLI"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","GitHub CLI"),
        ..(Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)
    ]);

    // Avoid looking for executables in a project or the current working directory.
    internal static string? FindIn(string bundled,IEnumerable<string> locations) {
        if(File.Exists(bundled))return bundled;
        foreach(var entry in locations) {
            var folder=entry.Trim().Trim('"');
            if(!Path.IsPathFullyQualified(folder))continue;
            var candidate=Path.Combine(folder,"gh.exe");
            if(File.Exists(candidate))return candidate;
        }
        return null;
    }

    public static ProcessStartInfo Login(string dir,string cli) {
        var info=new ProcessStartInfo(cli) {
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=false,
            ArgumentList={"auth","login","--hostname","github.com","--git-protocol","https","--web","--skip-ssh-key"}
        };
        // A bundled helper lives in a versioned extraction folder. Never let
        // login register that temporary path in the user's global Git config.
        info.Environment["GIT_CONFIG_GLOBAL"]=Path.Combine(dir,"github-login.gitconfig");
        info.Environment.Remove("GH_PROMPT_DISABLED");
        return info;
    }

    public static Task<string> Query(string dir,string cli,params string[] args) {
        var info=Commands.Start(dir,cli,args);
        info.Environment["GH_HOST"]="github.com";
        return Commands.Run(info);
    }

    internal static string Helper(string path) {
        // Git runs ! helpers through sh. Quote the whole path, including apostrophes.
        var quoted=path.Replace('\\','/').Replace("'","'\\''");
        return "credential.https://github.com.helper=!'"+quoted+"' auth git-credential";
    }
}

static class Commands
{
    public static string Clean(string text) {
        var safe=Regex.Replace(text, @"(?i)(https?://)[^/\s]+@", "$1***@");
        safe=Regex.Replace(safe,@"(?i)\b(?:gh[pousr]_|github_pat_)[\w-]+|(?:authorization:|bearer |[?&](?:token|access_token)=)[^\r\n]*","[hidden]");
        return safe;
    }
    public static Action<object>? Log;
    public static readonly AsyncLocal<bool> Scanning=new();
    static int sequence;
    static string Display(ProcessStartInfo info) {
        var args=info.ArgumentList;
        var parts=new List<string>{Path.GetFileName(info.FileName)};
        for(int i=0;i<args.Count;i++) {
            string arg=args[i];
            if(arg=="-c" && i+1<args.Count && args[i+1].StartsWith("credential.")){i++;continue;}
            if(i>0 && args[i-1]=="-m")arg="[save description]";
            parts.Add(arg.Any(char.IsWhiteSpace)?JsonSerializer.Serialize(arg):arg);
        }
        return Clean(string.Join(" ",parts));
    }
    public static ProcessStartInfo Start(string dir, string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { WorkingDirectory = dir, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GCM_INTERACTIVE"] = "never";
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        info.Environment["LC_ALL"] = "C";
        return info;
    }

    public static async Task<string> Run(ProcessStartInfo info, bool optional = false, int limit = 16_000_000, string? input=null)
    {
        int number=Interlocked.Increment(ref sequence);
        var timer=Stopwatch.StartNew();
        Log?.Invoke(new {number,command=Display(info),folder=Path.GetFileName(info.WorkingDirectory),scan=Scanning.Value});
        int exit=-1;
        try {
            return await Execute(info,optional,limit,input,n=>exit=n);
        } finally {
            Log?.Invoke(new {number,exit,elapsed=timer.ElapsedMilliseconds,optional});
        }
    }
    static async Task<string> Execute(ProcessStartInfo info,bool optional,int limit,string? input,Action<int> exited)
    {
        using var p = Process.Start(info) ?? throw new Exception($"Could not start {info.FileName}.");
        var errors = p.StandardError.ReadToEndAsync();
        using var timer = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var output = new StringBuilder();
        var buf = new char[16384];
        try {
            async Task SendInput() {
                if(input!=null)await p.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(input),timer.Token);
                p.StandardInput.Close();
            }
            var sending=SendInput();
            int count;
            while ((count = await p.StandardOutput.ReadAsync(buf.AsMemory(), timer.Token)) > 0)
                if (output.Length <= limit) output.Append(buf, 0, count);
            await p.WaitForExitAsync(timer.Token);
            exited(p.ExitCode);
            try {await sending;}catch(IOException)when(p.ExitCode!=0){}
        } catch {
            if (!p.HasExited) p.Kill(true);
            throw new Exception("The operation was interrupted. Refresh to see what completed.");
        }
        var err = await errors;
        if (p.ExitCode != 0) {
            if (optional) return "";
            var reason = Clean((err.Length > 0 ? err : output.ToString()).Trim());
            throw new CommandFailure(p.ExitCode,reason.Length == 0 ? $"{Path.GetFileName(info.FileName)} could not finish." : reason[..Math.Min(1800,reason.Length)]);
        }
        if (output.Length > limit) {
            if (limit < 1_000_000) return output.ToString(0,limit) + "\n… Preview shortened.";
            throw new Exception("This project has too many entries to display safely.");
        }
        return output.ToString().TrimEnd('\r','\n');
    }
    public static Task<string> Git(string dir, params string[] args) => Run(Start(dir, "git", args));
    public static Task<string> TryGit(string dir, params string[] args) => Run(Start(dir, "git", args), true);
    public static async Task<string> Account(string dir,string cli) {
        try {return await GitHubCli.Query(dir,cli,"api","user","--jq",".login");}
        catch(CommandFailure ex) when(ex.ExitCode==4 || ex.Message.Contains("HTTP 401")){return "";}
    }
    public static Task<string> Network(string dir, params string[] args) {
        var cli=GitHubCli.Find();
        string[] helper=cli==null?[]:["-c","credential.https://github.com.helper=","-c",GitHubCli.Helper(cli)];
        return Git(dir,[..helper,"-c","protocol.ext.allow=never","-c","push.followTags=false",..args]);
    }
}

sealed partial class Repository(string root, bool practice = false)
{
    public string Root {get;} = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    public bool Practice {get;} = practice;
    public Project Current {get; private set;} = null!;
    string Dir(string id) => Path.GetFullPath(Path.Combine(Root,id));
    Part Get(string id) => Current.Parts.Single(p=>p.Id == id && !p.Missing);
    static string Title(string id) => Path.GetFileName(id);
    static string? Web(string remote) {
        var match=Regex.Match(remote,@"^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)([\w.-]+/[\w.-]+?)(?:\.git)?/?$",RegexOptions.IgnoreCase);
        return match.Success ? "https://github.com/"+match.Groups[1].Value : null;
    }

    public async Task<Project> Scan() {
        Commands.Scanning.Value=true;
        var parts=new List<Part>();
        await Visit("",parts,0);
        if (Practice && parts.Count==3 && parts[1].Name=="ImGui")
            (parts[1],parts[2])=(parts[2],parts[1]);
        var main=parts[0];
        var local=main.Head!="" && main.Branch!="" && parts.Any(p=>p.Files.Count>0) &&
            await Commands.Git(Root,"for-each-ref","--contains="+main.Head,"--format=%(refname)","refs/remotes/")=="";
        Current=new Project(Root,Title(Root),parts,Practice,await Commands.TryGit(Root,"config","user.name"),local);
        return Current;
    }

    async Task Visit(string id,List<Part> parts,int depth) {
        if (depth>16 || parts.Count>=150) throw new Exception("This project has too many linked projects for this prototype.");
        var dir=Dir(id);
        var name=Title(dir);
        if (id!="" && !Path.Exists(Path.Combine(dir,".git"))) {
            parts.Add(new(id,name,"","",[],[],true,false,false,null,0,0)); return;
        }
        var tree=await Commands.TryGit(dir,"rev-parse","--absolute-git-dir","--is-inside-work-tree","--show-prefix");
        var details=tree.Split('\n');
        if (details.Length!=2 || details[1]!="true")
            throw new Exception($"Choose the top-level folder of a Git project. Check that you trust and own {dir}.");
        var status=Commands.Git(dir,"--no-optional-locks","status","--porcelain=v2","--branch","-z","--untracked-files=all","--ignore-submodules=dirty","--no-renames");
        var refs=Commands.Git(dir,"for-each-ref","--format=%(refname:short)","refs/heads/");
        var remote=Commands.TryGit(dir,"remote","get-url","origin");
        var index=File.Exists(Path.Combine(dir,".gitmodules"))?
            Commands.Git(dir,"ls-files","--stage","-z"):Task.FromResult("");
        await Task.WhenAll(status,refs,remote,index);
        var children=(await index).Split('\0').Where(l=>l.StartsWith("160000 ") && l.Contains(" 0\t"))
            .Select(l=>l[(l.IndexOf('\t')+1)..]).ToArray();
        string branch="",head="";
        int ahead=0,behind=0;
        var files=new List<Change>();
        bool conflict=false;
        foreach (var row in (await status).Split('\0',StringSplitOptions.RemoveEmptyEntries)) {
            if (row.StartsWith("# branch.head ")) branch=row[14..].Replace("(detached)","");
            if (row.StartsWith("# branch.oid ")) head=row[13..].Replace("(initial)","");
            if (row.StartsWith("# branch.ab ")) {
                var ab=row.Split(' '); ahead=int.Parse(ab[2]); behind=-int.Parse(ab[3]);
            }
            if (row[0]=='?') files.Add(new(row[2..],"New"));
            if (row[0]=='u') { conflict=true; files.Add(new(row.Split(' ',11)[10],"Conflict")); }
            if (row[0]=='1') {
                var fields=row.Split(' ',9);
                var code=fields[1];
                files.Add(new(fields[8],fields[2][0]=='S'?"Link":code[0]=='D'&&File.Exists(Path.Combine(dir,fields[8]))?"Untrack":
                    code.Contains('D')?"Deleted":code.Contains('A')?"New":"Edited"));
            }
        }
        parts.Add(new(id,name,branch,head,(await refs).Split('\n',StringSplitOptions.RemoveEmptyEntries),
            files.DistinctBy(f=>f.Path).ToList(),false,conflict,(await remote)!="",Web(await remote),ahead,behind,
            File.Exists(Path.Combine(details[0],"MERGE_HEAD")),
            Directory.Exists(Path.Combine(details[0],"rebase-merge")) ||
            File.Exists(Path.Combine(details[0],"rebase-apply","rebasing")),
            File.Exists(Path.Combine(details[0],"REVERT_HEAD")),
            conflict && File.Exists(Path.Combine(details[0],"savepoint-unpack"))));
        foreach(var child in children) {
            var sub=id==""?child:id+"/"+child;
            if (!Dir(sub).StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
                (Directory.Exists(Dir(sub)) && new DirectoryInfo(Dir(sub)).Attributes.HasFlag(FileAttributes.ReparsePoint)))
                throw new Exception("Unsupported linked project path.");
            await Visit(sub,parts,depth+1);
        }
    }

    static bool Within(Part p,Part parent) => parent.Id=="" || p.Id==parent.Id || p.Id.StartsWith(parent.Id+"/",StringComparison.Ordinal);
    static void Ready(Project state,bool clean=false,bool requireAll=true) {
        foreach(var p in state.Parts) {
            if (p.Missing && requireAll) throw new Exception($"Download {p.Name} first using Get updates.");
            if (p.Conflict || p.Merging || p.Rebasing || p.Reverting) throw new Exception($"Finish combining changes in {p.Name} first.");
            if (clean && p.Files.Count>0) throw new Exception($"Save your changes in {p.Name} first.");
        }
    }

    public async Task<string> Save(string message, Pick[]? selection=null,string amend="",bool prepare=false) {
        if (string.IsNullOrWhiteSpace(message)&&amend=="") throw new Exception("Describe what you worked on first.");
        var state=await Scan();
        Ready(state);
        if(amend!="" && !await LocalTip("",amend))
            throw new Exception("Only the latest local save can be updated. Review Save history first.");
        var description=message.Trim();
        if(description=="")description=await Commands.Git(Root,"log","-1","--format=%s","HEAD","--");
        var available=state.Parts.SelectMany(p=>p.Files.Select(f=>new Pick(p.Id,f.Path))).ToHashSet();
        var picks=selection?.ToHashSet()??available;
        if(selection!=null && picks.Count==0)throw new Exception("Choose at least one file to save.");
        if(!picks.IsSubsetOf(available))throw new Exception("The file list changed. Review your selection and retry.");
        // Every changed child must also advance its link in each parent.
        foreach(var child in state.Parts.AsEnumerable().Reverse().Where(p=>p.Id!="")) {
            if(!picks.Any(f=>f.Id==child.Id))continue;
            var parent=state.Parts.Last(p=>p!=child&&Within(child,p));
            picks.Add(new(parent.Id,Path.GetRelativePath(Dir(parent.Id),Dir(child.Id)).Replace('\\','/')));
        }
        var targets=state.Parts.Where(p=>picks.Any(f=>f.Id==p.Id)).Reverse().ToList();
        if (targets.Count==0) return "Already saved.";
        foreach(var p in targets) {
            if (p.Branch=="" && (!prepare||p.Id=="")) throw new Exception($"Create a version for {p.Name} in Versions before saving.");
            var dir=Dir(p.Id);
            var gitDir=await Commands.Git(dir,"rev-parse","--absolute-git-dir");
            if (new[]{"MERGE_HEAD","CHERRY_PICK_HEAD","REVERT_HEAD","rebase-merge","rebase-apply","sequencer"}.Any(s=>Path.Exists(Path.Combine(gitDir,s))))
                throw new Exception($"Finish the operation already in progress in {p.Name} first.");
            await Commands.Git(dir,"var","GIT_AUTHOR_IDENT");
            if (picks.Any(f=>f.Id==p.Id && f.Path.EndsWith('/'))) throw new Exception($"An unlinked repository in {p.Name} needs review before saving.");
            if(p.Files.Any(f=>f.Path==".gitmodules" && f.Kind=="Deleted"))
                throw new Exception($"Review removed project links in {p.Name} before saving.");
        }
        foreach(var p in targets.Where(p=>p.Branch==""))await PrepareLink(p);
        var done=new List<string>();
        foreach(var p in targets) {
            try {
                var dir=Dir(p.Id);
                var paths=picks.Where(f=>f.Id==p.Id).Select(f=>f.Path).ToHashSet();
                var fresh=p.Files.Where(f=>f.Kind=="New" && paths.Contains(f.Path)).Select(f=>f.Path).ToArray();
                bool edit=p.Id==""&&amend!="";
                if(edit && (await Commands.Git(dir,"rev-parse","HEAD")!=amend || !await LocalTip("",amend)))
                    throw new Exception("The last local save changed. Reopen Save history.");
                string[] commit=edit?string.IsNullOrWhiteSpace(message)?["--amend","--no-edit"]:["--amend","-m",description]:["-m",description];
                // NUL-separated literal pathspecs also work for long lists and filenames like [HUD].txt.
                Task<string> RunWithPaths(IEnumerable<string> files,params string[] args) =>
                    Commands.Run(Commands.Start(dir,"git",["--literal-pathspecs",..args,"--pathspec-from-file=-","--pathspec-file-nul"]),
                        input:string.Join('\0',files)+"\0");
                var removed=p.Files.Where(f=>f.Kind=="Untrack"&&paths.Contains(f.Path)).Select(f=>f.Path).ToHashSet();
                if(removed.Count>0)await CommitUntracking(dir,paths,removed,commit);
                else {
                    if(fresh.Length>0)await RunWithPaths(fresh,"add","--intent-to-add");
                    await RunWithPaths(paths,["commit","--only",..commit]);
                }
                done.Add(p.Name);
            } catch(Exception ex) when(amend!=""&&p.Id==""&&Regex.IsMatch(ex.Message,@"would make\s+it empty")) {
                throw new Exception("This would leave your last save empty. To remove it, open Save history and choose Undo save. Your edits are still here.");
            } catch(Exception ex) { throw new Exception($"Saved so far: {(done.Count==0?"nothing":string.Join(", ",done))}. Check {p.Name}.\n{ex.Message}"); }
        }
        return (amend!=""?"Last save updated · ":"Saved locally · ") + string.Join(", ",done);
    }

    public async Task<string> Share() {
        var state=await Scan();
        Ready(state);
        if(state.Parts.Any(p=>p.Files.Any(f=>f.Kind=="Link"||f.Path==".gitmodules")))
            throw new Exception("Save your changes to linked project versions before sharing.");
        var targets=new List<Part>();
        foreach(var p in state.Parts.AsEnumerable().Reverse()) {
            if (!p.Linked || p.Head=="") throw new Exception($"Connect {p.Name} to a remote and save at least once first.");
            if (p.Id!="" && await Published(p,true)) continue;
            if (p.Branch=="") throw new Exception($"Create a version in {p.Name} first.");
            targets.Add(p);
        }
        var done=new List<string>();
        foreach(var p in targets) {
            try {
                await Commands.Network(Dir(p.Id),"push","--no-recurse-submodules","--set-upstream","origin",$"HEAD:refs/heads/{p.Branch}");
                if(p.Id!="" && !await Published(p,true))throw new Exception("Could not verify the linked save on its remote. Its parent was not shared.");
                done.Add(p.Name);
            } catch(Exception ex) {throw new Exception($"Couldn't share {p.Name}. Shared so far: {(done.Count==0?"nothing":string.Join(", ",done))}.\n{ex.Message}");}
        }
        return "Shared · "+string.Join(", ",done);
    }

    async Task SyncLinks() {
        if (File.Exists(Path.Combine(Root,".gitmodules")))
            await Commands.Network(Root,"submodule","update","--init","--recursive","--checkout");
    }
    public async Task<string> Update(UpdateMode mode=UpdateMode.Ask) {
        var state=await Scan();
        Ready(state,true,false);
        var main=state.Parts[0];
        if (!main.Linked || main.Branch=="") throw new Exception("Choose a version connected to a remote first.");
        await Commands.Network(Root,"fetch","--no-recurse-submodules","origin");
        var target="refs/remotes/origin/"+main.Branch;
        if (await Commands.TryGit(Root,"rev-parse","--verify",target)=="") throw new Exception("Share this version before getting updates.");
        // An empty clone can receive its first save without a local HEAD.
        var diverged=false;
        if(main.Head!=""){
            var counts=(await Commands.Git(Root,"rev-list","--left-right","--count","HEAD..."+target,"--")).Split('\t');
            diverged=counts[0]!="0" && counts[1]!="0";
        }
        if(diverged) {
            if(await Commands.TryGit(Root,"merge-base","HEAD",target)=="")
                throw new Exception("These versions have no shared history. Check the connected project before updating.");
            if(mode==UpdateMode.Ask)throw new DivergedException();
            try {
                if(mode==UpdateMode.Rebase)
                    await Commands.Git(Root,"rebase","--merge","--no-autostash","--no-update-refs",target);
                else await Commands.Git(Root,"merge","--no-edit",target);
            }
            catch(Exception) {
                if((await Scan()).Parts[0].Conflict)return "Choose which changes to keep.";
                throw;
            }
        } else {
            await Commands.Git(Root,"merge","--ff-only","--no-edit",target);
        }
        await SyncLinks();
        return "Up to date";
    }
    public async Task<string> Connect(string slug) {
        if (Practice || (await Scan()).Parts[0].Linked) throw new Exception("This project already has a remote.");
        if (!Regex.IsMatch(slug,@"^[a-zA-Z0-9][\w-]*/[a-zA-Z0-9_][\w.-]*$"))
            throw new Exception("Enter a GitHub project like owner/project.");
        var url="https://github.com/"+slug+".git";
        await Commands.Network(Root,"ls-remote","--",url,"HEAD");
        await Commands.Git(Root,"remote","add","origin",url);
        return "Connected to "+slug+". Nothing has been shared.";
    }
    public async Task<string> Version(string id,string name,bool create) {
        var state=await Scan();
        if(state.Parts.Any(p=>p.Rebasing||p.Merging||p.Conflict||p.Reverting))throw new Exception("Finish combining saves before switching versions.");
        var part=Get(id);
        await Commands.Git(Dir(id),"check-ref-format","--branch",name);
        if (create) await Commands.Git(Dir(id),"switch","-c",name);
        else {
            if (!part.Branches.Contains(name)) throw new Exception("Unknown version.");
            if (state.Parts.Any(p=>Within(p,part) && p.Files.Count!=0)) throw new Exception($"Save changes in {part.Name} first.");
            await Commands.Git(Dir(id),"switch","--",name);
            if (id=="") await SyncLinks();
        }
        return $"Switched {part.Name} to {name}";
    }
    public async Task<string> Diff(string id,string path) {
        var p=Get(id);
        var file=p.Files.Single(x=>x.Path==path);
        var dir=Dir(id);
        var args=new List<string>{"--literal-pathspecs","diff","--no-ext-diff","--no-textconv","--no-color","--submodule=short"};
        if(file.Kind=="Untrack")return "Stop tracking this file. Your copy stays on disk.";
        if (file.Kind=="New" && await Commands.TryGit(dir,"--literal-pathspecs","ls-files","--",path)=="") {
            var full=Path.GetFullPath(Path.Combine(dir,path));
            if (!full.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(full) || File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint)) return "No preview available.";
            using var stream=File.OpenRead(full);
            var data=new byte[65536]; int n=await stream.ReadAsync(data);
            return data.Take(n).Contains((byte)0)?"Binary file":Encoding.UTF8.GetString(data,0,n)+(stream.Length>n?"\n… Preview shortened.":"");
        }
        if (p.Head!="") args.Add("HEAD");
        else args.Add("--cached");
        args.AddRange(["--",path]);
        return await Commands.Run(Commands.Start(dir,"git",args.ToArray()),limit:65536);
    }
}
