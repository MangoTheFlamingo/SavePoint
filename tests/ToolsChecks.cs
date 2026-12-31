using Savepoint;
using static Savepoint.Commands;

static class ToolsChecks
{
    public static async Task Run(string home){
        void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS "+title);}
        async Task Reject(Func<Task<string>> action,string fragment){
            try {await action();} catch(Exception ex) when(ex.Message.Contains(fragment)){Check(true,fragment);return;}
            throw new Exception("Expected rejection: "+fragment);
        }
        var repo=await Practice.Create(Path.Combine(home,"toolbox"));
        var root=repo.Root;
        string Full(string path)=>Path.Combine(root,path);
        var child=Full("WolfGOAP");
        Task<string> G(params string[] args)=>Git(root,args);
        await G("add","Notes.txt");
        File.AppendAllText(Full("Notes.txt"),"pack extra\n");
        await G("stash","push","-m","other client","--","README.md");
        var initial=await repo.Scan();
        await repo.Pack("Hike 1");
        Check((await repo.Scan()).Parts.All(p=>p.Files.Count==0),"Pack parent and linked edits including new files");
        var group=await repo.Backpack();
        Check(group.Length==2 && group.All(p=>p.Group==group[0].Group&&p.Name=="Hike 1"),"Named group excludes unrelated stashes");
        File.WriteAllText(Full("Weather.txt"),"other work");
        await Reject(()=>repo.Unpack(group),"put away");
        await repo.Pack("Hike 2");
        repo=new(root,true);
        await repo.Scan();
        await repo.Unpack(group);
        Check((await repo.Scan()).Parts.Sum(p=>p.Files.Count)==10&&File.ReadAllText(Full("Notes.txt")).Contains("extra")
            && !(await G("show",":Notes.txt")).Contains("extra"),"Restore older group and preserve staging");
        await Reject(()=>repo.Unpack(group),"Backpack changed");
        await repo.Unpack(await repo.Backpack(),true);
        Check((await G("stash","list")).Contains("other client") && (await repo.Backpack()).Length==0,"Drop only the selected Backpack entry");
        await Reject(()=>repo.Save("",[new("","Notes.txt")],initial.Parts[0].Head),"latest local");
        await Git(child,"switch","--detach");
        var pinned=(await repo.Scan()).Parts.Single(p=>p.Id=="WolfGOAP");
        Check((await repo.Links()).All(l=>l.Shared),"Detect shared linked saves");
        await Reject(()=>repo.LoadLinks(),"Save changes");
        await repo.Save("Mountain",prepare:true);
        var state=await repo.Scan();
        Check(state.Parts.Single(p=>p.Id=="WolfGOAP").Branch.StartsWith("savepoint-")&&
            !(await repo.Links()).Single(l=>l.Id==pinned.Id).Shared,"Prepare a pinned child and flag unpublished work");
        var head=state.Parts[0].Head;
        File.AppendAllText(Full("Notes.txt"),"Revised\n");
        File.WriteAllText(Full("separate.txt"),"other");await G("add","separate.txt");
        await repo.Save("",[new("","Notes.txt")],head);
        Check(await G("rev-list","--count","HEAD")=="2"&&await G("log","-1","--format=%s")=="Mountain"&&
            (await G("show","HEAD:Notes.txt")).Contains("Revised")&&await G("diff","--cached","--name-only")=="separate.txt","Amend only selected edits, keep subject and staging");
        await Reject(()=>repo.Save("Old",[new("","separate.txt")],head),"latest local");
        var tree=await G("rev-parse","HEAD^{tree}");
        await repo.RenameSave(await G("rev-parse","HEAD"),"Mountain route");
        Check(await G("rev-parse","HEAD^{tree}")==tree&&await G("log","-1","--format=%s")=="Mountain route"&&
            await G("diff","--cached","--name-only")=="separate.txt","Edit just the description");
        var updated=await G("rev-parse","HEAD");
        File.WriteAllText(Full("tiny.txt"),"tiny");
        await repo.Save("One file",[new("","tiny.txt")]);
        var tiny=await G("rev-parse","HEAD");File.Delete(Full("tiny.txt"));
        await Reject(()=>repo.Save("",[new("","tiny.txt")],tiny),"last save empty");
        Check(await G("rev-parse","HEAD")==tiny&&!File.Exists(Full("tiny.txt")),"Empty amend keeps edits and history");
        await repo.Undo("",new(tiny,"",tiny,"keep"));
        Check(await G("rev-parse","HEAD")==updated,"Remove empty save");
        await G("restore","--staged","--","tiny.txt");
        await repo.Share();await repo.Scan();
        Check((await repo.Links()).All(l=>l.Shared),"Verify child before sharing parent");
        await repo.LoadLinks();
        const string path="Scenes/Map [v1] é.txt";
        File.WriteAllText(Full(path),"test");File.WriteAllText(Full("Scenes/Map v é.txt"),"test");
        File.WriteAllText(Full(".gitignore"),"# hello");
        await repo.Ignore("",new(path,false));
        Check(File.Exists(Full(path))&&await G("check-ignore",path)!=""&&await TryGit(root,"check-ignore","Scenes/Map v é.txt")==""&&
            File.ReadAllText(Full(".gitignore")).StartsWith("# hello\n/Scenes/"),"Exact ignore pattern preserves neighboring files");
        await Reject(()=>repo.Ignore("",new("Notes.txt",false)),"file changed");
        await repo.Ignore("",new("Notes.txt",true));
        await Reject(()=>repo.Pack("untrack"),"stopped tracking");
        await repo.Save("Ignore notes",[new("","Notes.txt"),new("",".gitignore")]);
        Check(File.Exists(Full("Notes.txt"))&&await TryGit(root,"cat-file","-t","HEAD:Notes.txt")==""&&
            await G("diff","--cached","--name-only")=="separate.txt","Stop tracking while keeping local copy and other staged files");
        await repo.Save("Remaining");
        await G("mv","README.md","Trail [1].txt");await G("commit","-m","Rename path");
        File.AppendAllText(Full("Trail [1].txt"),"Edit\n");await repo.Save("One change");
        await repo.Scan();
        var time=await repo.Timeline("",new("Trail [1].txt"));
        Check(time.Length==3&&time[0].Subject=="One change"&&time[1].Subject=="Rename path"&&time[2].Path=="README.md"&&
            (await repo.FileNames("")).Contains("Trail [1].txt"),"File timeline follows renames and literal paths");
        foreach(var point in time)await repo.PreviewChange("",new(point.Commit,point.Path,""));
        File.WriteAllText(Full("Trail [1].txt"),"Stashed path\n");
        await repo.Pack("Conflict");
        File.WriteAllText(Full("Trail [1].txt"),"New path\n");await repo.Save("New path");
        await repo.Unpack(await repo.Backpack());
        Check((await repo.Scan()).Parts[0].Unpacking && (await repo.Backpack()).Length==1,"Conflicted Backpack restore keeps backup");
        var comp=await repo.Compare("","Trail [1].txt");
        await repo.Resolve("",new("Trail [1].txt","incoming",comp.Stamp));
        Check(!(await repo.Scan()).Parts[0].Conflict && File.ReadAllText(Full("Trail [1].txt")).Trim()=="Stashed path","Resolve Backpack conflict from the app");
        await repo.Save("Resolved");
        File.WriteAllText(Full("Scratch.log"),"original");
        File.WriteAllText(Full("WolfGOAP/extra.txt"),"linked");
        await repo.Pack("Across projects");
        var pockets=(await repo.Backpack()).Where(s=>s.Name=="Across projects").ToArray();
        await G("config","core.excludesFile",Path.Combine(home,"exclude.txt"));
        File.WriteAllText(Path.Combine(home,"exclude.txt"),"/Scratch.log\n");
        File.WriteAllText(Full("Scratch.log"),"keep");
        await Reject(()=>repo.Unpack(pockets),"Move the existing");
        await repo.Unpack([pockets.Single(s=>s.Id=="WolfGOAP")]);
        Check(File.ReadAllText(Full("Scratch.log"))=="keep"&&File.ReadAllText(Full("WolfGOAP/extra.txt"))=="linked"&&
            (await repo.Backpack()).Count(s=>s.Name=="Across projects")==1,"Restore just the clean project without replacing ignored data");
    }
}
