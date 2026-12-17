using SourceGit.Models;

internal static class BlueprintVerification
{
    public static readonly string[] ApplyKinds =
#if GITO_ASSET_STAGE_LAB
        ["Blueprint", "Data Asset", "Material Instance", "Data Table"];
#else
        ["Blueprint"];
#endif

    public static int CheckFacts(string log, BlueprintMergeReport result)
    {
        const string marker = "LogGitBlueprintMergeTestCase: Display: FACT ";
        var facts = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(log))
        {
            int pos = line.IndexOf(marker,StringComparison.Ordinal);
            if (pos < 0) continue;
            var pair = line[(pos+marker.Length)..].Split(" = ",2);
            if (pair.Length != 2 || !facts.TryAdd(pair[0],pair[1]))
                throw new InvalidDataException("Ambiguous Unreal snapshot.");
        }
        if (facts.Count == 0 || result.Changes.Count == 0)
            throw new InvalidDataException("No comparable properties in reopened package.");
        foreach (var row in result.Changes)
        {
            var expected = row.Resolution switch {
                "ours" => row.Ours, "theirs" => row.Theirs,
                "both" when row.Ours == row.Theirs => row.Ours,
                _ => throw new InvalidDataException("Unverified resolution for " + row.Key)
            };
            // Whole-array decisions are reported as one value, while the snapshot
            // exposes individual soft object paths. Require exact length and order.
            if (result.Kind=="Data Asset" && row.Key=="prop/ExplicitAssets" &&
                expected is {Length: > 2} && expected[0]=='(' && expected[^1]==')')
            {
                var refs = System.Text.Json.JsonSerializer.Deserialize<string[]>("["+expected[1..^1]+"]");
                const string prefix = "item/ExplicitAssets[";
                if (refs.Length==0 || refs.Any(string.IsNullOrEmpty) ||
                    facts.Keys.Count(k=>k.StartsWith(prefix,StringComparison.Ordinal))!=refs.Length ||
                    refs.Where((value,i)=>facts.GetValueOrDefault($"{prefix}{i}]")!=value).Any())
                    throw new InvalidDataException("Reopened asset references differ from plan.");
                continue;
            }
            // A missing key alone cannot prove that a field was removed.
            if (expected == null && row.Original != null && !facts.ContainsKey(row.Key) &&
                result.Kind != "Blueprint")
                throw new InvalidDataException("Removal requires manual review at " + row.Key);
            if (facts.GetValueOrDefault(row.Key) != expected)
                throw new InvalidDataException($"Reopened package differs from plan at {row.Key}.");
        }
        return result.Changes.Count;
    }
}
