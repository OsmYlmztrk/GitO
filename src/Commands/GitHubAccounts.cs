using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    // Git owns credential storage. Only account names and Git exit codes cross this boundary.
    public sealed class GitHubAccounts(string repository)
    {
        private const string Key = "credential.https://github.com.username";
        private static readonly SemaphoreSlim LoginLock = new(1, 1);
        public record Target(string Name, string Url, string Login);
        public record State(string Author, string Selected, string[] Accounts, bool HasOverride, bool ManagerAvailable);

        public static bool IsGitHub(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" &&
            u.IsDefaultPort && u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);

        public static Target Parse(string name, string url)
        {
            if (!IsGitHub(url)) return null;
            var uri = new Uri(url);
            var login = Uri.UnescapeDataString(uri.UserInfo.Split(':')[0]);
            return new(name, "https://github.com" + uri.AbsolutePath, login);
        }

        public static bool Valid(string name) => !string.IsNullOrEmpty(name) && name.Length <= 39 &&
            name[0] != '-' && name[^1] != '-' && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

        public static string ExplainFailure(string message)
        {
            if (message.Contains("Repository not found", StringComparison.OrdinalIgnoreCase))
                return "GitHub deposu bulunamadı veya erişim reddedildi. Uzak adresi ve seçili hesabın kuruluş izinlerini kontrol et.";
            if (message.Contains("terminal prompts disabled", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("interactivity has been disabled", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(message, @"https://([a-zA-Z0-9-]{1,39})@github\.com");
                var account = match.Success ? "@" + match.Groups[1].Value : "Seçili hesap";
                return $"{account} için kullanılabilir GitHub oturumu yok. GitHub menüsünden giriş yap. Tarayıcı başka bir hesap açıyorsa Cihaz koduyla giriş seçeneğini kullan.";
            }
            return message;
        }

        // Windows GCM distinguishes these two prefixes even though GitHub handles
        // are case insensitive. Never change the process environment or Git config.
        private sealed record Catalog(Dictionary<string, string> Names, bool Available)
        {
            public string Resolve(string login)
            {
                if (Valid(login)) return Names.GetValueOrDefault(login);
                return string.IsNullOrEmpty(login) && Names.Count == 1 ? Names.Values.First() : null;
            }
        }

        private async Task<Catalog> DiscoverAsync(string url)
        {
            var preferred = Environment.GetEnvironmentVariable("GCM_NAMESPACE");
            if (string.IsNullOrEmpty(preferred))
                preferred = (await Run(false, "config", "--get-urlmatch", "credential.namespace", url)).Text;
            if (string.IsNullOrEmpty(preferred)) preferred = "git";

            var stores = OperatingSystem.IsWindows() && (preferred is "git" or "Git")
                ? new[] { preferred, preferred == "git" ? "Git" : "git" }
                : new string[] { null };
            var queries = stores.Select(store => RunInStore(store, false, "credential-manager", "github", "list", "--no-ui"));
            var lists = await Task.WhenAll(queries);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < lists.Length; i++)
            {
                if (!lists[i].Ok) continue;
                foreach (var name in lists[i].Text.Split(['\r','\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    if (Valid(name)) names.TryAdd(name, stores[i]);
            }
            return new(names, lists.Any(l => l.Ok));
        }

        private async Task<string> SelectedAsync(Target target) =>
            target.Login.Length > 0 ? target.Login :
                (await Run(false, "config", "--get-urlmatch", "credential.username", target.Url)).Text;

        public async Task<string> ResolveAsync(Target target)
        {
            if (target == null) return null;
            var login = SelectedAsync(target);
            var discovery = DiscoverAsync(target.Url);
            return (await discovery).Resolve(await login);
        }

        public async Task<string> RemoteUrlAsync(string remote) =>
            (await Run(false, "remote", "get-url", "--", remote)).Text;

        public async Task<State> ReadAsync(Target target)
        {
            var discovery = DiscoverAsync(target.Url);
            var author = await Run(false, "config", "--get", "user.name");
            var local = await Run(false, "config", "--local", "--get", Key);
            var catalog = await discovery;
            return new(author.Text, await SelectedAsync(target), catalog.Names.Keys.ToArray(), local.Ok, catalog.Available);
        }

        public async Task<string> LoginAsync(Target target, string name, bool device = false)
        {
            if (!Valid(name)) return "Geçerli bir GitHub kullanıcı adı gir.";
            if (!await LoginLock.WaitAsync(0)) return "Başka bir giriş işlemi sürüyor.";
            try
            {
                var store = (await DiscoverAsync(target.Url)).Resolve(name);
                var result = device
                    ? await RunInStore(store, true, "credential-manager", "github", "login", "--username", name, "--device", "--no-ui", "--force")
                    : await RunInStore(store, true, "credential-manager", "github", "login", "--username", name, "--browser", "--force");
                if (!result.Ok) return "Giriş iptal edildi veya tamamlanamadı.";
                var catalog = await DiscoverAsync(target.Url);
                if (!catalog.Available) return "Git Credential Manager hesap listesini okuyamadı.";
                if (!catalog.Names.ContainsKey(name))
                    return $"@{name} kaydedilmedi. GitHub’da seçili hesabı kontrol et.";
                return null;
            }
            finally { LoginLock.Release(); }
        }

        public async Task<bool> SelectAsync(string name)
        {
            if (name == null) return (await Run(false, "config", "--local", "--unset-all", Key)).Ok;
            return Valid(name) && (await Run(false, "config", "--local", "--replace-all", Key, name)).Ok;
        }

        public async Task<bool> TestAsync(Target target, string name)
        {
            if (!Valid(name) || !IsGitHub(target.Url)) return false;
            // Explicit username prevents another global identity from satisfying this test.
            var url = new UriBuilder(target.Url) { UserName = name }.Uri.AbsoluteUri;
            var store = (await DiscoverAsync(target.Url)).Resolve(name);
            return (await RunInStore(store, false, "ls-remote", "--", url, "HEAD")).Ok;
        }

        private Task<(bool Ok, string Text)> Run(bool login, params string[] args) => RunInStore(null, login, args);

        private async Task<(bool Ok, string Text)> RunInStore(string store, bool login, params string[] args)
        {
            // The device code must stay visible in Git Credential Manager's own console.
            var console = login && args.Contains("--device");
            var start = new ProcessStartInfo(Native.OS.GitExecutable)
            {
                WorkingDirectory = repository,
                UseShellExecute = false, CreateNoWindow = !console,
                RedirectStandardOutput = !console, RedirectStandardError = !console, RedirectStandardInput = !console,
            };
            foreach (var arg in args) start.ArgumentList.Add(arg);
            if (store != null) start.Environment["GCM_NAMESPACE"] = store;
            start.Environment.Remove("SOURCEGIT_LAUNCH_AS_ASKPASS");
            start.Environment["GIT_TERMINAL_PROMPT"] = login ? "1" : "0";
            start.Environment["SSH_ASKPASS_REQUIRE"] = "never";
            start.Environment["GIT_ASKPASS"] = "";
            start.Environment["SSH_ASKPASS"] = "";
            if (login) start.Environment.Remove("GCM_INTERACTIVE");
            else start.Environment["GCM_INTERACTIVE"] = "never";
            try
            {
                using var proc = Process.Start(start);
                if (proc == null) return (false, "");
                if (!console) proc.StandardInput.Close();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(login ? 900 : 20));
                var output = console ? Task.FromResult("") : proc.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = console ? Task.FromResult("") : proc.StandardError.ReadToEndAsync(timeout.Token);
                try
                {
                    await proc.WaitForExitAsync(timeout.Token);
                    await errors;
                    var text = await output;
                    return proc.ExitCode == 0 ? (true, text.Trim()) : (false, "");
                }
                catch (OperationCanceledException)
                {
                    if (!proc.HasExited) proc.Kill(true);
                    return (false, "");
                }
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return (false, "");
            }
        }
    }
}
