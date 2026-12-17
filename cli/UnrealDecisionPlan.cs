using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace SourceGit.Models;

// Numeric groups are meaningful only in the current UE process. Bind decisions
// to the exact input set and derive stable identities from sorted property keys.
internal sealed class UnrealDecisionPlan
{
    internal sealed record Input(string Target, string Index, string Working, string Base,
        string Ours, string Theirs, string Plugin, string PluginVersion, string BuildId, int Protocol);
    internal sealed record Decision(string Id, string Text, string[] Keys, string Choice);
    public Input Inputs { get; }
    public string Id { get; }
    public List<Decision> Decisions { get; } = [];
    private readonly Dictionary<string,int> _groups = new(StringComparer.Ordinal);

    private readonly HashSet<int> _manual;

    private static string Fingerprint(object value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    public UnrealDecisionPlan(Input inputs, BlueprintMergeReport report)
    {
        report.ValidateForMerge(Path.GetFileNameWithoutExtension(inputs.Target));
        if (inputs.Protocol != 2 || report.Protocol != 2 || report.Written ||
            report.Problems.Count != 0 || report.LeftOut.Count != 0 ||
            report.Summary.Conflicts != report.Conflicts.Count || report.Summary.Resolved != 0 ||
            report.Changes.Any(c => string.IsNullOrEmpty(c.Key) ||
                c.Resolution is not ("ours" or "theirs" or "both" or "conflict")) ||
            report.Changes.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count() != report.Changes.Count)
            throw new InvalidDataException("Invalid analysis or unsupported protocol.");
        Inputs = inputs;
        _manual = report.Changes.Where(c => c.IsConflict && c.Original != null &&
            ((c.Ours == null) != (c.Theirs == null))).Select(c => c.Group.Value).ToHashSet();
        var changes = report.Changes.OrderBy(c => c.Key, StringComparer.Ordinal).ToArray();
        var groups = changes.Where(c => c.IsConflict).ToLookup(c => c.Group);
        if (groups.Count != report.Conflicts.Count)
            throw new InvalidDataException("Conflict groups do not match the changes.");
        foreach (var conflict in report.Conflicts)
        {
            var keys = groups[conflict.Group].Select(c => c.Key).ToArray();
            var id = Fingerprint(keys);
            if (conflict.Group < 0 || conflict.Group >= groups.Count || keys.Length == 0 ||
                !_groups.TryAdd(id, conflict.Group))
                throw new InvalidDataException("Missing or duplicate conflict group.");
            Decisions.Add(new(id, conflict.Text, keys, null));
        }
        Id = Fingerprint(new { inputs, groups = _groups.Keys.Order(StringComparer.Ordinal),
            changes = changes.Select(c => new { c.Key, c.Original, c.Ours, c.Theirs, c.Resolution }),
            unsupported = report.Unsupported.Order(StringComparer.Ordinal) });
    }

    public UnrealDecisionReview Review(BlueprintMergeReport report, GitDecisionContext context,
        Dictionary<int,string> choices = null, Dictionary<int,string> reasons = null)
    {
        var ids = _groups.ToDictionary(pair => pair.Value, pair => pair.Key);
        var changes = report.Changes.Select(c =>
        {
            var id = c.IsConflict ? ids[c.Group.Value] : null;
            var choice = c.IsConflict ? choices?[c.Group.Value] : c.Resolution;
            var reason = c.IsConflict ? reasons?.GetValueOrDefault(c.Group.Value) : null;
            var result = choice switch { "theirs" => c.Theirs, "ours" or "both" => c.Ours, _ => null };
            return new UnrealReviewChange(id, c.Key, c.Text, c.Original, c.Ours, c.Theirs,
                result, choice, reason ?? c.Reason, c.IsConflict && _manual.Contains(c.Group.Value));
        }).ToArray();
        return new(Id, choices == null ? "analyzed" : "planned", null, context, changes);
    }

    public Dictionary<int,string> Resolve(string json) => Resolve(json, out _);

    public Dictionary<int,string> Resolve(string json, out Dictionary<int,string> reasons)
    {
        if (_manual.Count > 0)
            throw new InvalidDataException("Delete/modify conflict requires manual review in Unreal.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.EnumerateObject().Count() != 2 || root.GetProperty("id").GetString() != Id)
            throw new InvalidDataException("Plan is stale or belongs to different inputs.");
        reasons = new();
        var choices = new Dictionary<int,string>();
        foreach (var entry in root.GetProperty("decisions").EnumerateArray())
        {
            var choice = entry.GetProperty("choice").GetString();
            var hasReason = entry.TryGetProperty("reason", out var value);
            var reason = hasReason ? value.GetString() : "";
            if (reason == null || reason.Length > 500 || reason.Any(char.IsControl))
                throw new InvalidDataException("Expected a single-line reason of at most 500 characters.");
            if (entry.EnumerateObject().Count() != (hasReason ? 3 : 2) || choice is not ("ours" or "theirs") ||
                !_groups.TryGetValue(entry.GetProperty("id").GetString() ?? "", out var group) ||
                !choices.TryAdd(group, choice))
                throw new InvalidDataException("Invalid, unknown or repeated decision.");
            if (!string.IsNullOrWhiteSpace(reason)) reasons.Add(group, reason);
        }
        if (choices.Count != _groups.Count)
            throw new InvalidDataException("Every conflict requires a decision.");
        return choices;
    }
}
