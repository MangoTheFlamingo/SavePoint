using System.Text;

namespace Savepoint;

record LinkInfo(string Id,bool Shared);
record FileQuery(string Path,int Skip=0);
record FilePoint(string Commit,string Date,string Author,string Subject,string Path);
record IgnoreChoice(string Path,bool Tracked);

sealed partial class Repository
{
    async Task<bool> Published(Part part,bool verify) {
        if(part.Missing || !part.Linked || part.Head=="")return false;
        var dir=Dir(part.Id);
        var known=await Commands.Git(dir,"for-each-ref","--contains="+part.Head,"--format=%(objectname)","refs/remotes/origin/");
        if(!verify)return known!="";
        // A locally cached branch can have been removed or rewritten on the server.
        var tips=(await Commands.Network(dir,"ls-remote","--heads","origin"))
            .Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(line=>line.Split('\t')[0]).ToHashSet();
        return tips.Contains(part.Head)||known.Split('\n').Any(tips.Contains);
    }

    public async Task<LinkInfo[]> Links() {
        var links=new List<LinkInfo>();
        foreach(var part in Current.Parts.Skip(1))
            links.Add(new(part.Id,await Published(part,false)));
        return links.ToArray();
    }

    async Task<string> PrepareLink(Part part) {
        if(part.Id==""||part.Branch!=""||part.Head=="")throw new Exception("Choose a pinned linked project.");
        var prefix="savepoint-"+part.Head[..8];
        var name=prefix;
        for(int i=2;part.Branches.Contains(name);i++)name=prefix+"-"+i;
        await Commands.Git(Dir(part.Id),"switch","--no-recurse-submodules","-c",name,part.Head);
        return "Ready to edit · "+part.Name+" · "+name;
    }

    public async Task<string> Prepare(string id,string head) {
        Ready(await Scan(),false,false);
        var p=Get(id);
        if(p.Head!=head)throw new Exception("The linked version changed. Check Linked projects again.");
        return await PrepareLink(p);
    }

    public async Task<string> LoadLinks() {
        var state=await Scan();
        Ready(state,false,false);
        if(state.Parts.Any(p=>p.Files.Any(f=>p.Id!=""||f.Kind=="Link"||f.Path==".gitmodules")))
            throw new Exception("Save changes to linked projects and their links before loading versions.");
        await SyncLinks();
        return "Linked projects loaded";
    }

    public async Task<string[]> FileNames(string id) {
        if(Get(id).Head=="")return [];
        var files=await Commands.Git(Dir(id),"ls-tree","-rz","--full-tree","HEAD");
        return files.Split('\0').Where(s=>s.StartsWith("100")&&s.Contains('\t'))
            .Select(s=>s[(s.IndexOf('\t')+1)..]).ToArray();
    }

    public async Task<FilePoint[]> Timeline(string id,FileQuery query) {
        if(Get(id).Head=="")return [];
        if(string.IsNullOrEmpty(query.Path)||query.Path.Contains('\0'))throw new Exception("Choose a file.");
        // Follow from the most recent name on every page. Git changes the path as it crosses a rename.
        var skip=Math.Clamp(query.Skip,0,1_000_000);
        var raw=await Commands.Git(Dir(id),"--literal-pathspecs","log","--follow","--name-status","-z",
            "--format=%x00%H%x00%as%x00%an%x00%s","--max-count="+(skip+41),"HEAD","--",query.Path);
        var fields=raw.Split('\0');
        var items=new List<FilePoint>();
        int i=0;
        while(i+5<fields.Length){
            if(fields[i++]!="")throw new Exception("Could not read the file timeline.");
            string commit=fields[i++],date=fields[i++],author=fields[i++],subject=fields[i++];
            while(i+1<fields.Length && fields[i]!=""){
                string code=fields[i++].TrimStart('\n'),path=fields[i++];
                if(code.StartsWith('R')||code.StartsWith('C'))path=fields[i++];
                items.Add(new(commit,date,author,subject,path));
            }
        }
        return items.Skip(skip).Take(41).ToArray();
    }

    static void AllowIgnore(string path){
        if(path.Length==0||path.EndsWith('/')||path.Contains('\n')||path.Contains('\r')||
            Path.GetFileName(path).Equals(".gitignore",StringComparison.OrdinalIgnoreCase)||
            path.Equals(".gitmodules",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Choose a regular project file.");
    }

    public async Task<bool> IsTracked(string id,string path) {
        AllowIgnore(path);
        if(!Get(id).Files.Any(f=>f.Path==path && f.Kind is "New" or "Edited") &&
           !(await FileNames(id)).Contains(path))throw new Exception("Choose a file from this project.");
        return await Commands.Git(Dir(id),"--literal-pathspecs","ls-files","-z","--",path)!="";
    }

    public async Task<string> Ignore(string id,IgnoreChoice choice) {
        Ready(await Scan(),false,false);
        var dir=Dir(id);
        var path=choice.Path;
        if(await IsTracked(id,path)!=choice.Tracked)throw new Exception("This file changed. Choose it again.");
        var target=Path.Combine(dir,path);
        if(!File.Exists(target)||File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint))
            throw new Exception("Choose an existing regular file.");
        var ignore=Path.Combine(dir,".gitignore");
        if(new FileInfo(ignore).LinkTarget!=null||Directory.Exists(ignore))
            throw new Exception("This .gitignore is not a regular file.");
        var exists=File.Exists(ignore);
        var original=exists?await File.ReadAllBytesAsync(ignore):[];
        if(original.Contains((byte)0))throw new Exception("Use a plain text .gitignore file.");
        var newline=original.Contains((byte)'\r')?"\r\n":"\n";
        var pattern="/"+string.Concat(path.Select(c=>"\\*?[] ".Contains(c)?"\\"+c:c.ToString()));
        var rule=Encoding.UTF8.GetBytes((original.Length>0&&original[^1]!='\n'?newline:"")+pattern+newline);
        // Append bytes without changing the encoding or line endings of existing rules.
        using(var file=new FileStream(ignore,exists?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read)){
            if(file.Length!=original.Length)throw new Exception("The ignore rules changed. Try again.");
            file.Position=file.Length;
            file.Write(rule);file.Flush();
            try {
                var matched=await Commands.TryGit(dir,"check-ignore","--no-index","--",path);
                if(matched=="")throw new Exception("A nested ignore rule overrides this file. Review the folder’s .gitignore.");
                if(choice.Tracked)await Commands.Git(dir,"--literal-pathspecs","rm","--cached","--",path);
            } catch {
                file.SetLength(original.Length);
                file.Dispose();
                if(!exists)File.Delete(ignore);
                throw;
            }
        }
        return "Ignored · "+path+" · Save .gitignore to share this rule";
    }

    // git commit --only would put a stopped file back into the save from disk.
    // Build this selection in a private index and leave other staged edits intact.
    static async Task CommitUntracking(string dir,HashSet<string> paths,HashSet<string> removed,string[] commit) {
        var tmp=Path.Combine(await Commands.Git(dir,"rev-parse","--absolute-git-dir"),"savepoint-index-"+Guid.NewGuid().ToString("N"));
        Task<string> Run(string[] args,IEnumerable<string>? files=null){
            var cmd=Commands.Start(dir,"git",["--literal-pathspecs",..args]);
            cmd.Environment["GIT_INDEX_FILE"]=tmp;
            return Commands.Run(cmd,input:files==null?null:string.Join('\0',files)+"\0");
        }
        var included=paths.Except(removed).ToArray();
        try {
            await Run(["read-tree","HEAD"]);
            if(included.Length>0)await Run(["add","--pathspec-from-file=-","--pathspec-file-nul"],included);
            await Run(["update-index","--force-remove","-z","--stdin"],removed);
            await Run(["commit",..commit]);
            if(included.Length>0)await Commands.Run(Commands.Start(dir,"git","--literal-pathspecs","restore","--staged",
                "--source=HEAD","--pathspec-from-file=-","--pathspec-file-nul"),input:string.Join('\0',included)+"\0");
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
}
