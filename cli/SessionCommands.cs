using System.Diagnostics;
using System.Text.Json;
using SourceGit.Models;

internal static class SessionCommands
{
    public static string Locate(string store,string id)
    {
        if (!Guid.TryParseExact(id,"N",out var parsed)) throw new ArgumentException("Expected a session ID.");
        string folder = Path.Combine(store,parsed.ToString("N"));
        if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Session missing for this worktree.");
        return folder;
    }

    public static object Inspect(string store,string id)
    {
        var folder = Locate(store,id);
        var events = UnrealSession.Read(folder);
        if (events.Count == 0) throw new IOException("Session has not started.");
        // A worker may commit its last event and exit between the directory
        // enumeration and the process check. Re-read after observing its exit.
        var interrupted = UnrealSession.Interrupted(events[^1]);
        if (interrupted) events = UnrealSession.Read(folder);
        var last = events[^1];
        var result = Path.Combine(folder,"outcome.json");
        return new { id, folder, events, review=UnrealDecisionReview.Read(folder), interrupted=interrupted && !last.Final,
            completed=last.Final, outcome=File.Exists(result) ? result : null };
    }

    public static object List(string store)
    {
        var rows = new List<object>();
        if (Directory.Exists(store))
        {
            foreach (var folder in new DirectoryInfo(store).EnumerateDirectories().OrderByDescending(d=>d.CreationTimeUtc))
            {
                if (!Guid.TryParseExact(folder.Name,"N",out _) || (folder.Attributes & FileAttributes.ReparsePoint)!=0) continue;
                try
                {
                    var last = UnrealSession.Read(folder.FullName).LastOrDefault();
                    if (last == null) continue;
                    var interrupted = UnrealSession.Interrupted(last);
                    if (interrupted) last = UnrealSession.Read(folder.FullName).Last();
                    rows.Add(new {id=folder.Name, last, interrupted=interrupted && !last.Final});
                }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
                {
                    rows.Add(new {id=folder.Name, error=e.Message});
                }
            }
        }
        return new {sessions=rows};
    }

    public static async Task<object> Detach(string[] args,string store)
    {
        var id = Guid.NewGuid().ToString("N");
        var exe = Environment.ProcessPath ?? throw new IOException("Cannot locate CLI.");
        // Do not inherit the invoking agent's pipes. Otherwise a caller waiting
        // for stdout EOF blocks until the worker and Unreal both finish.
        var start = new ProcessStartInfo(exe) {
            UseShellExecute=OperatingSystem.IsWindows(), WindowStyle=ProcessWindowStyle.Hidden,
            WorkingDirectory=Environment.CurrentDirectory };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"gito-cli.dll"));
        foreach (var arg in args)
            if (arg != "--detach") start.ArgumentList.Add(arg);
        start.ArgumentList.Add("--worker");
        start.ArgumentList.Add(id);
        using var worker = Process.Start(start) ?? throw new IOException("Cannot launch merge worker.");
        for (int n=0;n<100;n++)
        {
            if (File.Exists(Path.Combine(store,id,"event-000001.json")))
                return new { id, pid=worker.Id, detached=true };
            if (worker.HasExited) throw new IOException("Worker did not start. Retry without --detach.");
            await Task.Delay(100);
        }
        throw new IOException($"Worker startup not confirmed. Inspect {id} before retrying.");
    }
}
