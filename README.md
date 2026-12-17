# GitO

A Windows Git GUI for Unreal and Unity game projects that use Git LFS.

Source and releases: https://github.com/OsmYlmztrk/GitO

GitO is based on [SourceGit](https://github.com/sourcegit-scm/sourcegit), an open-source Git GUI client (MIT License). Thanks to the SourceGit authors and contributors: GitO keeps their code base and adds game-project features on top. GitO is not affiliated with or endorsed by the SourceGit project.

## Windows x64 updates

Use [GitO-win-Setup.exe](https://github.com/OsmYlmztrk/GitO/releases/latest/download/GitO-win-Setup.exe) for automatic updates. On 0.1.0, approve this upgrade once. From 0.2.0, the daily startup check downloads new releases in the background and Velopack installs them at the next launch. Turning off startup checks prevents new automatic downloads. Portable copies require a manual upgrade.

GitO 0.2.1 includes [gito-cli](unreal/CLI_AGENT.md) and experimental UE 5.8 merge tools. The native four-file merge and OFPA level workflow are disabled. Use the GitHub button to choose a saved HTTPS login per repository, sign in or test read access. Your commit author stays unchanged. On Windows GitO checks both Git and git credential namespaces for the selected login. If both contain it, the configured namespace takes priority. Custom namespaces remain isolated. No global Git settings are changed. Use a separate checkout to test project-specific dependencies before relying on merge results.

## Features added by GitO

* **Unreal asset merge:** three-way merge of conflicted `.uasset` files change by change (Blueprint incl. Widget and Anim Blueprints, Data Asset, Data Table, Material Instance), through the included Unreal Engine 5.8 editor plugin. Changes that can't be merged automatically are shown, not dropped silently.
* **Conflict Radar:** warns when a file you are changing is also being changed by someone else on a recently active remote branch.
* A compact commit, branch and conflict layout for daily work on large repositories.

Everything else (history, staging, diff, stash, worktrees, LFS, themes, and more) comes from SourceGit.

**Using GitO with Unreal Engine? Read the [Unreal guide](docs/unreal-guide.md)**: what to install, how to set up the repository (LFS, locks) and how to merge conflicted assets.

## Install

Download `GitO-win-Setup.exe` from the [latest release](https://github.com/OsmYlmztrk/GitO/releases/latest) and run it. It installs for the current user (no admin rights) and keeps GitO up to date: when a new version is out, GitO shows it and installs it with one click.

The release also lists other files; you don't need them. The `.nupkg` files, `RELEASES` and `releases.win.json` are the update packages that installed copies download on their own, `GitO-win-Portable.zip` runs without installing (and doesn't update itself), and `Source code` is added by GitHub.

The installer is not code-signed yet, so Windows SmartScreen may warn on first run: choose "More info" → "Run anyway".

## Requirements

* Windows 10/11 (64-bit)
* [Git](https://git-scm.com/download/win) 2.25.1 or later
* For Unreal asset merge: Unreal Engine 5.8 installed from the Epic Games Launcher (your own Epic license). The merge plugin comes with GitO; nothing else to install.

## Build

```
dotnet build src/SourceGit.csproj -c Debug
```

Unreal plugin:

```
powershell -ExecutionPolicy Bypass -File unreal\build-plugin.ps1 -EngineVersion 5.8
```

## Built with AI

GitO's changes to SourceGit and the Unreal plugin were written with AI assistance ([Claude Code](https://claude.com/claude-code) by Anthropic). The app icon was generated with ChatGPT (OpenAI). Osman Yılmaztürk directs, reviews and tests the work.

## License

[MIT](LICENSE). SourceGit's copyright notice is kept in `LICENSE` together with GitO's. Third-party libraries, fonts, grammar files and icons keep their own licenses, listed in [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md). Both files ship with the app.

Unreal Engine is a trademark of Epic Games, Inc. The plugin only calls engine APIs and contains no engine source; you need your own Unreal Engine license to use it.
