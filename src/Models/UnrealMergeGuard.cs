using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    internal sealed class UnrealMergeGuard
    {
        private readonly string _target;
        private readonly string _original;
        public string Backup { get; }
        // Optional per-attempt ID for a journalled CLI write. Interactive and
        // repeated restores continue to allocate a fresh ID on every attempt.
        internal Guid? WriteId { get; init; }
        internal string OriginalHash => _original;

        public UnrealMergeGuard(string target, string root)
        {
            _target = target;
            _original = Hash(target);
            var dir = Directory.CreateDirectory(Path.Combine(root, "UnrealBackups", Guid.NewGuid().ToString("N")));
            Backup = Path.Combine(dir.FullName, Path.GetFileName(target));
            File.Copy(target, Backup);
            if (Hash(Backup) != _original)
                throw new IOException("Asset changed during backup. Restart the merge.");
        }

        public static void Validate(string path)
        {
            using var file = File.OpenRead(path);
            Span<byte> header = stackalloc byte[64];
            var read = file.ReadAtLeast(header, header.Length, false);
            if (header[..read].StartsWith("version https://git-lfs.github.com/spec/"u8))
                throw new InvalidDataException($"Git LFS pointer in {Path.GetFileName(path)}. Fetch the LFS objects and retry.");
            // Standard little-endian UE package tag, not a full package integrity check.
            if (read < header.Length || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x9E2A83C1u)
                throw new InvalidDataException($"Invalid Unreal package header in {Path.GetFileName(path)}.");
        }

        public bool Changed() => !File.Exists(_target) || Hash(_target) != _original;

        // UE 5.8 may exit 0 and write a package even after showing a save error.
        public static string NativeCandidate(int exit, string output, string log)
        {
            if (exit != 0)
                throw new IOException($"Unreal exited with code {exit}. Nothing staged.");
            if (!File.Exists(output) || new FileInfo(output).Length == 0)
                return null;
            bool cleanExit = false;
            foreach (var line in File.ReadLines(log))
            {
                if (line.Contains("Packages Failed To Save", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("LogSavePackage: Error:", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Fatal error!", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Assertion failed:", StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Unreal reported an error. Nothing staged. Review {log}");
                cleanExit |= line.Contains("LogExit: Exiting.", StringComparison.Ordinal);
            }
            if (!cleanExit)
                throw new IOException($"Cannot confirm clean Unreal shutdown. Review {log}");
            Validate(output);
            return Hash(output);
        }

        public async Task ApplyAsync(string output, Func<Task<bool>> stage, string validatedHash = null,
            Action<string, string> copy = null)
        {
            var temp = _target + "." + (WriteId ?? Guid.NewGuid()).ToString("N") + ".tmp";
            if (WriteId.HasValue && (File.Exists(temp) || File.Exists(temp+".previous")))
                throw new IOException("A previous attempt already used this transaction ID.");
            try
            {
                (copy ?? File.Copy)(output, temp);
                Validate(temp);
                var merged = Hash(temp);
                if (validatedHash != null && merged != validatedHash)
                    throw new IOException("The merge result changed after validation. Restart the merge.");
                if (Changed())
                    throw new IOException("Asset changed during merge. Your edits were preserved. Restart the merge.");
                // Preserve the exact displaced bytes even if a writer won the last
                // instant between Changed() and the atomic swap.
                var displaced = temp + ".previous";
                File.Replace(temp, _target, displaced);
                if (Hash(displaced) != _original)
                {
                    if (File.Exists(_target) && Hash(_target) == merged)
                    {
                        File.Replace(displaced, _target, null);
                        throw new IOException("Concurrent save detected. The newer file was restored.");
                    }
                    throw new IOException($"Concurrent saves detected. Recover the displaced file from {displaced}");
                }
                try
                {
                    if (!await stage())
                        throw new IOException("Git add failed.");
                }
                catch (Exception e)
                {
                    if (Hash(displaced) != _original || !File.Exists(_target) || Hash(_target) != merged)
                        throw new IOException($"Staging failed. A concurrent edit was preserved. Check the Git index. Previous file: {displaced}", e);
                    File.Replace(displaced, _target, null);
                    throw new IOException("Staging failed. Original asset restored. Check the Git index.", e);
                }
                // A cleanup failure after Git succeeds must not cause a rollback.
                try { File.Delete(displaced); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            finally
            {
                File.Delete(temp);
            }
        }

        internal static string Hash(string path)
        {
            using var file = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(file));
        }

        internal static void CheckEditorLog(string log, string plugin)
        {
            var dll = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(plugin)!,
                "Binaries","Win64","UnrealEditor-GitBlueprintMerge.dll")).Replace('\\','/');
            bool loaded = false, exited = false;
            foreach (var line in File.ReadLines(log))
            {
                if (line.Contains("LogModuleManager: InternalLoadLibrary:",StringComparison.Ordinal))
                    loaded |= line.Replace('\\','/').Contains(dll,StringComparison.OrdinalIgnoreCase);
                exited |= line.Contains("LogExit: Exiting.",StringComparison.Ordinal);
                if (line.Contains("Fatal error:",StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Assertion failed:",StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Unhandled Exception:",StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("LogSavePackage: Error:",StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("LogLinker: Warning: Failed to load",StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("LogStreaming: Error: Couldn't find file for package",StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Unreal reported a package or editor failure. Check {log}");
            }
            if (!loaded || !exited)
                throw new IOException($"Could not verify the selected plugin and a clean Unreal shutdown. Check {log}");
        }
    }
}
