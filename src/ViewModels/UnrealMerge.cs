using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public enum UnrealMergeStepState
    {
        Pending,
        Running,
        Done,
        Skipped,
        Failed,
    }

    public class UnrealMergeStep : ObservableObject
    {
        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public string Detail
        {
            get => _detail;
            set => SetProperty(ref _detail, value);
        }

        public string Time
        {
            get => _time;
            set => SetProperty(ref _time, value);
        }

        public UnrealMergeStepState State
        {
            get => _state;
            set
            {
                if (SetProperty(ref _state, value))
                {
                    OnPropertyChanged(nameof(IsPending));
                    OnPropertyChanged(nameof(IsRunning));
                    OnPropertyChanged(nameof(IsDone));
                    OnPropertyChanged(nameof(IsSkipped));
                    OnPropertyChanged(nameof(IsFailed));
                }
            }
        }

        public bool IsPending => _state == UnrealMergeStepState.Pending;
        public bool IsRunning => _state == UnrealMergeStepState.Running;
        public bool IsDone => _state == UnrealMergeStepState.Done;
        public bool IsSkipped => _state == UnrealMergeStepState.Skipped;
        public bool IsFailed => _state == UnrealMergeStepState.Failed;

        public DateTime StartedAt { get; set; }

        public UnrealMergeStep(string title)
        {
            _title = title;
        }

        private string _title;
        private string _detail = string.Empty;
        private string _time = string.Empty;
        private UnrealMergeStepState _state = UnrealMergeStepState.Pending;
    }

    /// <summary>
    ///     What the merge of one conflicted Unreal asset needs to know.
    /// </summary>
    public class UnrealMergeTarget
    {
        public string Path { get; set; }
        public string Project { get; set; }
        public string Editor { get; set; }
        public string Plugin { get; set; }
        public string OursLabel { get; set; }
        public string TheirsLabel { get; set; }
    }

    /// <summary>
    ///     How a merge ended, for the conflict panel.
    /// </summary>
    public class UnrealMergeOutcome
    {
        public bool Staged { get; set; }
        public bool IsError { get; set; }
        public bool CanResolve { get; set; }
        public bool CanUseUnrealWindow { get; set; }
        public string Message { get; set; } = string.Empty;
        public List<Models.BlueprintMergeChange> Changes { get; set; }
    }

    /// <summary>
    ///     MyGitGUI: merges a conflicted Unreal asset step by step while the repository page waits: read the three
    ///     versions, let our GitBlueprintMerge plugin combine them in the background, open its merge window in Unreal
    ///     when there are conflicts, then save and stage the result. Ends with a notification.
    /// </summary>
    public class UnrealMerge : Popup
    {
        public enum Mode
        {
            /// <summary>Merge in the background; open our merge window only for conflicts.</summary>
            Auto,
            /// <summary>Open our merge window right away.</summary>
            Resolve,
            /// <summary>Unreal's own merge window (keeps one side), for assets our plugin can't read.</summary>
            UnrealWindow,
        }

        public string Title { get; }
        public string OursLabel { get; }
        public string TheirsLabel { get; }
        public List<UnrealMergeStep> Steps { get; } = [];

        public string Elapsed
        {
            get => _elapsed;
            private set => SetProperty(ref _elapsed, value);
        }

        public string Hint
        {
            get => _hint;
            private set => SetProperty(ref _hint, value);
        }

        public UnrealMerge(Repository repo, Conflict owner, UnrealMergeTarget target, Mode mode)
        {
            _repo = repo;
            _owner = owner;
            _target = target;
            _transaction = new Models.UnrealGitTransaction(repo.FullPath,target.Path,Native.OS.GitExecutable);
            _mode = mode;
            _assetName = System.IO.Path.GetFileName(target.Path);

            Title = $"Merge {_assetName}";
            OursLabel = string.IsNullOrEmpty(target.OursLabel) ? "your branch" : target.OursLabel;
            TheirsLabel = string.IsNullOrEmpty(target.TheirsLabel) ? "incoming" : target.TheirsLabel;
            CanTerminate = true;

            _read = new UnrealMergeStep("Get Base, Ours and Theirs from Git");
            _analyze = new UnrealMergeStep("Combine both sides (Unreal, in the background)");
            _decide = new UnrealMergeStep(mode == Mode.UnrealWindow ? "Merge in Unreal's merge window" : "Review and decide in Unreal");
            _save = new UnrealMergeStep("Save and stage the result");

            Steps.Add(_read);
            if (mode == Mode.Auto)
                Steps.Add(_analyze);
            Steps.Add(_decide);
            Steps.Add(_save);
        }

        public override async Task<bool> Sure()
        {
            _startedAt = DateTime.Now;
            var timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick());
            timer.Start();

            var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MyGitGUI", "Unreal", Guid.NewGuid().ToString("N"));
            UnrealMergeOutcome outcome;
            try
            {
                outcome = await RunAsync(tempDir);
            }
            catch (Exception e)
            {
                foreach (var step in Steps)
                {
                    if (step.IsRunning)
                        End(step, UnrealMergeStepState.Failed, e.Message);
                }
                outcome = new UnrealMergeOutcome() { IsError = true, CanUseUnrealWindow = true, Message = $"Couldn't merge {_assetName}: {e.Message}" };
            }
            finally
            {
                timer.Stop();
                try
                {
                    if (Directory.Exists(tempDir))
                        Directory.Delete(tempDir, true);
                }
                catch
                {
                    // Unreal works on its own copies; a leftover temp folder is harmless.
                }
            }

            if (_guard != null && (outcome.Staged || outcome.IsError || _save.IsSkipped))
                outcome.Message += $"\nBackup: {_guard.Backup}";
            if (outcome.IsError && File.Exists(_lastLog))
                outcome.Message += $"\nUnreal log: {_lastLog}";
            if (outcome.Staged || outcome.IsError || _save.IsSkipped)
            {
                _repo.SendNotification(outcome.Message, outcome.IsError);
                App.RequestAttention();
            }

            if (outcome.Staged)
                _repo.MarkWorkingCopyDirtyManually();

            _owner?.ShowUnrealOutcome(outcome);
            return true;
        }

        public override void Terminate()
        {
            if (!CanTerminate)
                return;
            _terminated = true;
            try
            {
                if (_process is { HasExited: false })
                    _process.Kill(true);
            }
            catch
            {
                // Already gone.
            }
        }

        private async Task<UnrealMergeOutcome> RunAsync(string tempDir)
        {
            // 1. The three versions, with real content (LFS is resolved by git's filters).
            Begin(_read, "Reading the conflicting versions from Git...");
            var result = Models.UnrealBackup.CheckTarget(_repo.FullPath,
                _target.Path.Replace('/',System.IO.Path.DirectorySeparatorChar));
            if (Models.UnrealEngine.GuardedMerge)
            {
                if (_mode == Mode.UnrealWindow || !Models.UnrealEngine.SupportsMergePath(_target.Path))
                    throw new IOException("Native -diff merge and map writes are unavailable in this preview.");
                var error = Models.UnrealEngine.CompatibilityError(_target.Editor,_target.Plugin);
                if (error != null) throw new IOException(error);
            }
            _guard = await Task.Run(() =>
            {
                var guard = new Models.UnrealMergeGuard(result, Native.OS.BasicDirectories.ConfigDir);
                Models.UnrealBackup.Record(guard, result, _repo.FullPath);
                return guard;
            });
            if (_terminated)
                return Cancelled();
            _conflict = await _transaction.ReadAsync();
            if (_terminated)
                return Cancelled();
            var stages = await new Commands.CheckoutConflictStages(_repo.FullPath, _target.Path).GetResultAsync();
            if (stages.Ours == null || stages.Theirs == null || stages.Base == null)
            {
                DeleteFiles(stages.Base, stages.Ours, stages.Theirs);
                End(_read, UnrealMergeStepState.Failed, "Missing a version (both added?)");
                return Error($"Couldn't read the conflicting versions of {_assetName}.");
            }

            Directory.CreateDirectory(tempDir);
            var name = System.IO.Path.GetFileNameWithoutExtension(_target.Path);
            var ext = System.IO.Path.GetExtension(_target.Path);
            Directory.CreateDirectory(SessionDirectory);
            var files = new Revisions()
            {
                // Unreal shows the text after '#' in the file name as the revision label.
                Base = MoveTo(stages.Base, System.IO.Path.Combine(tempDir, $"{name}#Base{ext}")),
                Ours = MoveTo(stages.Ours, System.IO.Path.Combine(tempDir, $"{name}#Ours{ext}")),
                Theirs = MoveTo(stages.Theirs, System.IO.Path.Combine(tempDir, $"{name}#Theirs{ext}")),
                Merged = System.IO.Path.Combine(SessionDirectory, "Candidate" + ext),
                Result = System.IO.Path.Combine(_repo.FullPath, _target.Path),
            };
            if (_terminated)
                return Cancelled();
            await Task.Run(() =>
            {
                foreach (var (revision, input) in new[] { ("Base", files.Base), ("Ours", files.Ours), ("Theirs", files.Theirs) })
                {
                    Models.UnrealMergeGuard.Validate(input);
                    Models.UnrealBackup.KeepRevision(_guard, revision, input);
                }
            });
            if (_terminated)
                return Cancelled();
            await VerifyConflictAsync();
            End(_read, UnrealMergeStepState.Done, string.Empty);

            if (_mode == Mode.UnrealWindow || ext.Equals(".umap", StringComparison.OrdinalIgnoreCase))
            {
                if (_mode == Mode.Auto)
                    End(_analyze, UnrealMergeStepState.Skipped, "World packages require Unreal's native window.");
                _decide.Title = "Merge in Unreal's merge window";
                return await RunUnrealWindowAsync(files);
            }

            // 2. Combine in the background; only conflicts need a person.
            if (_mode == Mode.Auto)
            {
                Begin(_analyze, "Unreal is loading your project in the background (no window). The first run can take a minute.");
                var report = await RunPluginAsync(files, false);
                if (_terminated)
                    return Cancelled();

                var total = report.Summary.Ours + report.Summary.Theirs + report.Summary.Both;
                var analysis = report.Conflicts.Count > 0
                    ? $"{total} change(s) combined, {report.Conflicts.Count} conflict(s) need you"
                    : $"{total} change(s) combined, no conflicts";
                if (report.Unsupported.Count > 0)
                    analysis += $", {report.Unsupported.Count} can't be merged automatically";
                End(_analyze, UnrealMergeStepState.Done, analysis);
                if (Models.UnrealEngine.GuardedMerge && report.Unsupported.Count > 0)
                    return Error("This preview cannot safely combine every change. No file was staged. Review these differences in Unreal:\n" +
                        string.Join("\n",report.Unsupported),report);

                // MyGitGUI: even a clean merge opens the window, so the person sees what was combined before it is staged.
                // Changes the plugin can't merge yet: the merge window lists them and lets the person leave them out.
                if (report.Problems.Count > 0 && report.Unsupported.Count == 0)
                {
                    End(_decide, UnrealMergeStepState.Skipped, string.Empty);
                    return Error($"Couldn't merge {_assetName}: {string.Join(" ", report.Problems)}", report);
                }
            }

            // 3. Our merge window in Unreal.
            Begin(_decide, $"Switch to Unreal: the \"Merge {name}\" window shows both versions side by side. " +
                "Check what was combined, pick Keep ours or Take theirs for each conflict, then press Merge. Closing the window cancels without changes.");
            var decided = await RunPluginAsync(files, true);
            if (_terminated)
                return Cancelled();

            if (!decided.Written)
            {
                if (decided.Problems.Count > 0)
                {
                    End(_decide, UnrealMergeStepState.Failed, string.Join(" ", decided.Problems));
                    return Error($"Couldn't merge {_assetName}: {string.Join(" ", decided.Problems)}", decided);
                }

                End(_decide, UnrealMergeStepState.Skipped, "Closed without merging");
                return new UnrealMergeOutcome()
                {
                    CanResolve = true,
                    Changes = ListChanges(decided),
                    Message = $"The merge window was closed without merging; nothing changed. {decided.Conflicts.Count} conflict(s) still need a decision: " +
                        "use Resolve in Unreal, or keep one side with Take Ours / Take Theirs.",
                };
            }

            if (Models.UnrealEngine.GuardedMerge && (decided.Protocol != 2 || decided.LeftOut.Count > 0 ||
                decided.Unsupported.Count > 0 || decided.Summary.Resolved != decided.Conflicts.Count))
                throw new IOException("The review contains unsupported or incomplete changes. The candidate was kept for inspection.");
            Models.UnrealMergeGuard.Validate(files.Merged);
            Hint = "Reopening the saved package in a separate Unreal process...";
            var candidateHash = await Task.Run(() => Models.UnrealMergeGuard.Hash(files.Merged));
            await VerifyOutputAsync(files, decided.Protocol);
            End(_decide, UnrealMergeStepState.Done, $"{decided.Summary.Resolved} decision(s)");
            return await StageAsync(files, decided, candidateHash);
        }

        private string SessionDirectory => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_guard.Backup)!, "Merge");
        private string Commandlet => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_target.Editor)!, "UnrealEditor-Cmd.exe");

        private async Task<int> RunEditorAsync(string phase, string command, params string[] arguments)
        {
            var interactive = command == null;
            var exe = interactive ? _target.Editor : Commandlet;
            if (!File.Exists(exe))
                throw new FileNotFoundException($"Unreal executable not found: {exe}");

            _lastLog = System.IO.Path.Combine(SessionDirectory, phase + ".log");
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = !interactive };
            var args = info.ArgumentList;
            args.Add(_target.Project);
            args.Add(interactive ? "-GitBlueprintMergeUI" : "-run=" + command);
            args.Add("-PLUGIN=" + _target.Plugin);
            args.Add("-EnablePlugins=GitBlueprintMerge");
            args.Add("-abslog=" + _lastLog);
            args.Add("-nopause");
            args.Add("-NoP4");
            if (!interactive)
            {
                args.Add("-unattended");
                args.Add("-nullrhi");
                args.Add("-nosplash");
            }
            foreach (var arg in arguments)
                args.Add(arg);

            using var process = Process.Start(info) ?? throw new IOException("Could not start Unreal.");
            _process = process;
            try
            {
                await process.WaitForExitAsync();
                if (Models.UnrealEngine.GuardedMerge && !_terminated && process.ExitCode == 0)
                    await Task.Run(() => Models.UnrealMergeGuard.CheckEditorLog(_lastLog,_target.Plugin));
                return process.ExitCode;
            }
            finally
            {
                _process = null;
            }
        }

        private async Task<Models.BlueprintMergeReport> RunPluginAsync(Revisions files, bool interactive)
        {
            if (interactive)
                CanTerminate = false;

            var phase = interactive ? "review" : "analysis";
            var reportPath = System.IO.Path.Combine(SessionDirectory, phase + ".json");
            var output = interactive ? files.Merged : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(files.Base)!, "Analysis.uasset");
            var args = new List<string> { "-Base=" + files.Base, "-Ours=" + files.Ours, "-Theirs=" + files.Theirs,
                "-Report=" + reportPath, "-Output=" + output };
            var package = Models.UnrealEngine.GetPackageName(_target.Project, files.Result);
            if (!string.IsNullOrEmpty(package))
                args.Add("-PackageName=" + package);
            if (interactive)
            {
                args.Add("-OursLabel=" + OursLabel);
                args.Add("-TheirsLabel=" + TheirsLabel);
            }

            var code = await RunEditorAsync(phase, interactive ? null : "GitBlueprintMerge", args.ToArray());
            if (_terminated)
                return null;

            return await Models.BlueprintMergeReport.ReadResultAsync(reportPath, output,
                System.IO.Path.GetFileNameWithoutExtension(_target.Path), interactive, code, JsonCodeGen.Default.BlueprintMergeReport);
        }

        private async Task VerifyOutputAsync(Revisions files, int protocol)
        {
            var code = protocol >= 2
                ? await RunEditorAsync("validation", "GitBlueprintMerge", "-Validate=" + files.Merged, "-ExpectedAsset=" + System.IO.Path.GetFileNameWithoutExtension(_target.Path))
                : await RunEditorAsync("validation", "GitBlueprintMergeTestCase", "-Dump=" + files.Merged);
            if (code != 0)
                throw new IOException($"Unreal could not validate the saved package (exit {code}). Nothing staged.");
        }

        private async Task<UnrealMergeOutcome> RunUnrealWindowAsync(Revisions files)
        {
            Begin(_decide, "Finish the merge in Unreal. GitO will ask before replacing the working file.");
            CanTerminate = false;
            _save.Title = "Confirm the result and stage it";
            await VerifyConflictAsync();
            if (await Task.Run(_guard.Changed))
                return Error("Asset changed during merge. Restart the merge.");

            // UE 5.8 SetSourceFile requires the fourth path to exist. An empty destination
            // distinguishes cancellation from a legitimate save identical to either side.
            var destination = System.IO.Path.Combine(SessionDirectory, _assetName);
            using (File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            _lastLog = System.IO.Path.Combine(SessionDirectory, "native.log");
            var info = new ProcessStartInfo(_target.Editor) { UseShellExecute = false };
            foreach (var arg in new[] { _target.Project, "-abslog=" + _lastLog, "-diff", files.Theirs, files.Ours, files.Base, destination })
                info.ArgumentList.Add(arg);
            using var editor = Process.Start(info) ?? throw new IOException("Could not start Unreal Editor.");
            await editor.WaitForExitAsync();
            var digest = await Task.Run(() => Models.UnrealMergeGuard.NativeCandidate(editor.ExitCode, destination, _lastLog));
            if (digest == null)
            {
                End(_decide, UnrealMergeStepState.Skipped, "No result saved");
                End(_save, UnrealMergeStepState.Skipped, "Nothing staged");
                return new UnrealMergeOutcome { Message = "Unreal produced no merge result. The conflict remains open." };
            }

            End(_decide, UnrealMergeStepState.Done, "Saved separately for review");
            Begin(_save, "Waiting for confirmation...");
            if (!await App.AskConfirmAsync($"Replace {_target.Path} with the result saved by Unreal and stage it?\n\n" +
                $"GitO checked the package header only. Cancel keeps the conflict open and the result here:\n{destination}"))
            {
                End(_save, UnrealMergeStepState.Skipped, "Not approved");
                return new UnrealMergeOutcome { Message = $"Nothing staged. Review the saved result at {destination}" };
            }

            await VerifyConflictAsync();
            await Task.Run(() => _transaction.ApplyAsync(_guard, destination, digest, _conflict));
            End(_save, UnrealMergeStepState.Done, string.Empty);
            return new UnrealMergeOutcome { Staged = true, Message = $"{_assetName} staged after confirmation. Review it in Unreal before committing." };
        }

        private async Task<UnrealMergeOutcome> StageAsync(Revisions files, Models.BlueprintMergeReport report, string candidateHash)
        {
            Begin(_save, "Writing the merged asset into your working copy and staging it...");
            CanTerminate = false;
            await VerifyConflictAsync();
            var changes = ListChanges(report);
            await Task.Run(() => _transaction.ApplyAsync(_guard, files.Merged, candidateHash, _conflict));
            End(_save, UnrealMergeStepState.Done, string.Empty);

            var summary = report.Summary;
            var automatic = Math.Max(0, summary.Ours + summary.Theirs + summary.Both - summary.Resolved);
            var message = new StringBuilder();
            message.Append(_assetName).Append(" merged and staged.");
            if (summary.Resolved > 0)
                message.Append($"\n- You decided {summary.Resolved} conflict(s).");
            message.Append($"\n- {automatic} change(s) combined automatically.");
            message.Append($"\n- Totals including your choices: {summary.Ours} from {OursLabel}, {summary.Theirs} from {TheirsLabel}, {summary.Both} on both.");
            if (report.EditedByHand)
                message.Append("\n- You edited the result by hand and confirmed your edits.");
            if (report.LeftOut.Count > 0)
            {
                message.Append($"\n- Left out {report.LeftOut.Count} change(s) from {TheirsLabel}; redo them by hand in Unreal before you commit:");
                foreach (var item in report.LeftOut)
                    message.Append("\n    ").Append(item);
            }
            message.Append("\nOpen it in Unreal to check it before you commit.");

            return new UnrealMergeOutcome()
            {
                Staged = true,
                Changes = changes,
                Message = message.ToString(),
            };
        }

        private async Task VerifyConflictAsync()
        {
            if (_conflict != await _transaction.ReadAsync())
                throw new IOException("The Git conflict changed during merge. Refresh and restart.");
        }

        private UnrealMergeOutcome Error(string message, Models.BlueprintMergeReport report = null)
        {
            return new UnrealMergeOutcome()
            {
                IsError = true,
                CanUseUnrealWindow = true,
                Changes = report != null ? ListChanges(report) : null,
                Message = message,
            };
        }

        private UnrealMergeOutcome Cancelled()
        {
            foreach (var step in Steps)
            {
                if (step.IsRunning)
                    End(step, UnrealMergeStepState.Skipped, "Cancelled");
            }

            return new UnrealMergeOutcome() { CanResolve = _mode != Mode.UnrealWindow, Message = "Merge cancelled; nothing changed." };
        }

        /// <summary>
        ///     One line per open conflict, then what merged on its own.
        /// </summary>
        private static List<Models.BlueprintMergeChange> ListChanges(Models.BlueprintMergeReport report)
        {
            var changes = new List<Models.BlueprintMergeChange>();
            if (!report.Written)
            {
                foreach (var conflict in report.Conflicts)
                    changes.Add(new Models.BlueprintMergeChange() { Resolution = "conflict", Text = conflict.Text });
            }

            changes.AddRange(report.Changes.FindAll(x => !x.IsConflict));
            return changes;
        }

        private void Begin(UnrealMergeStep step, string hint)
        {
            step.State = UnrealMergeStepState.Running;
            step.StartedAt = DateTime.Now;
            step.Time = "0:00";
            Hint = hint;
            ProgressDescription = $"{step.Title}...";
        }

        private void End(UnrealMergeStep step, UnrealMergeStepState state, string detail)
        {
            if (step.IsRunning)
                step.Time = FormatTime(DateTime.Now - step.StartedAt);
            else
                step.Time = string.Empty;

            step.State = state;
            step.Detail = detail;
            Hint = string.Empty;
        }

        private void Tick()
        {
            Elapsed = FormatTime(DateTime.Now - _startedAt);
            foreach (var step in Steps)
            {
                if (step.IsRunning)
                    step.Time = FormatTime(DateTime.Now - step.StartedAt);
            }
        }

        private static string FormatTime(TimeSpan span)
        {
            return $"{(int)span.TotalMinutes}:{span.Seconds:D2}";
        }

        private static string MoveTo(string src, string dst)
        {
            if (src == null)
                return null;

            File.Move(src, dst, true);
            return dst;
        }

        private static void DeleteFiles(params string[] files)
        {
            foreach (var file in files)
            {
                if (file != null && File.Exists(file))
                    File.Delete(file);
            }
        }

        private string _lastLog;

        private class Revisions
        {
            public string Base { get; init; }
            public string Ours { get; init; }
            public string Theirs { get; init; }
            public string Merged { get; init; }
            public string Result { get; init; }
        }

        private readonly Repository _repo;
        private readonly Models.UnrealGitTransaction _transaction;
        private readonly Conflict _owner;
        private readonly UnrealMergeTarget _target;
        private readonly Mode _mode;
        private readonly string _assetName;
        private readonly UnrealMergeStep _read;
        private readonly UnrealMergeStep _analyze;
        private readonly UnrealMergeStep _decide;
        private readonly UnrealMergeStep _save;
        private DateTime _startedAt;
        private string _elapsed = "0:00";
        private string _hint = string.Empty;
        private Process _process;
        private bool _terminated;
        private string _conflict;
        private Models.UnrealMergeGuard _guard;
    }
}
