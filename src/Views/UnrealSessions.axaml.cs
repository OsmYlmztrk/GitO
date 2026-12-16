using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SourceGit.Models;

namespace SourceGit.Views;

public partial class UnrealSessions : Window
{
    private sealed record Entry(string Folder, UnrealEvent Last)
    {
        public override string ToString() =>
            $"{Last.Utc.ToLocalTime():MM/dd HH:mm:ss}   {Last.Operation}\n{Path.GetFileName(Last.Target)}";
    }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly string _store;
    private bool _loading;
    private string _display;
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
                return last == null ? null : new Entry(d.FullName,last);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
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
                var preserve = History.SelectedIndex > 0 ? (History.SelectedItem as Entry)?.Folder : null;
                _entries = rows;
                History.ItemsSource = rows;
                History.SelectedIndex = rows.Length == 0 ? -1 : Math.Max(0,Array.FindIndex(rows,x=>x.Folder==preserve));
            }
            Open.IsEnabled = History.SelectedItem is Entry;
            if (History.SelectedItem is not Entry entry)
            {
                Target.Text = "Waiting for a CLI session…";
                Events.Text = Counts.Text = Phase.Text = _display = string.Empty;
                Status.Text = "Run gito-cli analyze in this repository to begin.";
                return;
            }
            var last = entry.Last;
            var interrupted = UnrealSession.Interrupted(last);
            var key = $"{entry.Folder}:{last.Sequence}:{interrupted}";
            if (_display == key) return;
            var events = await Task.Run(()=>UnrealSession.Read(entry.Folder));
            if (!_timer.IsEnabled || !ReferenceEquals(History.SelectedItem,entry)) return;
            Target.Text = last.Target;
            Phase.Text = interrupted ? "Interrupted   ·   Check the working file and Git index" : $"{last.Operation}   /   {last.Phase}";
            Counts.Text = $"{last.Automatic} automatic     {last.Decided} chosen     {last.Pending} pending";
            Events.Text = string.Join("\n\n",events.Select(item=>$"{item.Utc.ToLocalTime():HH:mm:ss}   {item.Phase}\n{item.Message}"));
            Status.Text = last.Backup == null ? "Session " + Path.GetFileName(entry.Folder) : "Backup   " + last.Backup;
            _display = key;
            Dispatcher.UIThread.Post(Feed.ScrollToEnd,DispatcherPriority.Loaded);
        }
        catch (Exception e) { Status.Text = e.Message; }
        finally { _loading = false; }
    }

    private void OnSelection(object sender, SelectionChangedEventArgs e) => Refresh();
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        if (History.SelectedItem is Entry item && Directory.Exists(item.Folder))
            Native.OS.OpenInFileManager(item.Folder);
    }
}
