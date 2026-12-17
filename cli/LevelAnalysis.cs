using System.Text.Json;
using SourceGit.Models;

internal static class LevelAnalysis
{
    // OFPA stores each actor under <level>/<shard>/<shard>/<object>.uasset.
    public static string LevelPath(string path)
    {
        var parts = path.Split('/');
        var marker = Array.FindIndex(parts,p=>p.Equals("__ExternalActors__",StringComparison.OrdinalIgnoreCase));
        if (marker < 1 || !parts[marker-1].Equals("Content",StringComparison.OrdinalIgnoreCase) ||
            parts.Length < marker+5 || !path.EndsWith(".uasset",StringComparison.OrdinalIgnoreCase) ||
            parts.Any(p=>p is "" or "." or ".." || p.IndexOfAny(Path.GetInvalidFileNameChars())>=0) ||
            !parts[^3].All(char.IsAsciiLetterOrDigit) || !parts[^2].All(char.IsAsciiLetterOrDigit) ||
            !Path.GetFileNameWithoutExtension(parts[^1]).All(char.IsAsciiLetterOrDigit))
            return null;
        return string.Join('/',parts[..marker].Concat(parts[(marker+1)..^3]))+".umap";
    }

    public static void RequireProtocol(string plugin)
    {
        using var descriptor = JsonDocument.Parse(File.ReadAllBytes(plugin));
        if (!descriptor.RootElement.TryGetProperty("GitOLevelProtocol",out var version) || version.GetInt32()!=1)
            throw new InvalidDataException("Read-only analysis requires GitOLevelProtocol 1.");
    }

    public static async Task<string> Prepare(string session,string repo,string project,string level,
        Dictionary<string,string[]> groups,Func<string,string,string,Task> extract)
    {
        var actors = new List<object>();
        foreach (var (path,stages) in groups)
        {
            var package = UnrealEngine.GetPackageName(project,Path.Combine(repo,path));
            if (package == null || !package.Contains("/__ExternalActors__/",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid actor mount.");
            var sides = new[] {"","",""};
            foreach (var stage in stages)
            {
                var fields = stage.Split(' ');
                if (fields.Length!=3 || fields[0] is not ("100644" or "100755") ||
                    fields[2] is not ("1" or "2" or "3"))
                    throw new InvalidDataException("Invalid external actor stage.");
                var index = fields[2][0]-'1';
                sides[index] = Path.Combine(session,$"actor-{actors.Count}-{index}.uasset");
                await extract(path,fields[1],sides[index]);
            }
            actors.Add(new { path, package, label="", className="", @base=sides[0], ours=sides[1], theirs=sides[2] });
        }
        var file = Path.Combine(session,"level-input.json");
        await File.WriteAllTextAsync(file,JsonSerializer.Serialize(new { level, actors }));
        return file;
    }

    public static UnrealDecisionReview Review(JsonElement report)
    {
        var changes = new List<UnrealReviewChange>();
        foreach (var actor in report.GetProperty("actors").EnumerateArray())
        {
            var guid = actor.GetProperty("actorGuid").GetString();
            var label = actor.GetProperty("label").GetString();
            var title = $"{label} · {guid}";
            var path = actor.GetProperty("path").GetString();
            string Presence(string key) => actor.GetProperty(key).GetBoolean() ? "present" : null;
            var missing = actor.GetProperty("existenceConflict").GetBoolean() || Presence("inBase")==null;
            changes.Add(new(guid,guid+"/presence",title+" · Actor",Presence("inBase"),Presence("inOurs"),
                Presence("inTheirs"),null,null,path,missing));
            foreach (var row in actor.GetProperty("changes").EnumerateArray())
            {
                string Value(string key) => row.GetProperty(key).GetString();
                var key = Value("key");
                var kind = Value("kind");
                changes.Add(new(guid,guid+"/"+key,$"{label} · {key} · {guid}",Value("base"),
                    Value("ours"),Value("theirs"),null,null,$"{kind} · {path}",missing || kind=="conflict"));
            }
        }
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(report.GetRawText())));
        return new(digest,"level-analyzed",null,new("unavailable","multiple_actor_packages",null,null,null),changes.ToArray());
    }

    public static JsonElement Read(string file,string level,Dictionary<string,string[]> groups)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > 32*1024*1024) throw new InvalidDataException("Level report too large.");
        using var doc = JsonDocument.Parse(stream,new JsonDocumentOptions { AllowDuplicateProperties=false });
        var root = doc.RootElement;
        if (root.GetProperty("levelProtocol").GetInt32()!=1 || root.GetProperty("written").GetBoolean() ||
            root.GetProperty("level").GetString()!=level || root.GetProperty("problems").GetArrayLength()!=0 ||
            root.GetProperty("actors").GetArrayLength()!=groups.Count)
            throw new InvalidDataException("Incomplete or unexpected level report.");
        var seen = new HashSet<Guid>();
        var paths = new HashSet<string>(StringComparer.Ordinal);
        string[] names = ["Base","Ours","Theirs"];
        foreach (var actor in root.GetProperty("actors").EnumerateArray())
        {
            var path = actor.GetProperty("path").GetString();
            var guid = actor.GetProperty("actorGuid").GetGuid();
            if (guid==Guid.Empty || !seen.Add(guid) || !paths.Add(path) || !groups.TryGetValue(path,out var stages) ||
                actor.GetProperty("result").GetString()!="analyzed")
                throw new InvalidDataException("Ambiguous actor identity.");
            for (int i=0;i<3;i++)
                if (actor.GetProperty("in"+names[i]).GetBoolean()!=stages.Any(s=>s[^1]=='1'+i))
                    throw new InvalidDataException("Actor presence differs from Git stages.");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in actor.GetProperty("changes").EnumerateArray())
            {
                var key = row.GetProperty("key").GetString();
                if (string.IsNullOrEmpty(key) || !keys.Add(key) || row.GetProperty("component").GetString()==null ||
                    string.IsNullOrEmpty(row.GetProperty("property").GetString()) ||
                    row.GetProperty("kind").GetString() is not ("ours" or "theirs" or "both" or "conflict"))
                    throw new InvalidDataException("Invalid actor property.");
                foreach (var name in names)
                {
                    var present = row.GetProperty("in"+name).GetBoolean();
                    if (present!=(row.GetProperty(name.ToLowerInvariant()).GetString()!=null) ||
                        (present && !actor.GetProperty("in"+name).GetBoolean()))
                        throw new InvalidDataException("Inconsistent actor property presence.");
                }
            }
        }
        return root.Clone();
    }
}
