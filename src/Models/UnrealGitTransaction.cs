using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models;

// Only the final write holds Git's index lock. Use a private index to run the
// actual clean filter, then prove that its blob expands to the validated bytes.
internal sealed class UnrealGitTransaction(string repo, string target, string git)
{
    private async Task<string> GitAsync(string index, params string[] args)
    {
        var info = new ProcessStartInfo(git)
        {
            WorkingDirectory = repo, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var key in new[] { "GIT_INDEX_FILE", "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR" })
            info.Environment.Remove(key);
        if (index != null)
            info.Environment["GIT_INDEX_FILE"] = index;
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.ArgumentList.Add("--literal-pathspecs");
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        using var proc = Process.Start(info) ?? throw new IOException("Cannot start Git.");
        var output = proc.StandardOutput.ReadToEndAsync();
        var error = proc.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await proc.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!proc.HasExited) proc.Kill(true);
            await proc.WaitForExitAsync().ConfigureAwait(false);
            throw new IOException("Git did not finish within three minutes.");
        }
        var text = await output.ConfigureAwait(false);
        var stderr = await error.ConfigureAwait(false);
        if (proc.ExitCode != 0)
            throw new IOException($"Git {args[0]} failed. {stderr.Trim()}");
        return text.TrimEnd('\r','\n');
    }

    public async Task<string> ReadAsync()
    {
        var raw = await GitAsync(null,"ls-files","--unmerged","-z","--",target).ConfigureAwait(false);
        var rows = raw.Split('\0',StringSplitOptions.RemoveEmptyEntries);
        if (rows.Length != 3 || rows.Where((row,i) =>
            !row.StartsWith("100",StringComparison.Ordinal) ||
            !row.EndsWith($" {i+1}\t{target}",StringComparison.Ordinal)).Any())
            throw new IOException("Expected a three-way conflict on a regular file. Refresh and restart.");
        return raw;
    }

    private async Task VerifyAsync(string expected)
    {
        if (expected != await ReadAsync().ConfigureAwait(false))
            throw new IOException("Conflict changed. Refresh and restart.");
    }

    public async Task ApplyAsync(UnrealMergeGuard guard, string candidate, string hash, string expected)
    {
        var index = await GitAsync(null,"rev-parse","--path-format=absolute","--git-path","index").ConfigureAwait(false);
        if (!Path.IsPathFullyQualified(index) || (File.GetAttributes(index) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Invalid Git index path.");
        var working = UnrealBackup.CheckTarget(repo, target.Replace('/',Path.DirectorySeparatorChar));
        using var writer = AcquireWriter(index);
        await VerifyAsync(expected).ConfigureAwait(false);
        var folder = Path.GetDirectoryName(guard.Backup)!;
        File.WriteAllText(Path.Combine(folder,"conflict.stages"),expected);
        File.WriteAllText(Path.Combine(folder,"candidate.sha256"),hash);
        var pending = Path.Combine(folder,"applying");
        File.WriteAllText(pending,DateTime.UtcNow.ToString("O"));
        await guard.ApplyAsync(candidate, async () =>
        {
            // On Windows deny edits and renames until the staged blob is published.
            using var read = File.OpenRead(working);
            if (UnrealMergeGuard.Hash(working) != hash)
                throw new IOException("Working file changed before Git add.");
            await VerifyAsync(expected).ConfigureAwait(false);
            var draft = index + ".gito-" + Guid.NewGuid().ToString("N");
            var lockPath = index + ".lock";
            bool owned = false;
            try
            {
                File.Copy(index,draft);
                var prior = UnrealMergeGuard.Hash(draft);
                if (prior != UnrealMergeGuard.Hash(index)) throw new IOException("Git index changed during copy.");
                await VerifyAsync(expected).ConfigureAwait(false);
                await GitAsync(draft,"add","--force","--",target).ConfigureAwait(false);
                var row = await GitAsync(draft,"ls-files","--stage","-z","--",target).ConfigureAwait(false);
                if (!row.EndsWith($" 0\t{target}\0",StringComparison.Ordinal) || row.Count(ch=>ch=='\0') != 1)
                    throw new IOException("Git did not resolve the requested file.");
                var blob = row.Split(' ',3)[1];
                var attr = await GitAsync(draft,"check-attr","-z","filter","--",target).ConfigureAwait(false);
                if (attr.EndsWith("\0lfs\0",StringComparison.Ordinal))
                {
                    if (!long.TryParse(await GitAsync(draft,"cat-file","-s",blob).ConfigureAwait(false), out var length) || length > 1024)
                        throw new IOException("Git LFS did not produce a pointer.");
                    var pointer = await GitAsync(draft,"cat-file","blob",blob).ConfigureAwait(false);
                    if (pointer != $"version https://git-lfs.github.com/spec/v1\noid sha256:{hash.ToLowerInvariant()}\nsize {read.Length}")
                        throw new IOException("Staged LFS pointer differs from the validated package.");
                }
                else if (blob != await GitAsync(draft,"hash-object","--no-filters","--",target).ConfigureAwait(false))
                    throw new IOException("A Git filter changed the validated package.");

                using (var locked = new FileStream(lockPath,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    owned = true;
                    using var prepared = File.OpenRead(draft);
                    prepared.CopyTo(locked);
                    locked.Flush(true);
                }
                if (prior != UnrealMergeGuard.Hash(index) || hash != UnrealMergeGuard.Hash(working))
                    throw new IOException("Git index or working file changed during staging.");
                File.Move(lockPath,index,true);
                owned = false;
                return true;
            }
            finally
            {
                if (owned) TryDelete(lockPath);
                TryDelete(draft);
            }
        },hash).ConfigureAwait(false);
        TryDelete(pending);
    }

    private static FileStream AcquireWriter(string index)
    {
        try { return new FileStream(index+".gito-writer",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None); }
        catch (IOException e) { throw new IOException("Cannot acquire GitO writer lock for this worktree.",e); }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
