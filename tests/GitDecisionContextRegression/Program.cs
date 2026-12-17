using System.Diagnostics;
using SourceGit.Models;

var root = Directory.CreateTempSubdirectory("gito-context-").FullName;
const string path = "Content/İş [1] ! test.uasset";
string Git(params string[] args)
{
    var start = new ProcessStartInfo("git")
    {
        WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
    };
    start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
    start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(root, "empty-config");
    foreach (var key in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE", "GIT_CONFIG_COUNT" })
        start.Environment.Remove(key);
    foreach (var arg in args) start.ArgumentList.Add(arg);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != (args[0] == "merge" ? 1 : 0)) throw new Exception(error);
    return output.TrimEnd('\r','\n');
}
void Write(string file, string content) => File.WriteAllText(Path.Combine(root, file), content);
string Commit(string message)
{
    Git("add", "--all");
    Git("commit", "-qm", message);
    return Git("rev-parse", "HEAD");
}
void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
try
{
    Git("init", "-q", "-b", "trunk");
    Git("config", "user.name", "Context test");
    Git("config", "user.email", "test@example.invalid");
    Directory.CreateDirectory(Path.Combine(root, "Content"));
    Write(path, "base");
    var common = Commit("base");
    Git("switch", "-c", "feature/test");
    Write(path, "theirs");
    Write("other [1].txt", "theirs");
    var theirs = Commit("Oncoming change");
    Git("switch", "trunk");
    Write(path, "ours");
    for (int i = 0; i < 15; i++) Write($"item {i}.txt", "ours");
    var modified = Commit("Başlık " + new string('x', 300));
    Write("Content/İş 1 ! test.uasset", "unrelated");
    var ours = Commit("ignore pathspec decoy");
    Check(GitDecisionContext.Read(root, path).Reason == "incomplete_stages", "Clean index");
    Git("merge", "feature/test");
    var index = File.ReadAllBytes(Path.Combine(root, ".git/index"));
    var disk = File.ReadAllBytes(Path.Combine(root, path));
    var stages = Git("ls-files", "-u", "-z");
    var result = GitDecisionContext.Read(root, path, stages);
    Check(result.Status == "available", "Three-way context " + result.Reason);
    Check(result.Base.Commit == common && result.Ours.Commit == ours && result.Theirs.Commit == theirs, "Correct tips");
    Check(result.Ours.Branch == "trunk" && result.Theirs.Branch == null &&
        result.Theirs.MatchingRefs.Contains("refs/heads/feature/test"), "Evidence and candidate refs distinguished");
    Check(result.Ours.History.Single().Commit == modified && result.Ours.History.Single().Subject.StartsWith("Başlık ") &&
        result.Ours.History.Single().Subject.Length <= 241, "Unicode subject and literal path filtering");
    Check(result.Ours.History.Single().CoChangedPaths.Length == 12 && result.Ours.History.Single().Truncated, "Bounded co-changes");
    Check(result.Theirs.History.Single().CoChangedPaths.SequenceEqual(new[] { "other [1].txt" }), "Co-changed path preserved");
    Check(result.Base.History.Single().Commit == common, "Root history");
    Check(GitDecisionContext.Read(root, path, "changed").Reason == "stale_stages", "Changed index snapshot");
    Check(GitDecisionContext.Read(root, "../outside").Reason == "invalid_path", "Reject escaping target");
    Check(index.SequenceEqual(File.ReadAllBytes(Path.Combine(root, ".git/index"))) &&
        disk.SequenceEqual(File.ReadAllBytes(Path.Combine(root, path))), "Index and target untouched");
    Write(".git/MERGE_HEAD", theirs + "\n" + common + "\n");
    Check(GitDecisionContext.Read(root, path).Reason == "ambiguous_merge_head", "Multiple heads");
    Write(".git/MERGE_HEAD", common + "\n");
    Check(GitDecisionContext.Read(root, path).Reason == "stage_mismatch", "Mismatch rejected");
    File.Delete(Path.Combine(root, ".git/MERGE_HEAD"));
    Check(GitDecisionContext.Read(root, path).Reason == "no_merge_head", "Unknown origin without merge head");
}
finally
{
    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        File.SetAttributes(file, FileAttributes.Normal);
    Directory.Delete(root, true);
}
