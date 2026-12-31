namespace Savepoint;

static class Practice
{
    public static async Task<Repository> Create(string home)
    {
        var baseDir=Path.Combine(home,"Practice");
        var root=Path.Combine(baseDir,"Yagi");
        if (File.Exists(Path.Combine(baseDir,"ready"))) return new(root,true);
        Directory.CreateDirectory(baseDir);
        async Task Seed(string dir) {
            Directory.CreateDirectory(dir);
            await Commands.Git(dir,"init","--initial-branch=main");
            await Commands.Git(dir,"config","user.name","Pierre");
            await Commands.Git(dir,"config","user.email","player@example.invalid");
            await Commands.Git(dir,"config","commit.gpgsign","false");
        }
        async Task Start(string dir,string name) {
            var remote=Path.Combine(baseDir,name+".git");
            await Commands.Git(baseDir,"init","--bare","--initial-branch=main",remote);
            await Commands.Git(dir,"remote","add","origin",remote);
            File.WriteAllText(Path.Combine(dir,"README.md"),$"# {name}\nA local practice project for SAVEPOINT.\n");
            await Commands.Git(dir,"add",".");
            await Commands.Git(dir,"commit","-m","First save");
            await Commands.Git(dir,"push","-u","origin","main");
        }
        await Seed(root);
        foreach (string name in new[]{"WolfGOAP","ImGui"}) {
            var sub=Path.Combine(root,name);
            await Seed(sub);
            await Start(sub,name);
            await Commands.Git(root,"submodule","add","--",Path.Combine(baseDir,name+".git"),name);
        }
        await Start(root,"Yagi");
        var paths=new[]{"README.md","Scenes/Forest.txt","Scenes/Meadow.txt","Music/Playlist.txt","Characters/Goat.txt",
            "Levels/Peak.txt","Notes.txt","Weather.txt","WolfGOAP/README.md","WolfGOAP/Actions.txt","WolfGOAP/Goals.txt"};
        foreach(var path in paths) {
            string file=Path.Combine(root,path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.AppendAllText(file,$"Added {Path.GetFileNameWithoutExtension(file)} to the mountain trail.\n");
        }
        File.WriteAllText(Path.Combine(baseDir,"ready"),"Local practice project");
        return new(root,true);
    }
}
