# GitO for Unreal Engine: setup and use

This guide is for people who use GitO on Unreal Engine projects. It covers what to install, how to set up the project repository, and how to resolve conflicted assets.

**Short version:** install Unreal Engine 5.8 from the Epic Games Launcher, install Git and Git LFS, install GitO. There is nothing to install inside Unreal and nothing to add to your project: GitO brings its merge plugin and starts Unreal with it only while it merges.

## 1. What GitO does for Unreal

| Feature | What it does | Needs |
|---|---|---|
| **Merge in Unreal** | Three-way merge of a conflicted `.uasset`, change by change: Unreal combines both branches in the background, and a merge window opens only when the same thing was changed on both sides. | UE 5.8 (Launcher) |
| **Compare in Unreal** | Opens Unreal's diff with Ours on the left and Theirs on the right. | Any UE version GitO can find |
| **LFS locks** | Lock and unlock files from the file context menu; see all locks in the **LFS Locks** window. | Git LFS, a server with LFS locking |
| **Conflict Radar** | Warns when a file you are changing is also being changed on another branch. | — |

### Which assets merge change by change
| Asset | Supported changes | Unsupported changes that block staging |
| Asset | Merged change by change | Listed for you to decide (can't be taken from theirs yet) |
|---|---|---|
| **Blueprint** (also Widget and Anim Blueprints) | nodes, wires, pin values, node settings, member variables, function graphs (add, remove, rename), Class Defaults, Class Settings, properties of components that exist on both sides, widget and slot settings, widgets added to an existing panel | parent class, interfaces, event graphs and state machines added or removed, components added/removed/moved, widgets removed or moved, widget animations |
| **Data Asset** | every editable property; struct fields and array elements one by one (an array where an element was inserted, removed or moved before the end is one value) | asset class change, instanced objects |
| **Data Table** | rows added or removed, every row field | row struct change |
| **Material Instance** | parameter values, static switches, parent, base property overrides | material layers, static component masks |

If the plugin reports an unsupported change, GitO stops before staging. Inspect the report and the backup in **More → UE Backups** before resolving the file manually.

Timelines, inherited component overrides and function local variables also have limitations. See [One File Per Actor](#levels-one-file-per-actor) for ways to reduce level conflicts.

## 2. Install

1. **Git for Windows** 2.25.1 or later: https://git-scm.com/download/win. Git LFS comes with it. Run `git lfs install` once in a terminal.
2. **Unreal Engine 5.8** from the Epic Games Launcher, in its default place or any folder: GitO finds it through the Launcher's install list. You need your own Epic license; GitO doesn't include any part of the engine.
3. **GitO**: run `GitO-win-Setup.exe` from the [latest release](https://github.com/OsmYlmztrk/GitO/releases/latest). It installs for your user (no admin rights) and updates itself.

That's all. Nothing goes into the engine folder or into your project.

### Where the merge plugin lives

The Windows release loads GitBlueprintMerge from the following folder next to GitO.exe.

```
UnrealPlugins\5.8\GitBlueprintMerge\
```

- Unreal loads it from there only while GitO merges (`-PLUGIN=... -EnablePlugins=GitBlueprintMerge`). When you open your project normally, the plugin isn't loaded.
- Your `.uproject` and `Plugins` folder are never changed, so teammates who don't use GitO see no difference.
- If files are missing, repair the installation or extract a fresh copy of the portable release.
- Avoid a second copy in your project or engine. Use **Show** to locate duplicates and check with your team before moving any project files.

### Engine versions

| Your project uses | Merge in Unreal | Compare in Unreal |
|---|---|---|
| UE 5.8 from the Launcher | ✅ | ✅ |
| Another Launcher version (5.7, 5.9, ...) | Unavailable | ✅ |
| A source-built engine (`EngineAssociation` is a `{GUID}`) | Unavailable | ✅ if the build is registered (it registers itself when you run `Setup.bat` / `GenerateProjectFiles.bat`) |

GitO reads the engine version from the `EngineAssociation` field of the `.uproject`. It finds the project by walking up from the conflicted asset's folder, so the `.uproject` can sit anywhere above `Content`.

## 3. Set up the project repository

GitO works with any Git repository. For Unreal projects these settings avoid most problems; set them once, at the start, and commit them.

### `.gitattributes`: store assets in Git LFS and make them lockable

```gitattributes
# Unreal binary assets: LFS, and lockable so two people don't edit the same asset
*.uasset filter=lfs diff=lfs merge=lfs -text lockable
*.umap   filter=lfs diff=lfs merge=lfs -text lockable

# Other large binaries
*.fbx  filter=lfs diff=lfs merge=lfs -text
*.png  filter=lfs diff=lfs merge=lfs -text
*.wav  filter=lfs diff=lfs merge=lfs -text
*.psd  filter=lfs diff=lfs merge=lfs -text
```

- `lockable` turns on LFS locking for these files. GitO's lock commands only work for lockable files.
- Lockable files are read-only on disk until you lock them. Unreal then asks to "make writable" when you save; lock the asset in GitO first (right-click the file → **LFS** → **Lock**) so others see you are working on it.
- Your Git server must support LFS locking (GitHub, GitLab, Gitea and Azure DevOps do).

### `.gitignore`: keep generated folders out

```gitignore
Binaries/
Intermediate/
Saved/
DerivedDataCache/
.vs/
*.sln
Plugins/*/Binaries/
Plugins/*/Intermediate/
```

### Levels: One File Per Actor

GitO 0.2.1 disables level merges, including external actor and external object files. Unreal's native four-file merge is disabled too.

One File Per Actor stores actors separately under `Content/__ExternalActors__/`. It can reduce conflicts when teammates edit different actors. Coordinate conversion across branches before enabling it.

**Enable One File Per Actor in Unreal**
1. Make sure nobody else has unpushed changes to this level (ask your team, or lock the `.umap`). Converting rewrites the level, so changes made elsewhere to the old one-file version can't be merged into it afterwards.
2. Open the level in Unreal and save it.
3. **Window → World Settings**, category **World**: tick **Use External Actors**.
4. Answer **Yes** to "Do you want to convert all actors to External packaging as well?".
5. **File → Save All**. Commit the `.umap` together with the new `__ExternalActors__` folder (and `__ExternalObjects__`, which holds the actor folders) and push. Everyone pulls before editing the level again.

**New levels:** the **Open World** and **Empty Open World** templates (File → New Level) use World Partition, which always uses One File Per Actor; the checkbox is greyed out there. For other levels, turn it on as above right after the first save.

### Unreal's own source control setting

GitO doesn't need Unreal's built-in Source Control (Git) integration. You can leave it off. If you turn it on, use the same repository; it doesn't affect GitO's merge.

## 4. Resolve a conflicted asset

A conflict happens when you merge, rebase, cherry-pick or pull and both branches changed the same `.uasset`.

**Before you start: save your work in Unreal and close the editor** (at least close the asset). GitO writes the merged file over the one in your project; an editor that still has the old asset open can overwrite the result when it saves.

1. In GitO, open the conflicted file in **Local Changes**. The conflict panel shows an **Unreal Editor** card with the asset's project and engine.
2. Optional: **Compare in Unreal** opens Unreal's diff with Ours (your branch) on the left and Theirs (the incoming branch) on the right.
3. Press **Merge in Unreal**. A step list shows what is happening:
   1. GitO extracts the Base, Ours and Theirs versions of the asset (LFS files are downloaded if needed).
   2. Unreal merges them in the background, without a window. This takes as long as starting the editor once.
   3. **No conflicts:** the merged asset is saved into your project and staged. Done.
   4. **Conflicting supported edits** open the plugin's merge window. Choose the changes to keep and press **Merge**. GitO validates the result before staging it.
4. Check the asset in Unreal, then commit (or continue the rebase) in GitO.

If the plugin cannot read the asset or reports unsupported changes, the merge stops. Review the report before choosing how to proceed.

### The merge window

- **Left panel:** one card per conflict, with **Keep ours**, **Take theirs** and, where it makes sense (nodes inserted into the same wire), **Take both**. Below the cards, the list of changes that were merged automatically.
- **Columns:** Ours, Result and Theirs, plus Base when you turn it on. Four layouts: Top, Side, Classic and Result.
- **Result is editable:** move nodes, draw wires, change pin values and details; copy nodes from Ours, Base or Theirs into Result with **Copy selected to result** or by dragging them in.
- **Keyboard:** Ctrl+C in any graph; Ctrl+V, Delete, Ctrl+Z and Ctrl+Y in the Result graph. Everything else is done with buttons.
- **Edits must be confirmed:** after editing Result by hand, press **Confirm my edits** (it compiles the Blueprint). **Undo last edit** and **Revert all edits** are next to it. Choosing a different option on a card rebuilds Result, so GitO asks before it drops your hand edits.
- **Merge** saves the result and closes Unreal. Closing the window without merging leaves the file conflicted, so you can try again.

## 5. Troubleshooting

| Problem | What to do |
|---|---|
| No **Unreal Editor** card on a `.uasset` conflict | GitO didn't find a `.uproject` above the asset's folder. Check the asset is inside the project folder. |
| "Unreal Editor for this project's engine version was not found." | Check the `EngineAssociation` in the `.uproject` matches an installed engine (`5.8` for a Launcher install). For a source build, run `Setup.bat` once so it registers. |
| **Merge in Unreal** is unavailable | Check the engine version and asset type. Level merging and native four-file merging are disabled. |
| Plugin folder missing | Check the UnrealPlugins folder next to GitO.exe. Reinstall GitO or extract a fresh portable copy. |
| Duplicate plugin warning | Use **Show** to find the second copy. Close Unreal and check whether the project depends on it before making changes. |
| "Unreal stopped before GitO's merge plugin started" | Unreal couldn't load the project or a plugin. Open the project in Unreal once to see the error; the message names the log and its last error. |
| "cannot be saved as it has only been partially loaded" | The asset is open in another Unreal editor. Close the editor and run the merge again. |
| "calls the function ..., which this editor build doesn't have" | The other branch added or changed C++ that your editor isn't built with yet. Build the project's C++ (the merged source is already in your working copy), then run **Merge in Unreal** again. |
| Unreal closed before the merge finished | Read the log at `%TEMP%\MyGitGUI\Unreal\last-merge.log`. Project errors unrelated to the asset can appear there too; the merge result is what counts. |
| The first merge is slow | Unreal compiles shaders and loads the project the first time, like a normal editor start. |
| Windows SmartScreen warns about the setup | The installer is unsigned. Verify the download against the digest on the [release page](https://github.com/OsmYlmztrk/GitO/releases/latest). |
