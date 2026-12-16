using SourceGit.Models;
using System.Diagnostics;
using System.Security.Cryptography;
var lab = Path.GetFullPath(args[0]);
var temp = Directory.CreateTempSubdirectory("GitOLive-");
var repo = Path.Combine(temp.FullName, "repo");
const string path = "Content/GBMFixtures/BP_Fixture.uasset";
var file = Path.Combine(repo,path);
var output = Path.Combine(lab,"Evidence","LiveResult.uasset");
string Git(int expected,params string[] args)
{
    var cfg = new ProcessStartInfo("git"){WorkingDirectory=temp.FullName,RedirectStandardOutput=true,RedirectStandardError=true};
    foreach(var arg in args) cfg.ArgumentList.Add(arg);
    using var process=Process.Start(cfg)!;
    var text=process.StandardOutput.ReadToEnd();
    var error=process.StandardError.ReadToEnd();
    process.WaitForExit();
    if(process.ExitCode!=expected) throw new Exception(error);
    return text;
}
void Check(bool pass,string label)
{
    if(!pass) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
try
{
    Git(0,"clone","--no-hardlinks","-b","ours",lab,"repo");
    Git(1,"-C",repo,"-c","user.name=Demo","-c","user.email=demo@example.invalid","-c","rerere.enabled=false","merge","origin/theirs");
    string Index()=>Git(0,"-C",repo,"ls-files","-u","--",path);
    var before=Index();
    var original=File.ReadAllBytes(file);
    var guard=new UnrealMergeGuard(file,temp.FullName);
    Check(before.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length==3 && File.ReadAllBytes(guard.Backup).SequenceEqual(original),"LFS conflict backup");
    foreach (var version in new[]{"Base","Ours","Theirs"})
        UnrealMergeGuard.Validate(Path.Combine(lab,"Evidence","fixtures","BP_Fixture_"+version+".uasset"));
    try { UnrealMergeGuard.Validate(file); throw new Exception("accepted conflict pointer"); }
    catch(InvalidDataException) { Console.WriteLine("PASS reject LFS conflict text as package"); }
    var lockfile=Path.Combine(repo,".git","index.lock");
    File.WriteAllText(lockfile,"");
    bool failed=false;
    try
    {
        await guard.ApplyAsync(output,()=>{
            var ok=Git(128,"-C",repo,"--literal-pathspecs","add","--force","--verbose","--",path);
            failed=true;
            return Task.FromResult(false);
        });
    }
    catch(IOException) when(failed) {}
    File.Delete(lockfile);
    Check(failed && before==Index() && original.SequenceEqual(File.ReadAllBytes(file)),"locked Git index restores actual LFS conflict");
    var external=Path.Combine(lab,"Evidence","fixtures","BP_Fixture_Theirs.uasset");
    File.Copy(external,file,true);
    try { await guard.ApplyAsync(output,()=>throw new Exception("stage called")); }
    catch(IOException) {}
    Check(File.ReadAllBytes(external).SequenceEqual(File.ReadAllBytes(file)) && before==Index(),"preserve external Unreal save");
    File.WriteAllBytes(file,original);
    await guard.ApplyAsync(output,()=>{
        Git(0,"-C",repo,"--literal-pathspecs","add","--force","--verbose","--",path);
        return Task.FromResult(true);
    });
    var hash=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(output)));
    Check(Index()=="" && Git(0,"-C",repo,"show",":"+path).Contains("sha256:"+hash),"index points to live merged package");
    Check(Git(0,"-C",repo,"ls-files","-u").Split('\n',StringSplitOptions.RemoveEmptyEntries).Length==21,"other seven conflicts untouched");
}
finally
{
    foreach(var f in temp.EnumerateFiles("*",SearchOption.AllDirectories)) f.IsReadOnly=false;
    temp.Delete(true);
}
