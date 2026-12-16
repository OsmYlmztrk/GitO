using SourceGit.Models;

internal static class BlueprintVerification
{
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
            throw new InvalidDataException("No comparable properties in reopened Blueprint.");
        foreach (var row in result.Changes)
        {
            var expected = row.Resolution switch {
                "ours" => row.Ours, "theirs" => row.Theirs,
                "both" when row.Ours == row.Theirs => row.Ours,
                _ => throw new InvalidDataException("Unverified resolution for " + row.Key)
            };
            if (facts.GetValueOrDefault(row.Key) != expected)
                throw new InvalidDataException($"Reopened Blueprint differs from plan at {row.Key}.");
        }
        return result.Changes.Count;
    }
}
