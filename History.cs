using System.Text.RegularExpressions;

namespace Savepoint;

record Checkpoint(string Commit, string Date, string Author, string Subject);
record HistoricalFile(string Path,string Kind,string? Previous,bool Link,bool CanRestore);
record SaveDetail(string Commit,string[] Parents,List<HistoricalFile> Files);
record HistoricalRequest(string Commit,string Path,string Head,string Action="revert");

sealed partial class Repository
{
    public async Task<Checkpoint[]> History(string id,int skip=0) {
        if(Get(id).Head=="")return [];
        var raw=await Commands.Git(Dir(id),"log","-40","--skip="+Math.Max(0,skip),"-z","--format=%H%x00%as%x00%an%x00%s","HEAD","--");
        var fields=raw.Split('\0');
        var items=new List<Checkpoint>();
        for(int i=0;i+3<fields.Length;i+=4)
            items.Add(new(fields[i],fields[i+1],fields[i+2],fields[i+3]));
        return items.ToArray();
    }

    static string[] Range(SaveDetail item)=>item.Parents.Length==0?[item.Commit]:[item.Parents[0],item.Commit];

    public async Task<SaveDetail> Details(string id,string commit) {
        Get(id);
        if(!Regex.IsMatch(commit,@"\A(?:[a-f0-9]{40}|[a-f0-9]{64})\z"))throw new Exception("Select a save from history.");
        var dir=Dir(id);
        var parents=(await Commands.Git(dir,"rev-list","--parents","-1",commit,"--"))
            .Split(' ',StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        var item=new SaveDetail(commit,parents,[]);
        // A merge is shown relative to the project immediately before it.
        var raw=await Commands.Git(dir,["diff-tree","-r","--root","-M","--no-commit-id","--no-abbrev",
            "--raw","--ignore-submodules=none","-z",..Range(item),"--"]);
        var tokens=raw.Split('\0');
        for(int i=0;i<tokens.Length-1;){
            var fields=tokens[i++].Split(' ');
            var code=fields[4][0];
            var path=tokens[i++];
            string? previous=null;
            if(code=='R'){previous=path;path=tokens[i++];}
            var oldMode=fields[0].TrimStart(':');
            bool link=oldMode=="160000" || fields[1]=="160000";
            bool regular=(code=='D'?oldMode:fields[1]).StartsWith("100");
            var kind=code switch {'A'=>"New",'D'=>"Deleted",'R'=>"Renamed",_=>"Edited"};
            item.Files.Add(new(path,link?"Linked project":kind,previous,link,!link&&regular));
        }
        return item;
    }

    static HistoricalFile FindFile(SaveDetail info,string path)=>
        info.Files.FirstOrDefault(f=>f.Path==path)??throw new Exception("This file was not changed in that save.");

    public async Task<string> PreviewChange(string id,HistoricalRequest request) {
        var info=await Details(id,request.Commit);
        var file=FindFile(info,request.Path);
        var paths=file.Previous==null?new[]{file.Path}:new[]{file.Previous,file.Path};
        return await Commands.Run(Commands.Start(Dir(id),"git",["--literal-pathspecs","diff-tree","-r","--root","-M",
            "--no-commit-id","--no-color","--no-ext-diff","--no-textconv","--ignore-submodules=none",
            "--submodule=short","-p",..Range(info),"--",..paths]),limit:131072);
    }

    public async Task<bool> LocalTip(string id,string commit) {
        var p=Get(id);
        if(p.Branch==""||p.Head==""||p.Head!=commit)return false;
        // Never rewrite a save reachable from any known remote branch.
        return await Commands.Git(Dir(id),"for-each-ref","--contains="+commit,"--format=%(refname)","refs/remotes/")=="";
    }

    public async Task<string> RenameSave(string head,string description) {
        if(string.IsNullOrWhiteSpace(description))throw new Exception("Enter a save description.");
        await ValidateAction("",new(head,"",head),false);
        if(!await LocalTip("",head))throw new Exception("Only the latest local save can be renamed.");
        // --only without paths keeps every staged and unstaged change out.
        await Commands.Git(Root,"commit","--amend","--only","-m",description.Trim());
        return "Save description updated";
    }

    async Task<SaveDetail> ValidateAction(string id,HistoricalRequest request,bool undo) {
        var state=await Scan();
        var p=Get(id);
        if(p.Head!=request.Head)throw new Exception("The current version changed. Reopen Save history before continuing.");
        if(state.Parts.Any(q=>q.Conflict||q.Rebasing||q.Merging||q.Reverting))
            throw new Exception("Finish the current operation first.");
        var gitDir=await Commands.Git(Dir(id),"rev-parse","--absolute-git-dir");
        if(new[]{"CHERRY_PICK_HEAD","sequencer","rebase-apply"}.Any(s=>Path.Exists(Path.Combine(gitDir,s))))
            throw new Exception("Another Git operation is in progress. Finish it first.");
        if(undo) {
            if(p.Branch=="")throw new Exception("Create a version in "+p.Name+" before undoing a save.");
            if(request.Action!="keep" && state.Parts.Any(q=>Within(q,p)&&(q.Files.Count>0||q.Missing)))
                throw new Exception("Save your changes and load linked projects in "+p.Name+" before undoing a save.");
        }
        var info=await Details(id,request.Commit);
        if(await Commands.TryGit(Dir(id),"merge-base",p.Head,request.Commit)!=request.Commit)
            throw new Exception("Choose a save from the current version's history.");
        return info;
    }

    static async Task ProtectFile(string dir,string path) {
        var full=Path.GetFullPath(Path.Combine(dir,path));
        if(!full.StartsWith(Path.TrimEndingDirectorySeparator(dir)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
            ||Directory.Exists(full))throw new Exception("This path cannot be restored as a file.");
        var current=dir;
        foreach(var segment in path.Split('/')){
            current=Path.Combine(current,segment);
            if(Path.Exists(current) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new Exception("Restoring through a shortcut or symbolic link isn't supported.");
        }
        var dirty=await Commands.Git(dir,"--literal-pathspecs","status","--porcelain","--untracked-files=all","--ignored=matching","-z","--",path);
        if(dirty!="" || (File.Exists(full)&&await Commands.Git(dir,"--literal-pathspecs","ls-files","-z","--",path)==""))
            throw new Exception("Save or move your local changes to "+path+" first. Nothing was overwritten.");
    }

    public async Task<string> Restore(string id,HistoricalRequest request) {
        var info=await ValidateAction(id,request,false);
        var file=FindFile(info,request.Path);
        if(!file.CanRestore)throw new Exception("Choose a regular file to restore.");
        var dir=Dir(id);
        await ProtectFile(dir,file.Path);
        var source=file.Kind=="Deleted"?info.Parents[0]:info.Commit;
        await Commands.Git(dir,"--literal-pathspecs","restore","--worktree","--source="+source,"--",file.Path);
        return "Restored · "+file.Path;
    }

    public async Task<string> Undo(string id,HistoricalRequest request) {
        var info=await ValidateAction(id,request,true);
        var dir=Dir(id);
        bool local=await LocalTip(id,info.Commit);
        if(local!=(request.Action is "keep" or "discard"))
            throw new Exception("Reopen the save to review the available undo options.");
        if(local&&request.Action=="keep"){
            // Soft reset protects any edits and index entries made after the save.
            if(info.Parents.Length==0)await RemoveFirstSave(id,info,false);
            else await Commands.Git(dir,"reset","--soft",info.Parents[0]);
            return "Last save removed · Changes kept";
        }
        if(!local&&info.Files.Count==0)throw new Exception("This save has no changes to undo.");
        foreach(var file in info.Files.Where(f=>f.Kind=="Deleted"||f.Previous!=null)){
            var path=file.Previous??file.Path;
            if(Path.Exists(Path.Combine(dir,path)))await ProtectFile(dir,path);
        }
        if(local){
            if(info.Parents.Length==0)await RemoveFirstSave(id,info,true);
            else {
                await Commands.Git(dir,"reset","--keep",info.Parents[0]);
                if(info.Files.Any(f=>f.Link))await SyncAfterUndo(dir);
            }
            return "Last save removed · Saved changes discarded";
        }
        string[] mainline=info.Parents.Length>1?["-m","1"]:[];
        try {
            await Commands.Git(dir,["revert","--no-edit",..mainline,info.Commit]);
        } catch {
            await Scan();
            if(Get(id).Reverting && Get(id).Conflict)return "Choose what to keep to finish undoing.";
            throw;
        }
        return await UndoComplete(id);
    }

    async Task RemoveFirstSave(string id,SaveDetail info,bool discard) {
        var dir=Dir(id);
        if(discard){
            if(info.Files.Any(f=>f.Link))throw new Exception("Keep the files when removing a first save containing linked projects.");
            var empty=await Commands.Git(dir,"mktree");
            await Commands.Git(dir,"read-tree","-m","-u",info.Commit,empty);
        }
        // An initial save has no parent. Unborn branches can keep a populated index.
        await Commands.Git(dir,"update-ref","-d","refs/heads/"+Get(id).Branch,info.Commit);
    }
    static async Task SyncAfterUndo(string dir) {
        if(File.Exists(Path.Combine(dir,".gitmodules")))
            await Commands.Network(dir,"submodule","update","--init","--recursive","--checkout");
    }
    async Task<string> UndoComplete(string id) {
        await SyncAfterUndo(Dir(id));
        return id==""?"Save undone · New local save created":"Save undone · Save the updated link in the parent project";
    }

    public async Task<string> CancelUndo(string id) {
        await Scan();
        if(!Get(id).Reverting)throw new Exception("There is no undo in progress.");
        await Commands.Git(Dir(id),"revert","--abort");
        return "Undo canceled";
    }
}
