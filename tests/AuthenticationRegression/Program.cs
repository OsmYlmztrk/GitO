using System.Diagnostics;
using System.Reflection;
using SourceGit.Commands;
using Remote = SourceGit.Models.Remote;
using Branch = SourceGit.Models.Branch;

// Child process used as a synthetic Git/GCM. No user accounts, network or real Git writes.
if (args.Length != 0)
{
    var storeName = Environment.GetEnvironmentVariable("GCM_NAMESPACE");
    if (args[0] == "credential-manager" && args.Contains("list"))
        Console.WriteLine(storeName switch
        {
            "git" => "personal\nshared",
            "Git" => "work\nSHARED",
            "custom" => "isolated",
            _ => "",
        });
    else if (args[0] == "config" && args.Contains("credential.username"))
        Console.WriteLine("work");
    else if (args[0] == "remote")
        Console.WriteLine("https://github.com/org/repo");
    else if (args[0] == "ls-remote" && storeName != "Git")
        Environment.ExitCode = 1;
    else if (args.Contains("fetch") || args.Contains("push") || args.Contains("pull") || args.Contains("locks"))
        File.WriteAllText("observed-store", storeName ?? "missing");
    return;
}

// Run: dotnet run --project tests/AuthenticationRegression -c Release -p:DisableAOT=true
// All credentials below are synthetic and isolated from the user's Git configuration.
SourceGit.Native.OS.GitExecutable = "git";
var root = Path.Combine(Path.GetTempPath(), "gito-auth-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var config = Path.Combine(root, "gitconfig");
    var store = Path.Combine(root, "credentials").Replace('\\', '/');
    var marker = Path.Combine(root, "prompted").Replace('\\', '/');
    var askpass = Path.Combine(root, "askpass.sh").Replace('\\', '/');
    File.WriteAllText(askpass, $"#!/bin/sh\necho called >> '{marker}'\nexit 1\n");
    File.WriteAllText(config, $"[credential]\n\thelper = store --file=\"{store}\"\n[core]\n\taskPass = sh '{askpass}'\n");

    ProcessStartInfo Start(Command command)
    {
        var info = (ProcessStartInfo)typeof(Command)
            .GetMethod("CreateGitStartInfo", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(command, [true])!;
        info.WorkingDirectory = root;
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = config;
        info.Environment.Remove("GIT_CONFIG_COUNT");
        return info;
    }

    async Task<(int Code, string Output)> Run(Command command, string input = "")
    {
        var info = Start(command);
        info.RedirectStandardInput = true;
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(true); throw; }
        await error; // Never print credential output, even on failure.
        return (process.ExitCode, await output);
    }

    var remote = new Remote { Name = "origin" };
    var background = new Fetch(root, remote);
    var missing = GitHubAccounts.ExplainFailure("fatal: could not read Password for 'https://demo@github.com': terminal prompts disabled");
    Check(missing.Contains("@demo") && !missing.Contains("fatal:"), "Missing login identifies the account");
    Check(GitHubAccounts.ExplainFailure("Repository not found").Contains("izin"), "Repository access has separate guidance");
    Check(GitHubAccounts.ExplainFailure("DNS failed") == "DNS failed", "Other errors preserved");
    Check(!GitHubAccounts.ExplainFailure("Authentication failed for https://demo:secret@github.com").Contains("secret"), "No embedded password in guidance");
    if (OperatingSystem.IsWindows())
    {
        var github = new Remote { Name = "origin", URL = "https://github.com/team/project.git" };
        var branch = new Branch { Name = "main" };
        foreach (var command in new Command[] {
            new Fetch(root, github, false, false), new Fetch(root, github, branch, branch),
            new Pull(root, github, branch, false), new DoesBranchExistOnRemote(root, github, branch),
            new Push(root, branch, github, branch, false, false, false, false, false),
            new Push(root, github, "main", false) })
        {
            var env = Start(command).Environment;
            Check(!command.AllowInteractiveAuthentication && env["GCM_INTERACTIVE"] == "0" &&
                env["GIT_ASKPASS"] == "" && env["SSH_ASKPASS_REQUIRE"] == "never",
                command.GetType().Name + " uses saved GitHub credentials without prompts");
        }
        github.PushURL = "git@github.com:team/project.git";
        Check(new Push(root, github, "main", false).AllowInteractiveAuthentication, "SSH push URL retains SSH login");
        Check(!GitHubAccounts.IsGitHub("https://github.com.example.org/team/project"), "Lookalike host excluded");
        Check(!GitHubAccounts.Valid("--force") && GitHubAccounts.Valid("octo-cat"), "Reject option-like login");
        var target = GitHubAccounts.Parse("origin", "https://demo:discard@github.com/a/b.git?ignored");
        Check(target.Login == "demo" && target.Url == "https://github.com/a/b.git", "Account menu strips credentials");
        Check((await Run(new Command { Args = "init -q" })).Code == 0, "Isolated account repository");
        var accounts = new GitHubAccounts(root);
        Check(await accounts.SelectAsync("octo-cat"), "Local account selection");
        var selected = await Run(new Command { Args = "config --local --get credential.https://github.com.username" });
        Check(selected.Output.Trim() == "octo-cat", "Selected credential saved");
        Check((await Run(new Command { Args = "config --local --get user.name" })).Code != 0, "Author untouched");
        Check(await accounts.SelectAsync(null), "Clear account override");

        var oldNamespace = Environment.GetEnvironmentVariable("GCM_NAMESPACE");
        try
        {
            Check(Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "AuthenticationRegression", "Use the test apphost as fake git");
            SourceGit.Native.OS.GitExecutable = Environment.ProcessPath!;
            Environment.SetEnvironmentVariable("GCM_NAMESPACE", null);
            var origin = GitHubAccounts.Parse("origin", github.URL);
            var state = await accounts.ReadAsync(origin);
            Check(state.Accounts.SequenceEqual(new[] { "personal", "shared", "work" }), "Merge both stores and deduplicate logins");
            Check(await accounts.ResolveAsync(origin) == "Git", "Selected login found in alternate store");
            Check(await accounts.ResolveAsync(origin with { Login = "PERSONAL" }) == "git", "URL login has priority");
            Check(await accounts.ResolveAsync(origin with { Login = "missing" }) == null, "Never substitute a different account");
            Check(await accounts.TestAsync(origin, "work"), "Connection check uses matching store");
            Environment.SetEnvironmentVariable("GCM_NAMESPACE", "Git");
            Check(await accounts.ResolveAsync(origin with { Login = "shared" }) == "Git", "Explicit preference wins for duplicates");
            Check(await accounts.ResolveAsync(origin with { Login = "personal" }) == "git", "Reverse fallback");
            Environment.SetEnvironmentVariable("GCM_NAMESPACE", "custom");
            Check((await accounts.ReadAsync(origin)).Accounts.SequenceEqual(new[] { "isolated" }), "Preserve isolated custom store");
            Environment.SetEnvironmentVariable("GCM_NAMESPACE", null);
            github.PushURL = null;
            foreach (var operation in new Command[] { new Fetch(root, github), new Push(root, github, "main", false),
                new Pull(root, github, branch, false), new QueryVerifiedLFSLocks(root, "origin") })
            {
                var observed = Path.Combine(root, "observed-store");
                File.Delete(observed);
                await operation.ExecAsync();
                Check(File.ReadAllText(observed) == "Git", operation.GetType().Name + " inherits selected store");
            }
            Check(Environment.GetEnvironmentVariable("GCM_NAMESPACE") == null, "No environment leak");
        }
        finally
        {
            Environment.SetEnvironmentVariable("GCM_NAMESPACE", oldNamespace);
            SourceGit.Native.OS.GitExecutable = "git";
        }
    }
    var info = Start(background);
    Check(!background.AllowInteractiveAuthentication, "Automatic fetch is noninteractive");
    Check(info.Environment["GCM_INTERACTIVE"] == "0", "Credential Manager dialogs disabled");
    Check(info.Environment["GIT_TERMINAL_PROMPT"] == "0", "Terminal prompts disabled");
    Check(info.Environment["GIT_ASKPASS"] == "", "HTTP askpass disabled");
    Check(info.Environment["SSH_ASKPASS_REQUIRE"] == "never", "SSH askpass disabled");
    Check(!info.Environment.ContainsKey("SOURCEGIT_LAUNCH_AS_ASKPASS"), "No app askpass launch in background");
    foreach (var manual in new Command[] {
        new Fetch(root, remote, false, false),
        new Fetch(root, remote, new Branch { Name = "main" }, new Branch { Name = "main" }) })
    {
        Check(manual.AllowInteractiveAuthentication, "Manual fetch permits login");
        Check(Start(manual).Environment["SOURCEGIT_LAUNCH_AS_ASKPASS"] == "TRUE", "Manual SSH login preserved");
    }

    const string request = "protocol=https\nhost=gito-auth-test.invalid\n\n";
    foreach (var passive in new Command[] { new QueryVerifiedLFSLocks(root, "origin"), LFS.Background(root) })
    {
        Check(!passive.AllowInteractiveAuthentication && !passive.RaiseError, "Passive LFS refresh is silent");
        passive.Args = "credential fill";
        Check((await Run(passive, request)).Code != 0 && !File.Exists(marker), "Passive LFS cannot launch askpass");
    }
    Check(new LFS(root).AllowInteractiveAuthentication, "Explicit LFS actions still permit login");
    background.Args = "credential fill";
    Check((await Run(background, request)).Code != 0, "Missing credentials fail promptly");
    Check(!File.Exists(marker), "Configured askpass was never launched");

    var approve = new Command { Args = "credential approve", AllowInteractiveAuthentication = false };
    Check((await Run(approve, "protocol=https\nhost=gito-auth-test.invalid\nusername=test-user\npassword=synthetic-test-value\n\n")).Code == 0,
        "One login can save credentials through the configured helper");
    for (var i = 0; i < 3; i++)
    {
        var result = await Run(background, request);
        Check(result.Code == 0 && result.Output.Contains("password=synthetic-test-value"), "Repeated background requests reuse saved credentials");
    }
    Check(!File.Exists(marker), "Reusing credentials opens no prompts");
    if (!OperatingSystem.IsLinux())
    {
        background.Args = "config --get-all credential.helper";
        var helpers = await Run(background);
        Check(helpers.Code == 0 && helpers.Output.Trim() == $"store --file={store}", "Configured helper is preserved without an added manager");
    }
    File.Delete(store);
    background.Args = "credential fill";
    Check((await Run(background, request)).Code != 0 && !File.Exists(marker), "Lost credentials do not trigger repeated login dialogs");
    Console.WriteLine("All authentication regression checks passed.");
}
finally
{
    Directory.Delete(root, true);
}

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
    Console.WriteLine("PASS: " + description);
}
