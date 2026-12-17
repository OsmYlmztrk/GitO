using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models;

public sealed record GitDecisionEntry(string Commit, string Subject, string[] CoChangedPaths, bool Truncated);
public sealed record GitDecisionSide(string Commit, string Branch, string[] MatchingRefs, GitDecisionEntry[] History);

// Advisory evidence only. A merge head names a commit, not necessarily a branch.
// Never attach history unless all three index entries match the corresponding trees.
public sealed record GitDecisionContext(string Status, string Reason, GitDecisionSide Base,
    GitDecisionSide Ours, GitDecisionSide Theirs)
{
    public static GitDecisionContext Read(string repo, string path) => Read(repo, path, null);

    public static GitDecisionContext Read(string repo, string path, string expectedStages)
    {
        static GitDecisionContext Missing(string reason) => new("unavailable", reason, null, null, null);
        if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || path.Contains('\0') ||
            path.Split('/').Any(p => p is "" or "." or ".."))
            return Missing("invalid_path");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            string Git(params string[] args) =>
                RunAsync(repo, args, timeout.Token).GetAwaiter().GetResult();
            string Stages() => Git("ls-files", "--unmerged", "-z", "--", path).TrimEnd('\0');
            string Head() => Git("rev-parse", "--verify", "HEAD").TrimEnd('\r', '\n');
            string Branch() => Git("rev-parse", "--symbolic-full-name", "HEAD").TrimEnd('\r', '\n');
            var stages = Stages();
            if (expectedStages != null && stages != expectedStages.TrimEnd('\0'))
                return Missing("stale_stages");
            var rows = stages.Split('\0');
            if (rows.Length != 3) return Missing("incomplete_stages");

            var mergePath = Path.GetFullPath(Git("rev-parse", "--git-path", "MERGE_HEAD")
                .TrimEnd('\r', '\n'), Path.GetFullPath(repo));
            if (!File.Exists(mergePath)) return Missing("no_merge_head");
            string MergeHead() => File.ReadAllText(mergePath).TrimEnd('\r', '\n');
            var theirs = MergeHead();
            if (!IsOid(theirs)) return Missing("ambiguous_merge_head");
            var ours = Head();
            var branch = Branch();
            var common = Git("merge-base", "--all", ours, theirs).TrimEnd('\r', '\n');
            if (!IsOid(common)) return Missing("ambiguous_base");

            var commits = new[] { common, ours, theirs };
            for (var i = 0; i < commits.Length; i++)
            {
                var tree = Git("ls-tree", "--full-tree", "-z", commits[i], "--", path);
                var fields = tree.Split([' ', '\t'], 4);
                if (fields.Length != 4 || fields[1] != "blob" || fields[3] != path + "\0" ||
                    rows[i] != $"{fields[0]} {fields[2]} {i + 1}\t{path}")
                    return Missing("stage_mismatch");
            }

            GitDecisionSide Side(string commit, string label)
            {
                var refs = Git("for-each-ref", "--count=8", "--format=%(refname)",
                    "--points-at=" + commit, "refs/heads/", "refs/remotes/")
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                // Show only commits touching the exact path. Do not infer renames,
                // or treat a merge's combined diff as the work of one side.
                var range = commit == common ? common : common + ".." + commit;
                var log = Git("log", "-3", "--no-merges", "--no-show-signature", "--no-notes",
                    "--format=%H%x00%s", "-z", range, "--", path).Split('\0');
                var history = new List<GitDecisionEntry>();
                for (int i = 0; i + 1 < log.Length; i += 2)
                {
                    if (!IsOid(log[i])) throw new InvalidDataException();
                    var files = Git("diff-tree", "--no-commit-id", "--root", "--no-renames",
                        "--name-only", "-r", "-z", log[i], "--").Split('\0', StringSplitOptions.RemoveEmptyEntries)
                        .Where(f => f != path).Take(13).ToArray();
                    var subject = log[i + 1];
                    if (subject.Length > 240)
                        subject = subject[..(char.IsHighSurrogate(subject[239]) ? 239 : 240)] + "…";
                    history.Add(new(log[i], subject, files.Take(12).ToArray(), files.Length > 12));
                }
                return new(commit, label, refs, history.ToArray());
            }

            var result = new GitDecisionContext("available", null, Side(common, null),
                Side(ours, branch.StartsWith("refs/heads/", StringComparison.Ordinal) ? branch[11..] : null),
                Side(theirs, null));
            return stages == Stages() && ours == Head() && theirs == MergeHead() && branch == Branch()
                ? result : Missing("stale_stages");
        }
        catch (OperationCanceledException) { return Missing("timeout"); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException)
        {
            return Missing("history_unavailable");
        }
    }

    private static bool IsOid(string value) => value.Length is 40 or 64 && value.All(char.IsAsciiHexDigit);

    private static async Task<string> RunAsync(string repo, string[] args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = repo, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false, true),
        };
        foreach (var key in new[] { "GIT_INDEX_FILE", "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR" })
            start.Environment.Remove(key);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var flag in new[] { "--literal-pathspecs", "--no-lazy-fetch", "--no-optional-locks",
            "--no-replace-objects", "-c", "core.fsmonitor=false", "-c", "i18n.logOutputEncoding=UTF-8" })
            start.ArgumentList.Add(flag);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var proc = Process.Start(start) ?? throw new IOException();
        var errors = proc.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
        try
        {
            var buffer = new char[8192];
            var output = new StringBuilder();
            int read;
            while ((read = await proc.StandardOutput.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
            {
                if (output.Length + read > 1024 * 1024) throw new InvalidDataException();
                output.Append(buffer, 0, read);
            }
            await proc.WaitForExitAsync(token).ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            if (proc.ExitCode != 0) throw new IOException();
            return output.ToString();
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }
}
