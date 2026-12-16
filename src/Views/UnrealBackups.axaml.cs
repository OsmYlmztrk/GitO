using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class UnrealBackups : Window
    {
        private readonly ViewModels.Repository _repo;
        private readonly string _root = Native.OS.BasicDirectories.ConfigDir;
        private bool _busy;

        public UnrealBackups()
        {
            InitializeComponent();
            Opened += async (_, _) =>
            {
                if (_repo != null)
                    await LoadEntriesAsync();
                else
                    Close();
            };
            Closing += (_, e) => e.Cancel = _busy;
        }

        public UnrealBackups(ViewModels.Repository repo) : this()
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        }

        private async Task LoadEntriesAsync(string note = null)
        {
            try
            {
                var items = await Task.Run(() => Models.UnrealBackup.List(_root, _repo.FullPath));
                Entries.ItemsSource = items;
                Status.Text = note ?? (items.Count == 0 ? "No restorable packages for this repository." : "Choose a revision. Close the asset in Unreal before restoring.");
            }
            catch (Exception e)
            {
                Status.Text = e.Message;
            }
        }

        private void SelectEntry(object sender, SelectionChangedEventArgs e)
        {
            var entry = Entries.SelectedItem as Models.UnrealBackup;
            RestoreButton.IsEnabled = entry != null && !_busy;
            Details.Text = entry == null ? string.Empty : $"{entry.Target}\nSHA-256  {entry.Digest}";
        }

        private async void Restore(object sender, RoutedEventArgs e)
        {
            if (_busy || Entries.SelectedItem is not Models.UnrealBackup entry)
                return;
            _busy = true;
            RestoreButton.IsEnabled = Entries.IsEnabled = false;
            try
            {
                var hash = await Task.Run(() => Models.UnrealMergeGuard.Hash(entry.Target));
                var confirm = new Confirm();
                confirm.SetData($"Replace {entry.Target} with {entry.Label} from {entry.Created:g}?\n\nThis changes only the working file. Staged changes and conflict entries stay in Git.", Models.ConfirmButtonType.OkCancel);
                if (!await confirm.ShowDialog<bool>(this))
                    return;
                var saved = await Task.Run(() => entry.RestoreAsync(_root, _repo.FullPath, hash));
                _repo.MarkWorkingCopyDirtyManually();
                await LoadEntriesAsync($"Restored. Previous file saved at {saved}");
            }
            catch (Exception ex)
            {
                Status.Text = ex.Message;
            }
            finally
            {
                _busy = false;
                Entries.IsEnabled = true;
                RestoreButton.IsEnabled = Entries.SelectedItem != null;
            }
        }

        private void OpenFolder(object sender, RoutedEventArgs e)
        {
            var dir = Entries.SelectedItem is Models.UnrealBackup item
                ? Path.GetDirectoryName(item.Source) : Path.Combine(_root, "UnrealBackups");
            if (Directory.Exists(dir))
                Native.OS.OpenInFileManager(dir);
            else
                Status.Text = "No backup directory yet.";
        }

        private void Dismiss(object sender, RoutedEventArgs e) => Close();
    }
}
