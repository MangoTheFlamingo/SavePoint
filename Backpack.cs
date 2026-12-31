using System.Text.RegularExpressions;

namespace Savepoint;

record Pocket(string Id,string Oid,string Group,string Name,string Date,string Branch,int Total,int Index);

sealed partial class Repository
{
    static async Task<string> PackMarker(string dir)=>Path.Combine(await Commands.Git(dir,"rev-parse","--absolute-git-dir"),"savepoint-unpack");

    // Standard Git stashes remain recoverable in other clients. The shared ID
    // joins matching stashes across repositories without relying on stash order.
    static async Task<List<Pocket>> Pockets(string dir,string id) {
        var raw=await Commands.Git(dir,"stash","list","-z","--format=%H%x00%at%x00%gs");
        var fields=raw.Split('\0');
        var list=new List<Pocket>();
        for(int i=0;i+2<fields.Length;i+=3){
            var match=Regex.Match(fields[i+2],@"^On (.+?): SAVEPOINT-([a-f0-9]{32})-(\d+) (.+)$");
            if(!match.Success||!int.TryParse(match.Groups[3].Value,out var count))continue;
            var date=DateTimeOffset.FromUnixTimeSeconds(long.Parse(fields[i+1])).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
            list.Add(new(id,fields[i],match.Groups[2].Value,match.Groups[4].Value,date,match.Groups[1].Value,count,i/3));
        }
        return list;
    }
    public async Task<Pocket[]> Backpack() {
        var items=new List<Pocket>();
        foreach(var p in Current.Parts.Where(p=>!p.Missing))items.AddRange(await Pockets(Dir(p.Id),p.Id));
        return items.OrderByDescending(p=>p.Date).ToArray();
    }
    public async Task<string> Pack(string name) {
        var state=await Scan();
        Ready(state,false,false);
        name=Regex.Replace(name.Trim(),@"\s+"," ");
        if(name.Length is 0 or >100)throw new Exception("Give these changes a short name.");
        var parts=state.Parts.Where(p=>p.Files.Count>0).Reverse().ToArray();
        if(parts.Length==0)throw new Exception("There are no changes to put away.");
        foreach(var part in parts){
            if(part.Head=="")throw new Exception("Make the first save in "+part.Name+" before using Backpack.");
            if(part.Files.Any(f=>f.Kind is "Link" or "Untrack" || f.Path==".gitmodules"||f.Path.EndsWith('/')))
                throw new Exception("Save changes to links and files you stopped tracking before using Backpack.");
            await Commands.Git(Dir(part.Id),"var","GIT_AUTHOR_IDENT");
        }
        var group=Guid.NewGuid().ToString("N");
        var done=new List<string>();
        foreach(var part in parts){
            var dir=Dir(part.Id);
            try {
                await Commands.Git(dir,"-c","submodule.recurse=false","stash","push","--include-untracked","-m",
                    $"SAVEPOINT-{group}-{parts.Length} {name}");
                if(!(await Pockets(dir,part.Id)).Any(s=>s.Group==group))
                    throw new Exception("Git did not create an entry. Check your files.");
                done.Add(part.Name);
            } catch(Exception e){
                throw new Exception($"Check {part.Name}. Already put away: {(done.Count==0?"none":string.Join(", ",done))}. Reopen Backpack to review.\n{e.Message}");
            }
        }
        return "In Backpack · "+name;
    }

    static async Task DropPocket(string dir,Pocket item) {
        var current=(await Pockets(dir,item.Id)).SingleOrDefault(s=>s.Oid==item.Oid && s.Group==item.Group);
        if(current==null)throw new Exception("The Backpack changed. Open it again.");
        await Commands.Git(dir,"stash","drop",$"stash@{{{current.Index}}}");
    }

    public async Task<string> Unpack(Pocket[] chosen,bool discard=false) {
        var state=await Scan();
        Ready(state,false,false);
        if(chosen.Length==0)throw new Exception("Choose a Backpack entry.");
        var items=(await Backpack()).Where(s=>s.Group==chosen[0].Group &&
            (discard||chosen.Length!=1||s.Id==chosen[0].Id)).ToArray();
        if(items.Length!=chosen.Length||items.Any(i=>!chosen.Any(c=>i.Id==c.Id&&i.Oid==c.Oid)))
            throw new Exception("The Backpack changed. Reopen it to review.");
        if(!discard)foreach(var item in items){
            var part=Get(item.Id);
            if(part.Files.Count!=0)throw new Exception("Save or put away your changes in "+part.Name+" first.");
            var dir=Dir(item.Id);
            // Check even ignored files. A different version may now have local
            // data where the stash previously added a file.
            var extra=await Commands.Git(dir,"ls-tree","-rz","--name-only",item.Oid+"^3");
            var tracked=await Commands.Git(dir,"diff","--no-renames","--name-only","-z",item.Oid+"^1",item.Oid,"--");
            var index=await Commands.Git(dir,"diff","--no-renames","--name-only","-z",item.Oid+"^1",item.Oid+"^2","--");
            var current=(await Commands.Git(dir,"ls-files","-z")).Split('\0').ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var path in extra.Split('\0',StringSplitOptions.RemoveEmptyEntries)){
                if(Path.Exists(Path.Combine(dir,path))||current.Contains(path))
                    throw new Exception("Move the existing "+path+" first. Your Backpack is unchanged.");
            }
            foreach(var path in (tracked+index+extra).Split('\0',StringSplitOptions.RemoveEmptyEntries).Distinct()){
                string file=dir;
                foreach(var step in path.Split('/')){
                    file=Path.Combine(file,step);
                    if(Path.Exists(file)&&File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
                        throw new Exception("Backpack can't restore through a shortcut or symbolic link.");
                }
                if(Path.Exists(file)&&!current.Contains(path))throw new Exception("Move "+path+" before restoring.");
            }
        }
        foreach(var item in items){
            var dir=Dir(item.Id);
            if(!discard){
                var marker=await PackMarker(dir);
                if(File.Exists(marker))File.Delete(marker);
                try {
                    await Commands.Git(dir,"-c","submodule.recurse=false","stash","apply","--index",item.Oid);
                } catch(Exception e) {
                    if(await Commands.Git(dir,"ls-files","-u","-z")!=""){
                        await File.WriteAllTextAsync(marker,item.Oid);
                        return "Resolve the files, then check Backpack for remaining projects.";
                    }
                    throw new Exception("Couldn't finish restoring "+Get(item.Id).Name+". This entry was kept. Check the files and Backpack before retrying.\n"+e.Message);
                }
            }
            await DropPocket(dir,item);
        }
        return (discard?"Removed from Backpack · ":"Restored · ")+items[0].Name;
    }
}
