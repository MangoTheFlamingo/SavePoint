using Savepoint;
using static Savepoint.Commands;

static class HistoryChecks
{
    public static async Task Run(string home) {
        var root=Path.Combine(home,"timeline");Directory.CreateDirectory(root);
        async Task<string> G(params string[] args)=>await Git(root,args);
        void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS "+title);}
        async Task Reject(Func<Task<string>> action,string fragment){
            try {await action();} catch(Exception ex) when(ex.Message.Contains(fragment)){Check(true,fragment);return;}
            throw new Exception("Expected rejection: "+fragment);
        }
        await G("init","-b","main");
        await G("config","user.name","Trail Tester");await G("config","user.email","tester@example.invalid");
        await G("config","commit.gpgsign","false");
        var repo=new Repository(root);
        await repo.Scan();
        Check((await repo.History("")).Length==0,"Empty history");
        const string file="Trail [day] é.txt";
        string Full(string path)=>Path.Combine(root,path);
        void Write(string path,string s)=>File.WriteAllText(Full(path),s+"\n");
        void Trail(string s)=>Write(file,s);
        Trail("Meadow");Write("pack.txt","Water");Write("old name.txt","Path");
        File.WriteAllBytes(Full("map.bin"),[1,0,2,0,255]);
        await repo.Save("Set out");
        string first=await G("rev-parse","HEAD");
        Trail("Summit");File.Delete(Full("pack.txt"));
        File.Move(Full("old name.txt"),Full("new name.txt"));
        File.WriteAllBytes(Full("map.bin"),[8,0,3]);
        await repo.Save("New trail");
        string second=await G("rev-parse","HEAD");
        var saves=await repo.History("");
        Check(saves.Length==2&&saves[1].Commit==first&&saves[0].Subject=="New trail","History lists newest first");
        Check((await repo.History("",1)).Single().Commit==first,"History pagination");
        Check((await repo.Details("",first)).Files.All(f=>f.Kind=="New"),"Initial save changes");
        var info=await repo.Details("",second);
        Check(info.Files.Count==4&&info.Files.Any(f=>f.Previous=="old name.txt"&&f.Path=="new name.txt"),"Modified, deleted, renamed and binary");
        var request=new HistoricalRequest(first,file,second);
        Check((await repo.PreviewChange("",request)).Contains("+Meadow"),"First save preview");
        var diff=await repo.PreviewChange("",new(second,file,second));
        Check(diff.Contains("+Summit")&&diff.Contains("-Meadow"),"Historical diff");
        await Reject(()=>repo.Restore("",new(first,"../file",second)),"not changed");
        await Reject(()=>repo.Restore("",new(first,file,first)),"current version changed");
        Trail("Do not replace");await G("add","--",file);
        await Reject(()=>repo.Restore("",request),"Nothing was overwritten");
        Check(File.ReadAllText(Full(file)).Trim()=="Do not replace","Staged file intact");
        await G("restore","--staged","--worktree","--",file);
        Write("other.txt","Unsaved");await repo.Restore("",request);
        Check(File.ReadAllText(Full(file)).Trim()=="Meadow" && File.ReadAllText(Full("other.txt")).Trim()=="Unsaved"
            &&await G("diff","--cached","--name-only")==""&&await G("rev-parse","HEAD")==second,"Single unstaged restore");
        await repo.Restore("",new(second,"pack.txt",second));
        Check(File.ReadAllText(Full("pack.txt")).Trim()=="Water","Recover deleted file");
        await repo.Restore("",new(first,"map.bin",second));
        Check(File.ReadAllBytes(Full("map.bin")).SequenceEqual(new byte[]{1,0,2,0,255}),"Binary restore exact");
        await Reject(()=>repo.Undo("",new(second,"",second,"discard")),"Save your changes");
        await repo.Save("Restored files");
        string third=await G("rev-parse","HEAD");
        Write("later.txt","Later");await repo.Save("Keep this");
        string fourth=await G("rev-parse","HEAD");
        await repo.Undo("",new(third,"",fourth));
        Check(await G("rev-parse","HEAD^")==fourth&&await G("show","HEAD:"+file)=="Summit"&&File.Exists(Full("later.txt")),"Undo older save preserves later history");
        Trail("Higher");await repo.Save("Go higher");
        string latest=await G("rev-parse","HEAD");
        await repo.Undo("",new(second,"",latest));
        Check((await repo.Scan()).Parts[0].Reverting,"Conflicting undo detected");
        await repo.CancelUndo("");
        Check(await G("rev-parse","HEAD")==latest&&File.ReadAllText(Full(file)).Trim()=="Higher","Cancel undo");
        await repo.Undo("",new(second,"",latest));
        var conflict=await repo.Compare("",file);
        Check(conflict.Draft?.Contains("<<<<<<<")==true,"Editable conflict draft");
        await Reject(()=>repo.Resolve("",new(file,"manual",conflict.Stamp,conflict.Draft)),"markers");
        await repo.Resolve("",new(file,"manual",conflict.Stamp,"Hand edited\nSecond line\n"));
        await repo.Finish("");
        Check(await G("show","HEAD:"+file)=="Hand edited\nSecond line"&&!(await repo.Scan()).Parts[0].Reverting,"Manual undo conflict resolution");
        var tip=await G("rev-parse","HEAD");
        var parent=await G("rev-parse","HEAD^");
        Write("extra.txt","Keep this too");
        await repo.Undo("",new(tip,"",tip,"keep"));
        Check(await G("rev-parse","HEAD")==parent && File.ReadAllText(Full(file)).StartsWith("Hand edited") &&
             File.Exists(Full("extra.txt")),"Remove local tip, keep saved and unrelated edits");
        await repo.Save("Retry");
        var retry=await G("rev-parse","HEAD");
        await repo.Undo("",new(retry,"",retry,"discard"));
        Check(await G("rev-parse","HEAD")==parent&&!File.Exists(Full("extra.txt")) && (await repo.Scan()).Parts[0].Files.Count==0,"Discard local tip without a reversing save");
        await G("update-ref","refs/remotes/origin/main",parent);
        await Reject(()=>repo.Undo("",new(parent,"",parent,"discard")),"Reopen");
        await repo.Undo("",new(parent,"",parent));
        Check(await G("rev-parse","HEAD^")==parent,"Shared tip uses a reversing save");
        await G("switch","--orphan","empty");
        Write("new.txt","First");
        await repo.Save("First");
        var initial=await G("rev-parse","HEAD");
        await repo.Undo("",new(initial,"",initial,"keep"));
        Check((await repo.Scan()).Parts[0].Head=="" && File.Exists(Full("new.txt")),"Remove only save, keep files");
        await repo.Save("Once more");
        initial=await G("rev-parse","HEAD");
        await repo.Undo("",new(initial,"",initial,"discard"));
        Check((await repo.Scan()).Parts[0].Head=="" && !File.Exists(Full("new.txt")),"Remove only save and files");
    }
}
