using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    /// <summary>
    ///     MyGitGUI: report written by the GitBlueprintMerge Unreal commandlet (-Report=...).
    /// </summary>
    public class BlueprintMergeReport
    {
        [JsonPropertyName("protocol")]
        public int Protocol { get; set; } = 1;

        [JsonPropertyName("kind")]
        public string Kind { get; set; } = string.Empty;

        public static async Task<BlueprintMergeReport> ReadResultAsync(string reportPath, string output, string expected,
            bool interactive, int code, JsonTypeInfo<BlueprintMergeReport> jsonType)
        {
            var phase = interactive ? "review" : "analysis";
            // A report may already exist when the editor crashes during shutdown.
            if (interactive && code != 0)
                throw new IOException($"Unreal exited with code {code}. Nothing staged." +
                    (File.Exists(output) ? $"\nUnverified result: {output}" : string.Empty));
            if (!File.Exists(reportPath))
                throw new IOException($"Unreal returned no {phase} report (exit {code}). Check plugin compatibility and asset support.");

            await using var stream = File.OpenRead(reportPath);
            var report = await JsonSerializer.DeserializeAsync(stream, jsonType);
            if (report == null)
                throw new InvalidDataException("Empty Unreal report.");
            report.ValidateForMerge(expected);
            // The commandlet also uses non-zero codes for pending decisions and unsupported changes.
            var pending = !report.Written && ((code == 1 && report.Conflicts.Count > 0) ||
                (code == 3 && report.Unsupported.Count > 0));
            if (!interactive && code != 0 && !pending)
                throw new IOException($"Unreal analysis failed (exit {code}). " + string.Join(" ", report.Problems));
            return report;
        }

        public void ValidateForMerge(string expected)
        {
            if (Protocol is not (1 or 2) || !string.Equals(Asset, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected Unreal report version or asset name.");
            if (Summary == null || Problems == null || Changes == null || Conflicts == null ||
                Unsupported == null || LeftOut == null || Changes.Exists(x => x == null || string.IsNullOrEmpty(x.Resolution)) ||
                Conflicts.Exists(x => x == null) || Summary.Conflicts < 0 || Summary.Resolved < 0)
                throw new InvalidDataException("Incomplete Unreal merge report.");
            // Older plugins flatten arrays into a single property. The old wire format
            // cannot distinguish an array from other parenthesized aggregate values.
            if (Protocol == 1 && Kind == "Data Asset" && Changes.Exists(x => x.IsLegacyAggregateConflict))
                throw new InvalidDataException("This plugin treats a conflicting collection or structure as one value. Use an updated plugin or explicitly keep one version of the file.");
            // The conflict list retains the original groups even after resolution.
            if (Written && (Summary.Conflicts != 0 || Changes.Exists(x => x.IsConflict) ||
                (Conflicts.Count > 0 && Summary.Resolved == 0) || Problems.Count > 0))
                throw new InvalidDataException("Unreal saved an unresolved or invalid result. " + string.Join(" ", Problems));
        }

        [JsonRequired, JsonPropertyName("asset")]
        public string Asset { get; set; } = string.Empty;

        [JsonPropertyName("canAutoMerge")]
        public bool CanAutoMerge { get; set; } = false;

        [JsonRequired, JsonPropertyName("written")]
        public bool Written { get; set; } = false;

        /// <summary>The person edited the result by hand in the merge window and confirmed those edits.</summary>
        [JsonPropertyName("editedByHand")]
        public bool EditedByHand { get; set; } = false;

        [JsonRequired, JsonPropertyName("summary")]
        public BlueprintMergeSummary Summary { get; set; } = new();

        /// <summary>One entry per conflict group: the decisions a person has to make.</summary>
        [JsonRequired, JsonPropertyName("conflicts")]
        public List<BlueprintMergeConflict> Conflicts { get; set; } = [];

        [JsonRequired, JsonPropertyName("changes")]
        public List<BlueprintMergeChange> Changes { get; set; } = [];

        /// <summary>Changes from theirs the plugin can't merge yet (graphs, components, ...), in words.</summary>
        [JsonRequired, JsonPropertyName("unsupported")]
        public List<string> Unsupported { get; set; } = [];

        /// <summary>What the merge left out because the person chose to redo it by hand.</summary>
        [JsonRequired, JsonPropertyName("leftOut")]
        public List<string> LeftOut { get; set; } = [];

        [JsonRequired, JsonPropertyName("problems")]
        public List<string> Problems { get; set; } = [];
    }

    public class BlueprintMergeSummary
    {
        [JsonPropertyName("ours")]
        public int Ours { get; set; } = 0;

        [JsonPropertyName("theirs")]
        public int Theirs { get; set; } = 0;

        [JsonPropertyName("both")]
        public int Both { get; set; } = 0;

        [JsonRequired, JsonPropertyName("conflicts")]
        public int Conflicts { get; set; } = 0;

        /// <summary>Conflict groups decided in the merge window.</summary>
        [JsonRequired, JsonPropertyName("resolved")]
        public int Resolved { get; set; } = 0;
    }

    public class BlueprintMergeConflict
    {
        [JsonPropertyName("group")]
        public int Group { get; set; } = 0;

        [JsonPropertyName("text")]
        public string Text { get; set; } = string.Empty;

        [JsonPropertyName("details")]
        public List<string> Details { get; set; } = [];
    }

    public class BlueprintMergeChange
    {
        [JsonPropertyName("group")]
        public int? Group { get; set; }

        /// <summary>"ours", "theirs", "both" or "conflict".</summary>
        [JsonPropertyName("resolution")]
        public string Resolution { get; set; } = string.Empty;

        [JsonPropertyName("text")]
        public string Text { get; set; } = string.Empty;

        [JsonPropertyName("reason")]
        public string Reason { get; set; } = string.Empty;

        [JsonPropertyName("key")]
        public string Key { get; set; }

        [JsonPropertyName("base")]
        public string Original { get; set; }

        [JsonPropertyName("ours")]
        public string Ours { get; set; }

        [JsonPropertyName("theirs")]
        public string Theirs { get; set; }

        [JsonIgnore]
        public bool IsLegacyAggregateConflict =>
            Key?.StartsWith("prop/", StringComparison.Ordinal) == true &&
            Ours != Theirs && Ours != Original && Theirs != Original &&
            (Original?.StartsWith('(') == true || Ours?.StartsWith('(') == true || Theirs?.StartsWith('(') == true);

        public bool IsConflict => Resolution == "conflict";
        public bool IsOurs => Resolution == "ours";
        public bool IsTheirs => Resolution == "theirs";
        public string Tag => Resolution.ToUpperInvariant();
    }
}
