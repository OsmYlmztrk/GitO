using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SourceGit.Models;

namespace SourceGit.Views;

public partial class UnrealSessions : Window
{
    private sealed record Entry(string Folder, UnrealEvent Last, DateTime ReviewTime)
    {
        public override string ToString() =>
            $"{Last.Utc.ToLocalTime():MM/dd HH:mm:ss}   {Last.Operation}\n{Path.GetFileName(Last.Target)}";
    }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly string _store;
    private bool _loading;
    private bool _rebinding;
    private Entry _display;
    private bool _interrupted;
    private bool _level;
    private UnrealReviewChange[] _changes = [];
    private Entry[] _entries = [];

    public UnrealSessions()
    {
        InitializeComponent();
        Opened += (_,_) => { _timer.Start(); Refresh(); };
        _timer.Tick += (_,_) => Refresh();
        Closed += (_,_) => _timer.Stop();
    }

    public UnrealSessions(string repo) : this()
    {
        Heading.Text = "AI Merge   /   " + Path.GetFileName(Path.TrimEndingDirectorySeparator(repo));
        _store = UnrealSession.Store(Native.OS.BasicDirectories.ConfigDir,repo);
    }

    private Entry[] Scan()
    {
        if (!Directory.Exists(_store)) return [];
        var folders = new DirectoryInfo(_store).EnumerateDirectories()
            .Where(d=>Guid.TryParseExact(d.Name,"N",out _) && (d.Attributes & FileAttributes.ReparsePoint)==0)
            .OrderByDescending(d=>d.CreationTimeUtc).Take(50);
        return folders.Select(d=>
        {
            try
            {
                var last = UnrealSession.Read(d.FullName).LastOrDefault();
                return last == null ? null : new Entry(d.FullName, last,
                    File.GetLastWriteTimeUtc(Path.Combine(d.FullName, "review.json")));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                return null;
            }
        }).Where(row=>row!=null).ToArray();
    }

    private async void Refresh()
    {
        if (_loading || !_timer.IsEnabled) return;
        _loading = true;
        try
        {
            var rows = await Task.Run(Scan);
            if (!_timer.IsEnabled) return;
            if (!_entries.SequenceEqual(rows))
            {
                var preserve = History.SelectedIndex > 0 || Sections.SelectedIndex > 0
                    ? (History.SelectedItem as Entry)?.Folder : null;
                _rebinding = true;
                try
                {
                    _entries = rows;
                    History.ItemsSource = rows;
                    History.SelectedIndex = rows.Length == 0 ? -1 : Math.Max(0,Array.FindIndex(rows,x=>x.Folder==preserve));
                }
                finally { _rebinding = false; }
            }
            Open.IsEnabled = History.SelectedItem is Entry;
            if (History.SelectedItem is not Entry entry)
            {
                ResetSession();
                Status.Text = "Run gito-cli analyze in this repository to begin.";
                return;
            }
            var last = entry.Last;
            var interrupted = UnrealSession.Interrupted(last);
            if (_display == entry && _interrupted == interrupted) return;
            if (_display?.Folder != entry.Folder) ResetSession();
            var (events, review) = await Task.Run(() =>
                (UnrealSession.Read(entry.Folder), UnrealDecisionReview.Read(entry.Folder)));
            if (!_timer.IsEnabled || !ReferenceEquals(History.SelectedItem,entry)) return;
            Target.Text = last.Target;
            Phase.Text = interrupted ? "Interrupted   ·   Check the working file and Git index" : $"{last.Operation}   /   {last.Phase}";
            Counts.Text = last.Operation == "level-analyze" ? "External actors   ·   Read-only" : $"{last.Automatic} automatic     {last.Decided} chosen     {last.Pending} pending";
            Events.Text = string.Join("\n\n",events.Select(item=>$"{item.Utc.ToLocalTime():HH:mm:ss}   {item.Phase}\n{item.Message}"));
            Status.Text = last.Backup == null ? "Session " + Path.GetFileName(entry.Folder) : "Backup   " + last.Backup;
            ShowReview(review);
            _display = entry;
            _interrupted = interrupted;
            Dispatcher.UIThread.Post(Feed.ScrollToEnd,DispatcherPriority.Loaded);
        }
        catch (Exception e) { Status.Text = e.Message; }
        finally { _loading = false; }
    }

    private void OnSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_rebinding) return;
        ResetSession();
        Refresh();
    }

    private void ResetSession()
    {
        _display = null;
        Open.IsEnabled = History.SelectedItem is Entry;
        Target.Text = Open.IsEnabled ? "Loading session…" : "Waiting for a CLI session…";
        Events.Text = Counts.Text = Phase.Text = Status.Text = string.Empty;
        _changes = [];
        ChangesList.ItemsSource = null;
        ChangesList.IsVisible = ChangeDetails.IsVisible = false;
        ReviewStatus.Text = GitDetails.Text = Target.Text;
        GitScroll.Offset = default;
    }

    private void ShowReview(UnrealDecisionReview review)
    {
        var previous = _changes.ElementAtOrDefault(ChangesList.SelectedIndex)?.Key;
        _level = review?.Status == "level-analyzed";
        _changes = review?.Changes ?? [];
        GitDetails.Text = DescribeContext(review?.Context);
        ReviewStatus.Text = review == null ? "No decision record is available for this session."
            : _changes.Length == 0 ? "No changes recorded."
            : review.Status switch
            {
                "level-analyzed" => "External actors   ·   Comparison only",
                "verified" => "Verified result",
                "planned" => "Proposed result   ·   Awaiting verification",
                _ => "Analysis   ·   No verified result yet",
            };
        PlanDetails.Text = (_level ? "Report SHA-256   " : "Plan   ") + review?.PlanId + (review?.Hash == null ? "" : $"\nSHA-256   {review.Hash}");
        ChangesList.IsVisible = _changes.Length > 0;
        ChangeDetails.IsVisible = false;
        ChangesList.ItemsSource = _changes.Select((c, i) =>
            $"{i + 1}   ·   {ChoiceLabel(c)}   ·   {c.Text ?? c.Key}").ToArray();
        ChangesList.SelectedIndex = _changes.Length == 0 ? -1 :
            Math.Max(0, Array.FindIndex(_changes, c => c.Key == previous));
        ShowChange();
    }

    private string ChoiceLabel(UnrealReviewChange change)
    {
        if (_level) return change.RequiresHuman ? "Human review" : "Compared";
        var choice = change.Choice ?? "Pending";
        if (change.RequiresHuman) return $"Human review   ·   {choice}";
        return change.Id == null ? $"Automatic   ·   {choice}" : choice;
    }

    private void OnChangeSelected(object sender, SelectionChangedEventArgs e) => ShowChange();

    private void ShowChange()
    {
        var change = _changes.ElementAtOrDefault(ChangesList.SelectedIndex);
        ChangeDetails.IsVisible = change != null;
        if (change == null) return;
        static string Value(string text) => text == "" ? "(empty)" : text ?? "(absent)";
        ChangeDetails.Offset = default;
        ChangeTitle.Text = change.Text ?? change.Key;
        ChangeKey.Text = change.Key;
        ChangeKey.IsVisible = change.Key != ChangeTitle.Text;
        Decision.Text = ChoiceLabel(change);
        Reason.Text = string.IsNullOrWhiteSpace(change.Reason) ? "No reason recorded." : change.Reason;
        BaseValue.Text = Value(change.Original);
        OursValue.Text = Value(change.Ours);
        TheirsValue.Text = Value(change.Theirs);
        ResultValue.Text = _level ? "No scene changes applied" : change.Choice == null ? "Pending" : Value(change.Result);
    }

    private static string DescribeContext(GitDecisionContext context)
    {
        if (context?.Status != "available")
            return "Git context unavailable" + (context?.Reason == null ? "." : "   ·   " + context.Reason.Replace('_', ' '));

        var text = new StringBuilder();
        foreach (var (name, side) in new[] { ("Base", context.Base), ("Ours", context.Ours), ("Theirs", context.Theirs) })
        {
            text.Append(name);
            if (side?.Branch != null) text.Append("   ·   ").Append(side.Branch);
            text.Append("   ·   ").AppendLine(side?.Commit ?? "Unknown commit");
            if (side?.MatchingRefs is { Length: > 0 } refs)
                text.Append("Matching refs   ").AppendLine(string.Join(", ", refs));
            foreach (var item in side?.History ?? [])
            {
                if (item == null) continue;
                text.AppendLine().AppendLine(item.Subject).AppendLine(item.Commit);
                if (item.CoChangedPaths is { Length: > 0 })
                {
                    text.AppendLine("Also changed");
                    foreach (var path in item.CoChangedPaths) text.Append("    ").AppendLine(path);
                    if (item.Truncated) text.AppendLine("    … more paths omitted");
                }
            }
            text.AppendLine();
        }
        return text.ToString().TrimEnd();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        if (History.SelectedItem is Entry item && Directory.Exists(item.Folder))
            Native.OS.OpenInFileManager(item.Folder);
    }
}
