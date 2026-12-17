using SourceGit.Models;
using System.Diagnostics;

var root = Directory.CreateTempSubdirectory("gito-merge-");
try
{
    const string name = "BP [Test].uasset";
    var asset = Path.Combine(root.FullName, name);
    var output = Path.Combine(root.FullName, "output.uasset");
    // Optional real inputs are read only. All writes and LFS objects stay in this temporary repository.
    if (args.Length != 0 && (args.Length is not (2 or 4) || args[0] != "--live" ||
        (args.Length == 4 && args[2] != "--native")))
        throw new ArgumentException("Expected --live <shutdown-mixed-directory> [--native <evidence>]");
    var live = args.Length >= 2 ? Path.GetFullPath(args[1]) : null;
    string[] packages = ["", "BP_Fixture#Base.uasset", "BP_Fixture#Theirs.uasset", "BP_Fixture#Ours.uasset", "Merged.uasset"];
    byte[] Package(byte id) => live != null && id is >= 1 and <= 4
        ? File.ReadAllBytes(Path.Combine(live, packages[id]))
        : [0xc1, 0x83, 0x2a, 0x9e, id, .. new byte[96]];
    void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    (int Code, string Text) Git(params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = root.FullName, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var proc = Process.Start(info)!;
        var text = proc.StandardOutput.ReadToEnd();
        var error = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return (proc.ExitCode, text + error);
    }
    void Commit(byte id)
    {
        File.WriteAllBytes(asset, Package(id));
        if (Git("--literal-pathspecs","add","--",name).Code != 0 ||
            Git("-c","user.name=Test","-c","user.email=t@example.org","-c","commit.gpgsign=false","commit","-qm",id.ToString()).Code != 0)
            throw new Exception("Fixture failed");
    }
    Git("init","-q","-b","main");
    Git("config","--local","core.hooksPath",Path.Combine(root.FullName,".git","hooks"));
    Git("config","--local","rerere.enabled","false");
    if (live != null)
    {
        Check(Git("config","--local","lfs.storage",Path.Combine(root.FullName,".git","lfs")).Code == 0 &&
              Git("lfs","install","--local").Code == 0, "isolated Git LFS");
        File.WriteAllText(Path.Combine(root.FullName,".gitattributes"), "*.uasset filter=lfs diff=lfs merge=lfs -text\n");
        Check(Git("add",".gitattributes").Code == 0, "LFS attributes");
    }
    Commit(1);
    Git("checkout","-qb","other");
    Commit(2);
    Git("checkout","-q","main");
    Commit(3);
    Git("-c","user.name=Test","-c","user.email=t@example.org","merge","other");
    var index = Git("ls-files","-u").Text;
    Check(index.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length == 3, "three conflict stages");
    if (live != null)
    {
        byte[] stagePackages = [1, 3, 2]; // base, ours, theirs
        for (var stage = 1; stage <= 3; stage++)
        {
            var oid = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Package(stagePackages[stage-1])));
            Check(Git("show",$":{stage}:{name}").Text.Contains("oid sha256:" + oid), $"LFS conflict stage {stage}");
        }
        Check(Git("--literal-pathspecs","checkout","--ours","--",name).Code == 0, "load real working package");
        // An empty object store and a local-only missing endpoint simulate an offline checkout.
        var empty = Path.Combine(root.FullName, ".git", "empty-lfs");
        var missing = Git("-c","lfs.storage=" + empty, "-c","lfs.url=" + new Uri(empty).AbsoluteUri,
            "-c","lfs.skipdownloaderrors=false", "--literal-pathspecs","checkout-index","--stage=all","--temp","--",name);
        Check(missing.Code != 0 && missing.Text.Contains("smudge", StringComparison.OrdinalIgnoreCase)
            && File.ReadAllBytes(asset).SequenceEqual(Package(3)) && Git("ls-files","-u").Text == index,
            "missing LFS object blocks extraction without touching worktree or index");
    }
    var guard = new UnrealMergeGuard(asset, root.FullName);
    bool Matches(string path, byte id) => File.ReadAllBytes(path).SequenceEqual(Package(id));
    Check(Matches(guard.Backup,3),"persistent backup");
    UnrealBackup.Record(guard,asset,root.FullName);
    UnrealBackup.KeepRevision(guard,"Ours",asset);
    var original = UnrealBackup.List(root.FullName,root.FullName).Single(x => x.Label=="Ours");
    Check(UnrealBackup.List(root.FullName,Path.GetTempPath()).Count==0,"isolate repository backups");
    var stale = UnrealMergeGuard.Hash(asset);
    File.WriteAllBytes(asset,Package(9));
    try
    {
        await original.RestoreAsync(root.FullName,root.FullName,stale);
        throw new Exception("Unexpected overwrite after confirmation");
    }
    catch(IOException) {}
    Check(Matches(asset,9),"stale recovery confirmation");
    var undo = await original.RestoreAsync(root.FullName,root.FullName,UnrealMergeGuard.Hash(asset));
    Check(Matches(asset,3) && Matches(undo,9) && Git("ls-files","-u").Text==index,"restore keeps a backup and preserves conflict stages");
    File.WriteAllBytes(original.Source,Package(8));
    try
    {
        await original.RestoreAsync(root.FullName,root.FullName,UnrealMergeGuard.Hash(asset));
        throw new Exception("Damaged backup accepted");
    }
    catch(InvalidDataException) {}
    Check(Matches(asset,3),"tampered backup rejected");
    var report = new BlueprintMergeReport { Asset="Inventory",Kind="Data Asset",
        Changes=[new BlueprintMergeChange { Key="prop/Items",Resolution="conflict",Original="(A)",Ours="(B)",Theirs="(C)" }] };
    try { report.ValidateForMerge("Inventory"); throw new Exception("Old array report accepted"); }
    catch(InvalidDataException) {}
    report.Protocol=2;
    report.ValidateForMerge("Inventory");
    report.Written=true;
    try { report.ValidateForMerge("Inventory"); throw new Exception("Unresolved report accepted"); }
    catch(InvalidDataException) {}
    Check(true,"legacy aggregate and unresolved report rejected");
    report.Written=false;
    report.Summary.Conflicts=2;
    report.Conflicts=[new() { Group=0 },new() { Group=1 }];
    report.Changes[0].Group=0;
    report.Changes.Add(new() { Key="prop/Count", Group=1, Resolution="conflict" });
    var input = new UnrealDecisionPlan.Input("Inventory.uasset","index","working","base","ours","theirs","dll","0.2.0","build",2);
    var plan = new UnrealDecisionPlan(input,report);
    var payload = System.Text.Json.JsonSerializer.Serialize(new { id=plan.Id,
        decisions=plan.Decisions.Select(d=>new { id=d.Id, choice=d.Keys.Contains("prop/Count")?"ours":"theirs" }) });
    report.Changes.Reverse();
    foreach (var change in report.Changes) change.Group=1-change.Group;
    var reordered = new UnrealDecisionPlan(input,report);
    var resolved = reordered.Resolve(payload);
    Check(plan.Id==reordered.Id && resolved[0]=="ours" && resolved[1]=="theirs","stable identities after UE group renumbering");
    foreach (var changed in new[] { input with { Target="Other/Inventory.uasset" }, input with { Index="new" },
        input with { Working="new" }, input with { Base="new" }, input with { Ours="new" }, input with { Theirs="new" },
        input with { Plugin="new" }, input with { PluginVersion="new" }, input with { BuildId="new" }, input with { Protocol=1 } })
    {
        try { new UnrealDecisionPlan(changed,report).Resolve(payload); throw new Exception("Stale plan accepted"); }
        catch (InvalidDataException) {}
    }
    Check(true,"all ten plan input bindings enforced");
    try { plan.Resolve("{\"id\":\"old\"," + payload[1..]); throw new Exception("Duplicate JSON key accepted"); }
    catch (System.Text.Json.JsonException) {}
    Check(true,"duplicate JSON field rejected");
    var evidence = new GitDecisionContext("unavailable","not_merge",null,null,null);
    var folder = Directory.CreateDirectory(Path.Combine(root.FullName,"session")).FullName;
    Check(UnrealDecisionReview.Read(folder)==null,"legacy session without review");
    var pendingReview = reordered.Review(report,evidence);
    pendingReview.Write(folder);
    Check(UnrealDecisionReview.Read(folder).Changes.All(c=>c.Choice==null && c.Result==null),"no invented result");
    string Explained(string reason) => System.Text.Json.JsonSerializer.Serialize(new { id=plan.Id,
        decisions=plan.Decisions.Select(d=>new { id=d.Id, choice="theirs", reason }) });
    var explained = reordered.Resolve(Explained("Review İ"),out var reasons);
    var proposed = reordered.Review(report,evidence,explained,reasons);
    proposed.Write(folder);
    var snapshotReview = UnrealDecisionReview.Read(folder);
    Check(snapshotReview.Status=="planned" && snapshotReview.Changes.All(c=>c.Reason=="Review İ" && c.Result==c.Theirs),
        "reason survives group renumbering and snapshot replacement");
    foreach (var invalid in new[] { Explained("two\nlines"), Explained(new string('a',501)), Explained("x").Replace("\"reason\"", "\"other\"") })
    {
        try { reordered.Resolve(invalid); throw new Exception("Invalid reason accepted"); }
        catch (InvalidDataException) {}
    }
    Check(true,"multiline, oversized and unknown fields rejected");
    (proposed with { Status="verified" }).Write(folder);
    Check(UnrealDecisionReview.Read(folder)==null,"verified snapshot without digest rejected");
    File.WriteAllText(Path.Combine(folder,"review.json"),"{");
    Check(UnrealDecisionReview.Read(folder)==null,"partial snapshot ignored");
    var deleted = report.Changes.Single(c=>c.Key=="prop/Count");
    deleted.Original="10";
    deleted.Ours=null;
    deleted.Theirs="12";
    var blocked = new UnrealDecisionPlan(input,report);
    Check(blocked.Review(report,evidence).Changes.Single(c=>c.Key==deleted.Key).RequiresHuman,"delete/edit flagged");
    try { blocked.Resolve(payload.Replace(plan.Id,blocked.Id)); throw new Exception("Delete/edit accepted"); }
    catch (InvalidDataException e) when (e.Message.Contains("manual review")) {}
    Check(true,"delete/edit cannot proceed with a filled plan");
    var factLog = Path.Combine(folder,"facts.log");
    const string factPrefix = "LogGitBlueprintMergeTestCase: Display: FACT ";
    var assetReport = new BlueprintMergeReport { Kind="Data Asset", Changes=[
        new() { Key="prop/ExplicitAssets", Resolution="ours", Ours="(\"/Game/A.A\",\"/Game/B.B\")" }] };
    string[] values = ["item/ExplicitAssets[0] = /Game/A.A","item/ExplicitAssets[1] = /Game/B.B"];
    void Facts(params string[] rows) => File.WriteAllLines(factLog, rows.Select(row=>factPrefix+row));
    void RejectFacts(params string[] rows)
    {
        Facts(rows);
        try { BlueprintVerification.CheckFacts(factLog,assetReport); throw new Exception("Bad snapshot accepted"); }
        catch (InvalidDataException) {}
    }
    Facts(values);
    Check(BlueprintVerification.CheckFacts(factLog,assetReport)==1,"exact reference array reopened");
    RejectFacts(values[0]);
    RejectFacts(values[0],values[1],values[1]);
    RejectFacts(values[0],values[1],"item/ExplicitAssets[2] = /Game/C.C");
    RejectFacts("item/ExplicitAssets[0] = /Game/B.B","item/ExplicitAssets[1] = /Game/A.A");
    Check(true,"missing, duplicate, extra and reordered references rejected");
    assetReport.Changes=[new() { Key="row/A/Tag", Resolution="theirs", Theirs="abc" }];
    assetReport.Kind="Data Table";
    RejectFacts("row/A/Tag = xyz");
    RejectFacts("row/B/Tag = abc");
    Check(true,"changed or absent table fields rejected");
    const string actorPath = "Game/Content/__ExternalActors__/Maps/A/5/UI/ACTOR.uasset";
    Check(LevelAnalysis.LevelPath(actorPath)=="Game/Content/Maps/A.umap" &&
        LevelAnalysis.LevelPath(actorPath.Replace("Actors","Objects"))==null &&
        LevelAnalysis.LevelPath(actorPath.Replace("Maps",".."))==null, "actor mount and invalid paths");
    var levelFile = Path.Combine(folder,"level.json");
    var twin = new { path=actorPath,actorGuid=Guid.NewGuid(),label="Twin",result="analyzed",
        inBase=true,inOurs=true,inTheirs=true,existenceConflict=false,changes=Array.Empty<object>() };
    var second = twin with {path=actorPath.Replace("ACTOR","SECOND")};
    Dictionary<string,string[]> stages09 = new() { [actorPath]=["1","2","3"],[second.path]=["1","2","3"] };
    void WriteLevel(Guid guid,bool written=false,bool present=true) => File.WriteAllText(levelFile,
        System.Text.Json.JsonSerializer.Serialize(new {levelProtocol=1,level="/Game/Maps/A",written,
            problems=Array.Empty<string>(),actors=new[]{twin,second with {actorGuid=guid,inBase=present}}}));
    System.Text.Json.JsonElement ReadLevel() => LevelAnalysis.Read(levelFile,"/Game/Maps/A",stages09);
    WriteLevel(Guid.NewGuid());
    var comparison = LevelAnalysis.Review(ReadLevel());
    comparison.Write(folder);
    Check(UnrealDecisionReview.Read(folder).Changes.Select(c=>c.Key).Distinct().Count()==2,
        "same label actors retained by GUID in desktop review");
    foreach (var scenario in new[]{"duplicate","written","presence"})
    {
        WriteLevel(scenario=="duplicate"?twin.actorGuid:Guid.NewGuid(),scenario=="written",scenario!="presence");
        try { ReadLevel(); throw new Exception("Bad actor report accepted"); }
        catch (InvalidDataException) {}
    }
    Check(true,"duplicate GUID, written result and inconsistent presence refused");
    async Task Reject(Func<Task<bool>> stage)
    {
        try { await guard.ApplyAsync(output,stage); }
        catch (Exception e) when (e is IOException or InvalidDataException) { return; }
        throw new Exception("Expected refusal");
    }
    Task<bool> Stage() => Task.FromResult(Git("--literal-pathspecs","add","--force","--verbose","--",name).Code == 0);
    // A shutdown crash can leave both a valid report and a complete package.
    var review = Path.Combine(root.FullName, "review.json");
    var json = RegressionJson.Default.BlueprintMergeReport;
    File.WriteAllBytes(output, Package(4));
    var nativeLog = Path.Combine(root.FullName, "native.log");
    File.WriteAllText(nativeLog, "Message dialog closed, result: Ok, title: Packages Failed To Save\nLogExit: Exiting.");
    try
    {
        UnrealMergeGuard.NativeCandidate(0, output, nativeLog);
        throw new Exception("Save failure was accepted");
    }
    catch (IOException) {}
    Check(Matches(asset,3) && Git("ls-files","-u").Text==index, "native save error despite exit zero rejected");
    File.WriteAllText(nativeLog,"LogExit: Exiting.");
    Check(UnrealMergeGuard.NativeCandidate(0, output, nativeLog) == UnrealMergeGuard.Hash(output), "clean native candidate");
    Check(UnrealMergeGuard.NativeCandidate(0, output + ".missing", nativeLog) == null, "cancelled native result");
    if (args.Length == 4)
    {
        foreach (var scenario in new[] { "cancel", "save", "finish" })
        {
            var dir = Path.Combine(args[3],scenario);
            var code = int.Parse(File.ReadAllText(Path.Combine(dir,"exit.txt")));
            var file = Path.Combine(dir,"BP_Fixture.uasset");
            var log = Path.Combine(dir,"native.log");
            var size = new FileInfo(file).Length;
            Check(File.Exists(log) && scenario switch {
                "cancel" => code==0 && size==0,
                "save" => code!=0,
                _ => code==0 && size>0
            }, "native evidence " + scenario);
            try
            {
                var digest = UnrealMergeGuard.NativeCandidate(code,file,log);
                if (scenario!="cancel" || digest!=null) throw new Exception("Unexpected native result");
            }
            catch (IOException e) when ((scenario=="save" && e.Message.Contains("exited with code")) ||
                (scenario=="finish" && e.Message.Contains("reported an error"))) {}
            Check(Matches(asset,3) && Git("ls-files","-u").Text==index,"native replay " + scenario);
        }
    }
    foreach (var failure in new Exception[] { new IOException("disk full", unchecked((int)0x80070070)), new UnauthorizedAccessException() })
    {
        try
        {
            await guard.ApplyAsync(output, () => throw new Exception("unexpected stage"), copy: (_, temp) =>
            {
                File.WriteAllBytes(temp, [1,2,3]);
                throw failure;
            });
            throw new Exception("Unexpected write");
        }
        catch (Exception e) when (ReferenceEquals(e, failure)) {}
        Check(Matches(asset,3) && Matches(output,4) && Git("ls-files","-u").Text==index &&
            !root.EnumerateFiles("*.tmp").Any(), $"partial copy discarded {failure.HResult:X}");
    }
    var expectedAsset = live == null ? "Inventory" : "BP_Fixture";
    if (live != null)
        File.Copy(Path.Combine(live,"report.json"), review);
    else
        File.WriteAllText(review, System.Text.Json.JsonSerializer.Serialize(
            new BlueprintMergeReport { Protocol=2, Asset=expectedAsset, Written=true }, json));
    var clean = await BlueprintMergeReport.ReadResultAsync(review, output, expectedAsset, true, 0, json);
    Check(clean.Written, "clean interactive result accepted");
    foreach (var code in new[] { 1, 3, -1073741819 })
    {
        try
        {
            var saved = await BlueprintMergeReport.ReadResultAsync(review, output, expectedAsset, true, code, json);
            if (saved.Written)
                await guard.ApplyAsync(output, Stage);
            throw new Exception("Accepted failed editor exit");
        }
        catch (IOException e) when (e.Message.Contains(output)) {}
        Check(Matches(asset,3) && Matches(output,4) && File.Exists(review) && Git("ls-files","-u").Text == index,
            $"failed exit {code} preserves candidate, report, worktree and index");
    }
    File.WriteAllText(review, System.Text.Json.JsonSerializer.Serialize(
        new BlueprintMergeReport { Protocol=2, Asset="Inventory", Unsupported=["curve"] }, json));
    var pending = await BlueprintMergeReport.ReadResultAsync(review, output, "Inventory", false, 3, json);
    Check(!pending.Written && pending.Unsupported.Count == 1, "analysis exit 3 can report unsupported changes");
    foreach (var data in new byte[][] { [], new byte[128], "version https://git-lfs.github.com/spec/v1"u8.ToArray() })
    {
        File.WriteAllBytes(output,data);
        await Reject(() => throw new Exception("Unexpected stage"));
        Check(Matches(asset,3),"reject invalid output, bytes=" + data.Length);
    }
    File.WriteAllBytes(output,Package(4));
    var verified = UnrealMergeGuard.Hash(output);
    File.WriteAllBytes(output,Package(7));
    try
    {
        await guard.ApplyAsync(output,()=>throw new Exception("Unexpected stage"),verified);
        throw new Exception("Modified output accepted");
    }
    catch(IOException) {}
    Check(Matches(asset,3),"replaced candidate after validation");
    File.WriteAllBytes(output,Package(4));
    File.WriteAllBytes(asset,Package(5));
    await Reject(Stage);
    Check(Matches(asset,5),"external change before save");
    File.WriteAllBytes(asset,Package(3));
    if (OperatingSystem.IsWindows())
    {
        var attrs = File.GetAttributes(asset);
        try
        {
            File.SetAttributes(asset,attrs | FileAttributes.ReadOnly);
            await guard.ApplyAsync(output, () => throw new Exception("Read-only target staged"));
            throw new Exception("Read-only target replaced");
        }
        catch (UnauthorizedAccessException) {}
        finally { File.SetAttributes(asset,attrs); }
        Check(Matches(asset,3) && Git("ls-files","-u").Text==index, "Windows read-only target");
        using var locked = new FileStream(asset,FileMode.Open,FileAccess.Read,FileShare.Read);
        await Reject(() => throw new Exception("Unexpected stage with locked target"));
        Check(Matches(asset,3) && Git("ls-files","-u").Text==index, "target denies replacement");
    }
    var lockPath = Path.Combine(root.FullName,".git","index.lock");
    File.WriteAllText(lockPath,"");
    await Reject(Stage);
    Check(Matches(asset,3) && Git("ls-files","-u").Text == index,"locked index rollback");
    var transaction = new UnrealGitTransaction(root.FullName,name,"git");
    var snapshot = await transaction.ReadAsync();
    async Task RejectTransaction(string expected, string label)
    {
        try
        {
            await transaction.ApplyAsync(guard,output,verified,expected);
            throw new Exception("Expected rejection of " + label);
        }
        catch (IOException) {}
        Check(Matches(asset,3) && Git("ls-files","-u").Text==index,label);
    }
    await RejectTransaction(snapshot,"shared transaction preserves locked index");
    Check(File.Exists(lockPath),"external index lock preserved");
    File.Delete(lockPath);
    await RejectTransaction(snapshot+"changed","stale index cannot authorize write");
    using (File.Open(Path.Combine(root.FullName,".git","index.gito-writer"), FileMode.OpenOrCreate,FileAccess.Write,FileShare.None))
        await RejectTransaction(snapshot,"concurrent GitO writer rejected");
    await Reject(() => { File.WriteAllBytes(asset,Package(6)); return Task.FromResult(false); });
    Check(Matches(asset,6),"external change during rollback");
    File.WriteAllBytes(asset,Package(3));
    File.WriteAllText(Path.Combine(root.FullName,"other.txt"),"keep staged");
    Check(Git("add","other.txt").Code==0,"stage unrelated file");
    var unrelated = Git("ls-files","--stage","--","other.txt").Text;
    await transaction.ApplyAsync(guard,output,verified,snapshot);
    Check(unrelated.Length>0 && Git("ls-files","--stage","--","other.txt").Text==unrelated,
        "unrelated staged blob preserved");
    Check(Matches(asset,4) && Git("ls-files","-u").Text == "" && Matches(guard.Backup,3),"stage literal filename and keep backup");
    if (live != null)
        Check(Git("show",":" + name).Text.Contains("oid sha256:" + UnrealMergeGuard.Hash(output).ToLowerInvariant()),
            "staged LFS pointer matches verified mixed result");
}
finally
{
    foreach (var file in root.EnumerateFiles("*",SearchOption.AllDirectories))
        file.IsReadOnly = false;
    root.Delete(true);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(BlueprintMergeReport))]
internal partial class RegressionJson : System.Text.Json.Serialization.JsonSerializerContext {}
