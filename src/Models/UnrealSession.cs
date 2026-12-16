using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SourceGit.Models;

internal sealed record UnrealEvent(int Sequence, DateTime Utc, string Phase, string Message,
    string Operation, string Target, int Pid, long Started, int Automatic, int Pending, int Decided,
    string Backup, bool Final);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UnrealEvent))]
internal partial class UnrealEventJson : JsonSerializerContext { }

// Each event is atomically published. A reader can always replay the journal
// even when Desktop was closed at the time, or the writer stopped mid-write.
internal sealed class UnrealSession
{
    public string Folder { get; }
    public string Id => Path.GetFileName(Folder);
    public int Automatic { get; set; }
    public int Pending { get; set; }
    public int Decided { get; set; }
    public string Backup { get; set; }
    private readonly string _target;
    private readonly string _operation;
    private readonly long _started;
    private int _sequence;

    public static string Store(string config, string repo)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        return Path.Combine(config,"UnrealSessions",Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path))));
    }

    public UnrealSession(string config, string repo, string target, string operation, string id = null)
    {
        if (id != null && !Guid.TryParseExact(id,"N",out _))
            throw new ArgumentException("Invalid session ID.");
        Folder = Path.Combine(Store(config,repo),id ?? Guid.NewGuid().ToString("N"));
        _target = target;
        _operation = operation;
        using var process = Process.GetCurrentProcess();
        _started = process.StartTime.ToUniversalTime().Ticks;
        Directory.CreateDirectory(Folder);
        Write("started","Reading Git conflict stages");
    }

    public void Write(string phase, string message, bool final = false)
    {
        int n = _sequence + 1;
        var item = new UnrealEvent(n,DateTime.UtcNow,phase,message,_operation,_target,
            Environment.ProcessId,_started,Automatic,Pending,Decided,Backup,final);
        var path = Path.Combine(Folder,$"event-{n:D6}.json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(item,UnrealEventJson.Default.UnrealEvent));
        File.Move(temp,path);
        _sequence = n;
    }

    public static List<UnrealEvent> Read(string folder)
    {
        var result = new List<UnrealEvent>();
        foreach (var file in Directory.EnumerateFiles(folder,"event-*.json").Order(StringComparer.Ordinal))
        {
            var item = JsonSerializer.Deserialize(File.ReadAllText(file),UnrealEventJson.Default.UnrealEvent);
            if (item == null || item.Sequence != result.Count+1)
                throw new InvalidDataException("Incomplete session log.");
            result.Add(item);
        }
        return result;
    }

    public static bool Interrupted(UnrealEvent last)
    {
        if (last.Final) return false;
        try
        {
            using var process = Process.GetProcessById(last.Pid);
            return process.HasExited || process.StartTime.ToUniversalTime().Ticks != last.Started;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }
}
