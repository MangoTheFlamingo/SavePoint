using System.Text;
using System.Text.RegularExpressions;

namespace Savepoint;

sealed class DivergedException() : Exception("Both projects have new saves. Combine them to continue.");
record Choice(string Path,string Side,string Stamp,string? Content=null);
record Side(bool Deleted,string Text);
record Comparison(string Stamp,Side Local,Side Incoming,bool Link,string? Draft);
sealed partial class Repository
{
    static string Stamp(string dir,string path,string entries) {
        var file=new FileInfo(Path.Combine(dir,path));
        return entries+"|"+(file.Exists?$"{file.Length}-{file.LastWriteTimeUtc.Ticks}":"missing");
    }
    async Task<(string dir,string entries,Dictionary<string,string> sides,bool link,bool replay)> Stages(string id,string path) {
        await Scan();
        var p=Get(id);
        if(!p.Merging&&!p.Rebasing&&!p.Reverting&&!p.Unpacking) throw new Exception("This conflict is part of a different Git operation. Finish that operation in your editor first.");
        if(!p.Files.Any(f=>f.Kind=="Conflict"&&f.Path==path))throw new Exception("This file has changed. Refresh and try again.");
        var dir=Dir(id);
        var entries=await Commands.Git(dir,"--literal-pathspecs","ls-files","--unmerged","-z","--",path);
        var sides=new Dictionary<string,string>();
        bool link=entries.StartsWith("160000 ");
        foreach(var line in entries.Split('\0',StringSplitOptions.RemoveEmptyEntries)){
            var pieces=line.Split('\t',2);
            var meta=pieces[0].Split(' ');
            if(pieces[1]!=path || !(link?meta[0]=="160000":meta[0].StartsWith("100")))
                throw new Exception("This file has a special type. Resolve it in Git, then return here to finish.");
            sides.Add(meta[2],meta[1]);
        }
        if(!sides.ContainsKey("2")&&!sides.ContainsKey("3"))throw new Exception("No file versions are available.");
        if(link){
            var child=Path.Combine(dir,path);
            if(!sides.ContainsKey("2")||!sides.ContainsKey("3")||!Path.Exists(Path.Combine(child,".git"))||
                File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))
                throw new Exception("This linked project was removed or isn't available. Resolve the link in Git first.");
        }
        return (dir,(p.Unpacking?"pack:":p.Rebasing?"rebase:":p.Reverting?"undo:":"merge:")+entries,sides,link,p.Rebasing);
    }
    // During rebase stage 3 is the user's replayed save, stage 2 the updated base.
    static string Stage(string side,bool replay)=>side switch {
        "local"=>replay?"3":"2", "incoming"=>replay?"2":"3",
        _=>throw new Exception("Choose a version first.")
    };
    public async Task<Comparison> Compare(string id,string path) {
        var (dir,entries,sides,link,replay)=await Stages(id,path);
        async Task<Side> Read(string n) {
            if(!sides.TryGetValue(n,out var oid))return new(true,"Deleted in this version");
            if(link){
                var summary=await Commands.TryGit(Path.Combine(dir,path),"log","-1","--format=%s%n%an · %as",oid);
                return new(false,"Save "+oid[..9]+"\n"+(summary==""?"Available after download":summary));
            }
            var data=await Commands.Run(Commands.Start(dir,"git","cat-file","blob",oid),limit:65536);
            if(data.Contains('\0')||data.Contains('\uFFFD'))return new(false,"Binary file · Preview unavailable");
            return new(false,data.Length==0?"Empty file":data);
        }
        var stamp=Stamp(dir,path,entries);
        var draft=link?null:await ReadDraft(dir,path);
        return new(stamp,await Read(Stage("local",replay)),await Read(Stage("incoming",replay)),link,draft?.Text);
    }
    const int EditLimit=512*1024;
    record DraftFile(string Text,bool Bom);
    static async Task<DraftFile?> ReadDraft(string dir,string path) {
        var full=Path.Combine(dir,path);
        var current=dir;
        foreach(var part in path.Split('/')){
            current=Path.Combine(current,part);
            if(!Path.Exists(current)||File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))return null;
        }
        if(!File.Exists(full)||new FileInfo(full).Length>EditLimit)return null;
        var bytes=await File.ReadAllBytesAsync(full);
        if(bytes.Length>EditLimit||bytes.Contains((byte)0))return null;
        var bom=bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        try {return new(new UTF8Encoding(false,true).GetString(bytes,bom?3:0,bytes.Length-(bom?3:0)),bom);}
        catch(DecoderFallbackException){return null;}
    }
    static bool HasMarkers(string text)=>Regex.IsMatch(text,@"(?m)^(?:<{7,}|>{7,}|\|{7,}|={7,})(?:\s|$)");
    static async Task WriteDraft(string dir,Choice choice,string entries){
        var text=choice.Content??throw new Exception("Enter the final file contents.");
        if(HasMarkers(text))throw new Exception("Remove the remaining conflict markers before applying.");
        if(text.Contains('\0')||Encoding.UTF8.GetByteCount(text)>EditLimit)
            throw new Exception("Use an external editor for binary files or files over 512 KiB.");
        var source=await ReadDraft(dir,choice.Path)??throw new Exception("Use your external editor for this file.");
        text=text.ReplaceLineEndings(source.Text.Contains("\r\n")?"\r\n":"\n");
        var file=Path.Combine(dir,choice.Path);
        var temp=Path.Combine(Path.GetDirectoryName(file)!,Path.GetRandomFileName());
        try {
            await File.WriteAllTextAsync(temp,text,new UTF8Encoding(source.Bom,true));
            if(Stamp(dir,choice.Path,entries)!=choice.Stamp)throw new Exception("This file changed. Review it again.");
            File.Move(temp,file,true);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    public async Task<string> Resolve(string id,Choice choice) {
        var path=choice.Path;
        var (dir,entries,sides,link,replay)=await Stages(id,path);
        if(Stamp(dir,path,entries)!=choice.Stamp)throw new Exception("This file changed while you were deciding. Review it again.");
        var file=Path.Combine(dir,path);
        if(File.Exists(file)&&File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new Exception("Choose a regular file to continue.");
        Task<string> FileGit(params string[] args)=>Commands.Git(dir,["--literal-pathspecs",..args,"--",path]);
        if(link){
            var oid=sides[Stage(choice.Side,replay)];
            if(await Commands.Git(file,"status","--porcelain","--ignore-submodules=none")!="")
                throw new Exception("Save local edits in the linked project separately before switching it.");
            var current=await Commands.Git(file,"rev-parse","HEAD");
            if(current!=oid){
                if(!sides.Values.Contains(current) && await Commands.TryGit(file,"symbolic-ref","--short","HEAD")=="")
                    throw new Exception("Create a version for the current linked save before switching it.");
                if(await Commands.TryGit(file,"cat-file","-t",oid)!="commit")
                    await Commands.Network(file,"fetch","--no-recurse-submodules","origin",oid);
                await Commands.Git(file,"switch","--detach",oid);
            }
            await FileGit("add");
        }else if(choice.Side=="manual"){
            await WriteDraft(dir,choice,entries);
            await FileGit("add");
        }else if(choice.Side=="edited"){
            if(!File.Exists(file))throw new Exception("Edit and save this file first.");
            using(var reader=new StreamReader(file)){
                while(await reader.ReadLineAsync() is string line)
                    if(HasMarkers(line))
                        throw new Exception("There are still conflict markers in your file. Remove them and save it first.");
            }
            await FileGit("add");
        } else {
            string stage=Stage(choice.Side,replay);
            if(!sides.ContainsKey(stage))await FileGit("rm");
            else {
                await FileGit("checkout",stage=="2"?"--ours":"--theirs");
                await FileGit("add");
            }
        }
        if(Get(id).Unpacking && await Commands.Git(dir,"ls-files","--unmerged","-z")==""){
            File.Delete(await PackMarker(dir));
            return "Changes restored · A backup is still in Backpack";
        }
        return "Choice recorded · "+path;
    }
    public async Task<string> Finish(string id) {
        await Scan();
        var p=Get(id);
        if((!p.Merging&&!p.Rebasing&&!p.Reverting) || p.Conflict)throw new Exception("Choose a version for every conflicting file first.");
        if(p.Reverting){
            await Commands.Git(Dir(id),"-c","core.editor=true","revert","--continue");
            return await UndoComplete(id);
        }
        if(p.Rebasing) {
            try {await Commands.Git(Dir(id),"-c","core.editor=true","rebase","--continue");}
            catch {
                await Scan();
                if(Get(id).Conflict)return "The next save needs your choice.";
                throw;
            }
        } else await Commands.Git(Dir(id),"commit","--no-edit");
        if(id=="")await SyncLinks();
        return "Changes combined in "+p.Name;
    }
    public async Task<string> AbortRebase(string id) {
        await Scan();
        if(!Get(id).Rebasing)throw new Exception("There is no rebase to cancel.");
        await Commands.Git(Dir(id),"rebase","--abort");
        if(id=="")await SyncLinks();
        return "Rebase canceled · Original saves restored";
    }
}
