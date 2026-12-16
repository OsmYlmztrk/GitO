using System.Diagnostics;
using System.Text;
using System.Text.Json;
using SourceGit.Models;

var format = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
string[] commands = ["capabilities", "status", "conflicts", "doctor", "analyze", "preview", "validate", "apply", "sessions", "session", "recover"];
var options = args.ToList();
var repo = Environment.CurrentDirectory;
string session = null;
UnrealSession journal = null;
var config = UnrealEngine.UsePortableData ? UnrealEngine.PortableData :
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"MyGitGUI");
string worker = null;
bool staged = false;
bool restored = false;
string Take(string option)
{
    int i = options.IndexOf(option);
    if (i < 0) return null;
    if (i+1 == options.Count) throw new ArgumentException($"Missing value for {option}");
    var value = options[i+1];
    options.RemoveRange(i,2);
    return value;
}

async Task<int> Run(string exe, string[] argv, Stream output)
{
    var info = new ProcessStartInfo(exe) { WorkingDirectory=repo, RedirectStandardOutput=true,
        RedirectStandardError=true, UseShellExecute=false, CreateNoWindow=true };
    info.Environment["GIT_TERMINAL_PROMPT"]="0";
    foreach (var key in new[] { "GIT_INDEX_FILE", "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR" })
        info.Environment.Remove(key);
    foreach (var arg in argv) info.ArgumentList.Add(arg);
    using var proc = Process.Start(info) ?? throw new IOException($"Cannot launch {exe}");
    var errors = proc.StandardError.ReadToEndAsync();
    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
    try
    {
        await proc.StandardOutput.BaseStream.CopyToAsync(output, limit.Token);
        await proc.WaitForExitAsync(limit.Token);
    }
    catch
    {
        if (!proc.HasExited) proc.Kill(true);
        throw;
    }
    var error = await errors;
    if (proc.ExitCode != 0 && exe == "git")
        throw new IOException(error.Trim());
    return proc.ExitCode;
}

async Task<string> Git(params string[] argv)
{
    using var buffer = new MemoryStream();
    await Run("git", argv, buffer);
    return Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd('\n','\r');
}

async Task<object> Execute()
{
    options.Remove("--json");
    repo = Path.GetFullPath(Take("--repo") ?? repo);
    var pluginArg = Take("--plugin");
    var planPath = Take("--plan");
    var sourceId = Take("--session");
    var approvedHash = Take("--expect-hash");
    var stage = options.Remove("--stage");
    var restore = options.Remove("--restore-working");
    var detach = options.Remove("--detach");
    worker = Take("--worker");
    var cmd = options.FirstOrDefault() ?? "--help";
    if (cmd is "--help" or "capabilities")
        return new { commands, usage="gito-cli <command> [repo-relative asset] [--repo path] [--plugin file.uplugin] [--plan decisions.json] [--json]",
            protocol=2, choices=new[]{"ours","theirs"}, writeCommand="apply", requiresStageFlag=true, maps=false,
            apply="apply <path> --plan <file> --session <preview-id> --expect-hash <sha256> --stage",
            validate="validate <path> --plan <file> --session <preview-id>", applyKinds=new[]{"Blueprint"},
            watch="session inspect --session <id>", background="--detach", portable=UnrealEngine.UsePortableData,
            recovery="recover --session <interrupted-apply-id> [--restore-working --expect-hash <sha256>]" };
    var reuse = cmd is "apply" or "validate";
    if (!commands.Contains(cmd) || options.Count > 2 || (cmd=="preview" || reuse) != (planPath!=null) ||
        (cmd=="apply")!=stage || (restore && cmd!="recover") || (stage || restore)!=(approvedHash!=null) ||
        (reuse || cmd is "session" or "recover")!=(sourceId!=null) ||
        (detach && worker!=null) || ((detach || worker!=null) && cmd is not ("analyze" or "preview" or "validate" or "apply")))
        throw new ArgumentException("Invalid arguments. See --help.");
    repo = await Git("rev-parse","--show-toplevel");
    var store = UnrealSession.Store(config,repo);
    if (cmd=="recover")
    {
        if (options.Count!=1) throw new ArgumentException("Recovery uses the stored target only.");
        var source = SessionCommands.Locate(store,sourceId);
        var last = UnrealSession.Read(source).Last();
        if (last.Operation!="apply" || last.Backup==null || last.Phase is not ("applying" or "failed") ||
            (!last.Final && !UnrealSession.Interrupted(last)))
            throw new IOException("No interrupted write to recover. Inspect this session first.");
        var backup = UnrealBackup.List(config,repo).SingleOrDefault(b=>b.Source==last.Backup && b.Label=="Working copy")
            ?? throw new IOException("Original package is missing or is not restorable for this repository.");
        var folder = Path.GetDirectoryName(backup.Source)!;
        var relative = Path.GetRelativePath(repo,backup.Target).Replace('\\','/');
        if (relative!=last.Target || !File.Exists(Path.Combine(folder,"applying")) ||
            UnrealMergeGuard.Hash(backup.Source)!=backup.Digest ||
            (File.GetAttributes(folder) & FileAttributes.ReparsePoint)!=0)
            throw new IOException("Recovery metadata or backup mismatch.");
        var written = File.ReadAllText(Path.Combine(folder,"candidate.sha256"));
        if (written!=File.ReadAllText(Path.Combine(source,"verified.sha256")))
            throw new IOException("Candidate identity changed.");
        var recorded = File.ReadAllText(Path.Combine(folder,"conflict.stages"));
        var tx = new UnrealGitTransaction(repo,relative,"git");
        var current = UnrealMergeGuard.Hash(backup.Target);
        if (await tx.ReadAsync()!=recorded || (current!=written && current!=backup.Digest))
            throw new IOException("Conflict or working file changed outside this session. Nothing restored.");
        if (current==backup.Digest || !restore)
            return new {target=relative, current, restoreAvailable=current!=backup.Digest, restored=false};
        if (!written.Equals(approvedHash,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Recovery requires the exact candidate SHA-256.");
        var index = await Git("rev-parse","--path-format=absolute","--git-path","index");
        using var writer = new FileStream(index+".gito-writer",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        using var locked = new FileStream(index+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,
            4096,FileOptions.DeleteOnClose);
        if (await tx.ReadAsync()!=recorded) throw new IOException("Conflict changed during recovery.");
        var writeId = Guid.ParseExact(File.ReadAllText(Path.Combine(folder,"write.id")),"N");
        var displaced = backup.Target+"."+writeId.ToString("N")+".tmp.previous";
        if (File.Exists(displaced))
        {
            if ((File.GetAttributes(displaced) & FileAttributes.ReparsePoint)!=0 ||
                UnrealMergeGuard.Hash(displaced)!=backup.Digest)
                throw new IOException("Displaced bytes changed. Manual recovery required.");
            File.Move(displaced,Path.Combine(folder,"recovered.previous"));
        }
        journal = new UnrealSession(config,repo,relative,cmd);
        session = journal.Folder;
        journal.Write("recovering","Restoring the working file from session "+sourceId);
        journal.Backup = await backup.RestoreAsync(config,repo,written);
        restored = true;
        return new {target=relative, restored, backup=journal.Backup, staged=false};
    }
    if (cmd=="sessions") return SessionCommands.List(store);
    if (cmd=="session")
    {
        if (options.ElementAtOrDefault(1)!="inspect") throw new ArgumentException("Use session inspect --session <id>.");
        return SessionCommands.Inspect(store,sourceId);
    }
    var raw = await Git("ls-files","--unmerged","-z");
    var conflicts = raw.Split('\0',StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.Split('\t',2)).GroupBy(pair => pair[1],StringComparer.Ordinal)
        .Select(g => new { path=g.Key, unreal=UnrealEngine.IsAssetFile(g.Key),
            stages=g.Select(pair=>pair[0]).OrderBy(stage=>stage[^1]).ToArray() }).ToArray();
    if (cmd=="status") return new { repo, count=conflicts.Length, unreal=conflicts.Count(c=>c.unreal) };
    if (cmd=="conflicts") return new { repo, conflicts };
    var target = options.ElementAtOrDefault(1)?.Replace('\\','/') ??
        (cmd=="doctor" ? conflicts.FirstOrDefault(c=>c.unreal)?.path ?? "Content/probe.uasset" : null);
    if (target == null) throw new ArgumentException("Specify the exact repository-relative asset path.");
    var path = Path.Combine(repo,target);
    var project = UnrealEngine.FindProject(path);
    var editor = project == null ? null : UnrealEngine.FindEditor(project);
    var plugin = pluginArg != null ? Path.GetFullPath(pluginArg) :
        project == null ? null : UnrealEngine.FindMergePlugin(project,config);
    var bin = plugin == null ? null : Path.Combine(Path.GetDirectoryName(plugin),"Binaries","Win64");
    var dll = bin == null ? null : Path.Combine(bin,"UnrealEditor-GitBlueprintMerge.dll");
    var engineBin = editor == null ? null : Path.GetDirectoryName(editor);
    var issue = UnrealEngine.CompatibilityError(editor,plugin);
    var ready = issue == null;
    var build = UnrealEngine.BuildId(bin);
    var version = UnrealEngine.PluginVersion(plugin);
    if (cmd=="doctor")
    {
        string lfs = null, media = null;
        try
        {
            lfs = await Git("lfs","version");
            media = (await Git("lfs","env")).Split('\n')
                .FirstOrDefault(s => s.StartsWith("LocalMediaDir=",StringComparison.Ordinal))?[14..].TrimEnd('\r');
        }
        catch (IOException) { lfs = null; }
        var missing = new List<string>();
        int pointers = 0;
        foreach (var entry in conflicts.Where(c => c.unreal && (options.Count == 1 || c.path == target))
                     .SelectMany(c => c.stages).Distinct())
        {
            var blob = entry.Split(' ')[1];
            if (long.Parse(await Git("cat-file","-s",blob)) >= 1024) continue;
            var pointer = await Git("cat-file","blob",blob);
            if (!pointer.StartsWith("version https://git-lfs.github.com/spec/",StringComparison.Ordinal)) continue;
            pointers++;
            var oid = pointer.Split('\n').FirstOrDefault(s=>s.StartsWith("oid sha256:",StringComparison.Ordinal))?[11..];
            if (media == null || oid?.Length != 64 || !oid.All(Uri.IsHexDigit) ||
                !File.Exists(Path.Combine(media,oid[..2],oid[2..4],oid)))
                missing.Add(blob);
        }
        ready &= missing.Count == 0;
        return new { repo, project, editor, plugin, version, build, ready, issue, lfs, pointers, missing };
    }
    var item = conflicts.SingleOrDefault(c=>c.path==target);
    if (item == null || !UnrealEngine.SupportsMergePath(target) ||
        item.stages.Length!=3 || item.stages.Any(s=>!s.StartsWith("100",StringComparison.Ordinal)))
        throw new InvalidDataException("Expected a regular three-way .uasset conflict. Maps and external actors are unsupported.");
    if (!ready) throw new InvalidDataException(issue);
    path = UnrealBackup.CheckTarget(repo,target.Replace('/',Path.DirectorySeparatorChar));
    if (detach) return await SessionCommands.Detach(args,store);
    journal = new UnrealSession(config,repo,target,cmd,worker);
    session = journal.Folder;
    var pluginHash = UnrealMergeGuard.Hash(dll);
    var descriptor = UnrealMergeGuard.Hash(plugin);
    var working = UnrealMergeGuard.Hash(path);
    var package = UnrealEngine.GetPackageName(project,path) ?? throw new InvalidDataException("Invalid content path");
    var name = Path.GetFileNameWithoutExtension(path);
    var transaction = new UnrealGitTransaction(repo,target,"git");
    var snapshot = string.Concat(item.stages.Select(s=>s+"\t"+target+"\0"));
    var sides = new[]{"Base","Ours","Theirs"};
    var files = sides.Select(side=>Path.Combine(session,$"{name}#{side}.uasset")).ToArray();
    for (int i=0;i<3;i++)
    {
        var fields = item.stages[i].Split(' ');
        if (fields[2]!=(i+1).ToString()) throw new InvalidDataException("Missing stage");
        await using (var file=File.Create(files[i]))
            await Run("git",["cat-file","--filters","--path="+target,fields[1]],file);
        UnrealMergeGuard.Validate(files[i]);
        if (long.Parse(await Git("cat-file","-s",fields[1])) < 1024)
        {
            var pointer = await Git("cat-file","blob",fields[1]);
            if (pointer.StartsWith("version https://git-lfs.github.com/spec/",StringComparison.Ordinal) &&
                !pointer.Split('\n').Contains("oid sha256:"+UnrealMergeGuard.Hash(files[i]).ToLowerInvariant()))
                throw new InvalidDataException("LFS hash mismatch");
        }
    }
    var hashes = files.Select(UnrealMergeGuard.Hash).ToArray();
    if (stage && !hashes.Contains(working))
        throw new InvalidDataException("Working bytes differ from all three Git stages. Preserve local edits and review manually.");
    async Task CheckInputs()
    {
        if (await transaction.ReadAsync() != snapshot ||
            working!=UnrealMergeGuard.Hash(path) || !files.Select(UnrealMergeGuard.Hash).SequenceEqual(hashes) ||
            pluginHash!=UnrealMergeGuard.Hash(dll) || descriptor!=UnrealMergeGuard.Hash(plugin) ||
            build!=UnrealEngine.BuildId(bin) || build!=UnrealEngine.BuildId(engineBin))
            throw new InvalidDataException("Conflict, inputs or plugin changed. Reanalyze.");
    }
    async Task<int> Unreal(string phase, params string[] extra)
    {
        await CheckInputs();
        var command = phase=="facts" ? "GitBlueprintMergeTestCase" : "GitBlueprintMerge";
        journal.Write(phase,phase switch {
            "analysis"=>"Comparing Base, Ours and Theirs", "preview"=>"Building a separate package",
            "validate"=>"Reopening and compiling the candidate", _=>"Checking saved values against the plan" });
        var log = Path.Combine(session,phase+".log");
        var code = await Run(Path.Combine(engineBin,"UnrealEditor-Cmd.exe"),
            [project,"-run="+command,"-PLUGIN="+plugin,"-EnablePlugins=GitBlueprintMerge",
             "-unattended","-nullrhi","-nopause","-nosplash","-NoP4","-NoSound","-NoCrashDialog",
             "-abslog="+log,..extra], Stream.Null);
        if (code==0 || (phase=="analysis" && code is 1 or 3))
            UnrealMergeGuard.CheckEditorLog(log,plugin);
        return code;
    }
    var common = sides.Select((s,i)=>$"-{s}={files[i]}").Append("-PackageName="+package).ToArray();
    var analysis = Path.Combine(session,"analysis.json");
    var exit = await Unreal("analysis",[..common,"-Report="+analysis]);
    var report = await BlueprintMergeReport.ReadResultAsync(analysis,null,name,false,exit,CliJson.Default.BlueprintMergeReport);
    var plan = new UnrealDecisionPlan(new(target,string.Join("\n",item.stages),working,hashes[0],hashes[1],hashes[2],
        pluginHash+":"+descriptor,version,build,report.Protocol), report);
    await CheckInputs();
    journal.Automatic = report.Changes.Count(c=>!c.IsConflict);
    journal.Pending = plan.Decisions.Count;
    journal.Write("analyzed",$"{report.Kind} · {report.Unsupported.Count} unsupported changes");
    if (cmd=="analyze")
        return new { plan.Id, report.Kind, plan.Inputs, plan.Decisions, report.Unsupported, report.Changes,
            automatic=journal.Automatic, pending=journal.Pending,
            template=new {plan.Id, decisions=plan.Decisions.Select(d=>new { d.Id,d.Choice })} };
    if (report.Unsupported.Count!=0) throw new InvalidDataException("Unsupported changes require manual review.");
    if (stage && report.Kind!="Blueprint") throw new InvalidDataException("CLI staging is limited to Blueprint in this preview.");
    var planText = File.ReadAllText(planPath);
    var choices = plan.Resolve(planText);
    File.WriteAllText(Path.Combine(session,"plan.json"),planText);
    journal.Decided = choices.Count;
    journal.Pending = 0;
    using (var doc = JsonDocument.Parse(planText))
    {
        var byId = plan.Decisions.ToDictionary(d=>d.Id);
        var labels = doc.RootElement.GetProperty("decisions").EnumerateArray().Select(d =>
            d.GetProperty("choice").GetString()+"   ·   "+byId[d.GetProperty("id").GetString()].Text);
        journal.Write("decisions",choices.Count==0 ? "No manual decisions" : string.Join("\n",labels));
    }
    var choiceFile = Path.Combine(session,"choices.json");
    File.WriteAllText(choiceFile,JsonSerializer.Serialize(choices));
    var candidate = Path.Combine(session,Path.GetFileName(target));
    var review = Path.Combine(session,"preview.json");
    if (reuse)
    {
        var source = SessionCommands.Locate(store,sourceId);
        var last = UnrealSession.Read(source).Last();
        if (last.Operation!="preview" || last.Target!=target || !last.Final || last.Phase!="verified")
            throw new InvalidDataException("A successful preview for this conflict is required.");
        var priorChoices = plan.Resolve(File.ReadAllText(Path.Combine(source,"plan.json")));
        if (choices.Any(c=>priorChoices[c.Key]!=c.Value))
            throw new InvalidDataException("Choices changed since preview.");
        File.Copy(Path.Combine(source,Path.GetFileName(target)),candidate);
        File.Copy(Path.Combine(source,"preview.json"),review);
        var digest = UnrealMergeGuard.Hash(candidate);
        if (digest!=File.ReadAllText(Path.Combine(source,"verified.sha256")) ||
            (stage && !digest.Equals(approvedHash,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Preview hash differs from the approved package.");
        journal.Write("reused","Checking preview "+sourceId);
        exit = 0;
    }
    else
        exit = await Unreal("preview",[..common,"-Report="+review,"-Choices="+choiceFile,"-Output="+candidate]);
    var result = await BlueprintMergeReport.ReadResultAsync(review,candidate,name,true,exit,CliJson.Default.BlueprintMergeReport);
    if (!result.Written || result.Protocol!=2 || result.Kind!=report.Kind || result.EditedByHand ||
        result.LeftOut.Count!=0 || result.Unsupported.Count!=0 || result.Summary.Resolved!=choices.Count)
        throw new InvalidDataException("Incomplete preview");
    var byKey = result.Changes.ToDictionary(c=>c.Key,StringComparer.Ordinal);
    if (byKey.Count!=report.Changes.Count || report.Changes.Any(c=>!byKey.TryGetValue(c.Key,out var changed) ||
        changed.Ours!=c.Ours || changed.Theirs!=c.Theirs || changed.Original!=c.Original ||
        changed.Resolution!=(c.IsConflict ? choices[c.Group.Value] : c.Resolution)))
        throw new InvalidDataException("Preview decisions differ from plan");
    UnrealMergeGuard.Validate(candidate);
    var hash = UnrealMergeGuard.Hash(candidate);
    if (await Unreal("validate","-Validate="+candidate,"-ExpectedAsset="+name)!=0 || hash!=UnrealMergeGuard.Hash(candidate))
        throw new InvalidDataException("Candidate failed validation");
    int checkedValues = 0;
    if (result.Kind=="Blueprint")
    {
        if (await Unreal("facts","-Dump="+candidate)!=0 || hash!=UnrealMergeGuard.Hash(candidate))
            throw new InvalidDataException("Could not reopen the verified Blueprint.");
        checkedValues = BlueprintVerification.CheckFacts(Path.Combine(session,"facts.log"),result);
    }
    await CheckInputs();
    File.WriteAllText(Path.Combine(session,"verified.sha256"),hash);
    if (stage)
    {
        var guard = new UnrealMergeGuard(path,config) { WriteId=Guid.NewGuid() };
        if (guard.OriginalHash!=working) throw new IOException("Working file changed before backup.");
        UnrealBackup.Record(guard,path,repo);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(guard.Backup)!,"write.id"),guard.WriteId.Value.ToString("N"));
        journal.Backup = guard.Backup;
        for (int i=0;i<3;i++) UnrealBackup.KeepRevision(guard,sides[i],files[i]);
        await CheckInputs();
        journal.Write("applying",$"Verified {checkedValues} changes. Staging only {target}");
        await transaction.ApplyAsync(guard,candidate,hash,snapshot);
        staged = true;
    }
    return new { plan.Id, candidate, hash, validated=true, checkedValues, staged, backup=journal.Backup };
}

int Finish(bool success,object data,string error)
{
    var payload = JsonSerializer.Serialize(new {schemaVersion=1,success,data,error,session,sessionId=journal?.Id,staged},format);
    if (journal!=null)
    {
        try
        {
            var result = Path.Combine(session,"outcome.json");
            File.WriteAllText(result+".tmp",payload);
            File.Move(result+".tmp",result);
            if (!success) journal.Write("failed",error,true);
            else if (restored) journal.Write("restored","Original working file recovered. Index unchanged.",true);
            else if (staged) journal.Write("staged","Verified target staged. No commit created.",true);
            else if (File.Exists(Path.Combine(session,"verified.sha256")))
                journal.Write("verified","Package verified. No worktree or index changes.",true);
            else journal.Write("complete","Analysis ready. Review the decision template.",true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Cannot persist final session status. "+e.Message);
        }
    }
    if (worker==null) Console.WriteLine(payload);
    return success ? 0 : 1;
}

try
{
    return Finish(true,await Execute(),null);
}
catch (Exception error)
{
    return Finish(false,null,error.Message);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(BlueprintMergeReport))]
internal partial class CliJson : System.Text.Json.Serialization.JsonSerializerContext {}
