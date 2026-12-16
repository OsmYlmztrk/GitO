using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    // Only a working-tree restore. Never manufacture a resolved index entry from a backup.
    internal sealed record UnrealBackup(string Target, string Source, string Digest, string Label, DateTime Created)
    {
        public override string ToString() => $"{Created:g}   {Label}   {Path.GetFileName(Target)}";

        public static void Record(UnrealMergeGuard guard, string target, string repo)
        {
            var folder = Path.GetDirectoryName(guard.Backup)!;
            var relative = Path.GetRelativePath(repo, target);
            CheckTarget(repo, relative);
            File.WriteAllLines(Path.Combine(folder, "original.info"),
                [Path.GetFullPath(repo), relative, guard.OriginalHash]);
        }

        public static void KeepRevision(UnrealMergeGuard guard, string revision, string file)
        {
            var folder = Path.GetDirectoryName(guard.Backup)!;
            folder = Directory.CreateDirectory(Path.Combine(folder, "Revisions")).FullName;
            var path = Path.Combine(folder, revision + Path.GetExtension(file));
            File.Copy(file, path);
            File.WriteAllText(Path.Combine(folder, revision + ".sha256"), UnrealMergeGuard.Hash(path));
        }

        internal static string CheckTarget(string repo, string relative)
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));
            var path = Path.GetFullPath(relative, root);
            var canonical = Path.GetRelativePath(root, path);
            if (Path.IsPathRooted(relative) || canonical != relative || relative.Contains(':') ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                (!path.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) &&
                 !path.EndsWith(".umap", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Invalid backup path.");

            var current = root;
            foreach (var part in relative.Split(Path.DirectorySeparatorChar))
            {
                if (part.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid backup path.");
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Cannot restore through a link.");
            }
            return path;
        }

        public static List<UnrealBackup> List(string root, string repo)
        {
            var result = new List<UnrealBackup>();
            var store = Path.Combine(root, "UnrealBackups");
            if (!Directory.Exists(store))
                return result;
            foreach (var folder in Directory.EnumerateDirectories(store))
            {
                try
                {
                    if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out _))
                        continue;
                    var info = Path.Combine(folder, "original.info");
                    if (!File.Exists(info))
                        continue;
                    var lines = File.ReadAllLines(info);
                    if (lines.Length != 3 || !Path.GetFullPath(repo).Equals(lines[0], StringComparison.OrdinalIgnoreCase))
                        continue;
                    var target = CheckTarget(repo, lines[1]);
                    var created = File.GetCreationTime(info);
                    var original = Path.Combine(folder, Path.GetFileName(target));
                    try
                    {
                        UnrealMergeGuard.Validate(original);
                        result.Add(new(target, original, lines[2], "Working copy", created));
                    }
                    catch (InvalidDataException)
                    {
                        // Raw Git conflict markers are retained for diagnosis, never offered as a UE package.
                    }
                    foreach (var revision in new[] { "Base", "Ours", "Theirs" })
                    {
                        var path = Path.Combine(folder, "Revisions", revision + Path.GetExtension(target));
                        var hash = Path.ChangeExtension(path, ".sha256");
                        if (!File.Exists(path) || !File.Exists(hash))
                            continue;
                        try
                        {
                            UnrealMergeGuard.Validate(path);
                            result.Add(new(target, path, File.ReadAllText(hash), revision, created));
                        }
                        catch (InvalidDataException)
                        {
                            // A truncated revision does not invalidate its siblings.
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
                {
                    // Incomplete, malformed and moved sessions must not hide other backups.
                }
            }
            return result.OrderByDescending(x => x.Created).ToList();
        }

        public async Task<string> RestoreAsync(string root, string repo, string expected)
        {
            CheckTarget(repo, Path.GetRelativePath(repo, Target));
            UnrealMergeGuard.Validate(Source);
            if (UnrealMergeGuard.Hash(Source) != Digest)
                throw new InvalidDataException("The backup has changed. Restore cancelled.");
            var guard = new UnrealMergeGuard(Target, root);
            if (guard.OriginalHash != expected)
                throw new IOException("The working file changed during confirmation. Review it again.");
            Record(guard, Target, repo);
            await guard.ApplyAsync(Source, () => Task.FromResult(true), Digest);
            return guard.Backup;
        }
    }
}
