using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SourceGit.Models;

internal sealed record UnrealReviewChange(string Id, string Key, string Text, string Original,
    string Ours, string Theirs, string Result, string Choice, string Reason, bool RequiresHuman);

// Display-only snapshot. Approval always replays the original plan against fresh analysis.
internal sealed record UnrealDecisionReview(string PlanId, string Status, string Hash,
    GitDecisionContext Context, UnrealReviewChange[] Changes)
{
    private const int MaxBytes = 16 * 1024 * 1024;

    public void Write(string folder)
    {
        var path = Path.Combine(folder, "review.json");
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, this, ReviewJson.Default.UnrealDecisionReview);
                if (stream.Length > MaxBytes)
                    throw new InvalidDataException("Review exceeds 16 MiB.");
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static UnrealDecisionReview Read(string folder)
    {
        static bool Digest(string value) => value?.Length == 64 && value.All(Uri.IsHexDigit);
        static bool Side(GitDecisionSide s) => s?.MatchingRefs != null && s.History != null &&
            s.History.All(h => h?.CoChangedPaths != null);
        try
        {
            var path = Path.Combine(folder, "review.json");
            if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                return null;
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > MaxBytes) return null;
            var r = JsonSerializer.Deserialize(stream, ReviewJson.Default.UnrealDecisionReview);
            if (!Digest(r?.PlanId) || r.Status is not ("analyzed" or "planned" or "verified" or "level-analyzed") ||
                (r.Status == "verified" ? !Digest(r.Hash) : r.Hash != null) ||
                r.Context?.Status is not ("available" or "unavailable") ||
                (r.Context.Status == "available" && (!Side(r.Context.Base) || !Side(r.Context.Ours) || !Side(r.Context.Theirs))) ||
                r.Changes == null || r.Changes.Any(c => string.IsNullOrEmpty(c?.Key)))
                return null;
            return r;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UnrealDecisionReview))]
internal partial class ReviewJson : JsonSerializerContext { }
