# GitO

A Git client for Unreal Engine teams. Review changes across branches, manage Git LFS locks and resolve supported Blueprint conflicts with the Unreal Engine 5.8 plugin bundled on Windows.

**[Download GitO for Windows x64](https://github.com/OsmYlmztrk/GitO/releases/latest/download/GitO-win-Setup.exe)** · [All releases](https://github.com/OsmYlmztrk/GitO/releases) · [Unreal setup guide](docs/unreal-guide.md) · [CLI guide (Türkçe)](unreal/CLI_AGENT.md)

**[Download GitO for Linux x64 (preview)](https://github.com/OsmYlmztrk/GitO/releases/download/v0.2.1/GitO-0.2.1-linux-x64.tar.gz)** · [Linux setup (Türkçe)](LINUX.md)

On a glibc-based x86_64 desktop with Git and X11 or XWayland, extract the archive and run `./GitO/GitO`. The preview includes the CLI and .NET runtime. Automatic updates and the Unreal Blueprint merge plugin are unavailable on Linux. Desktop launch still needs testing.

## In development on main

- **Review Unreal merge decisions.** Inspect the base, both branches and the proposed result alongside the reason for each choice. Check which changes still need human review.
- **Compare external actors.** The CLI groups One File Per Actor conflicts by map. With the development UE 5.8 plugin, run `level-analyze` on a conflicted actor to compare changes without writing to the map or staging files. [CLI instructions](unreal/CLI_AGENT.md#harici-aktörleri-karşılaştırma) · [Level analysis tests](unreal/lab/level09.md)

These changes are experimental and are not included in the v0.2.1 downloads.

## What's new in [v0.2.1](https://github.com/OsmYlmztrk/GitO/releases/tag/v0.2.1)

### Switch GitHub accounts per repository

Open **GitHub** in the toolbar to see your commit author, the selected HTTPS login and the accounts saved by Git Credential Manager. Test read access before choosing an account for the repository. Your commit author and global Git settings stay unchanged.

- GitO checks both `Git` and `git` credential namespaces on Windows. If a login appears in both, your configured namespace takes priority. Custom namespaces stay isolated.
- GitHub HTTPS Fetch, Pull and Push use saved credentials. If a login is missing, use **GitHub** to sign in through the browser or with a device code. Background LFS checks stay silent.
- GitO reports a failed manual fetch without marking it as successful.

## Work with Unreal assets

| Task | Where to start |
| --- | --- |
| Spot overlapping edits | **Conflict Radar** highlights files you are editing that also changed on recently active remote branches. |
| Coordinate binary assets | Use the file context menu to lock or unlock assets on a Git LFS server that supports locking. |
| Resolve a conflict | In **Local Changes**, select a conflicted `.uasset` and choose **Merge in Unreal**. Review conflicting changes against the base and both branches. |
| Inspect a merge session | Open **More → AI Merge** to follow CLI activity, or **More → UE Backups** to review saved copies. |

The **experimental UE 5.8 plugin** supports selected changes in Blueprints, Data Assets, Data Tables and Material Instances. GitO checks the result before staging. Unsupported changes stop the merge. Test project-specific dependencies in a separate checkout first.

Level files (`.umap`), One File Per Actor merges and Unreal's native four-file merge are disabled in this release. See the [supported asset changes](docs/unreal-guide.md#which-assets-merge-change-by-change) and [merge test results](unreal/lab/RESULTS.md).

## Use GitO from an AI agent or script

The Windows package includes `gito-cli.exe`. It works with the desktop app open or closed. From the folder containing the executable, inspect a trusted repository in PowerShell.

```powershell
.\gito-cli.exe capabilities --json
.\gito-cli.exe conflicts --repo "D:\Projects\MyGame" --json
```

For Blueprints, an agent can analyze a conflict, preview decisions and validate the candidate. Staging requires a preview session, the approved SHA-256 hash and an explicit `--stage` flag. The CLI leaves commits and pushes to you.

[CLI examples and recovery (Türkçe)](unreal/CLI_AGENT.md) · [AI Merge roadmap (Türkçe)](unreal/AI_MERGE.md)

## Install and update

1. Install [Git for Windows](https://git-scm.com/download/win) 2.25.1 or newer on Windows 10 or 11 x64. For LFS projects, run `git lfs install`. GitHub account management uses Git Credential Manager.
2. Run [GitO-win-Setup.exe](https://github.com/OsmYlmztrk/GitO/releases/latest/download/GitO-win-Setup.exe). It installs for the current user without administrator privileges. The installer is unsigned, so Windows may show a warning.
3. For asset merging, install Unreal Engine 5.8 through the Epic Games Launcher. GitO loads the bundled plugin during a merge. You can leave your project's Plugins folder unchanged.

| Installation | Update behavior |
| --- | --- |
| Setup, v0.2.0 or newer | With startup checks enabled, GitO checks once a day at launch, downloads updates in the background and applies them on the next launch. |
| Setup, v0.0.1 or v0.1.0 | Approve the upgrade once to enable the newer update flow. |
| [Portable ZIP](https://github.com/OsmYlmztrk/GitO/releases/latest/download/GitO-win-Portable.zip) | Download and extract each new version manually. |

## Build from source

Install the .NET 10 SDK and run these commands from the repository root.

```powershell
git submodule update --init --recursive
dotnet build src/SourceGit.csproj -c Debug
dotnet build cli/GitO.Cli.csproj -c Debug
```

To rebuild the Unreal plugin separately, run `.\unreal\build-plugin.ps1 -EngineVersion 5.8`.

## Credits and license

GitO is based on [SourceGit](https://github.com/sourcegit-scm/sourcegit). Thanks to its authors and contributors for the Git client that powers GitO. GitO is an independent project and is not affiliated with or endorsed by SourceGit.

Osman Yılmaztürk directs, reviews and tests GitO. Development used Claude Code and OpenAI Codex. The app icon was generated with ChatGPT.

[MIT license](LICENSE) · [Third-party notices](THIRD-PARTY-LICENSES.md)

Unreal Engine is a trademark of Epic Games, Inc. The plugin calls engine APIs and contains no engine source. You need your own Unreal Engine license to use it.
