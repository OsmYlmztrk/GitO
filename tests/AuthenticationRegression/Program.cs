using System.Diagnostics;
using System.Reflection;
using SourceGit.Commands;
using Remote = SourceGit.Models.Remote;
using Branch = SourceGit.Models.Branch;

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
