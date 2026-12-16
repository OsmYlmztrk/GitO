# Unreal asset merge — reference for agents

Three-way merge of conflicted Unreal `.uasset` files, change by change, instead of Unreal's built-in "keep one side" merge. Two parts:
- **Plugin:** `unreal/GitBlueprintMerge` — C++, UE 5.8 editor plugin, MIT.
- **GUI integration:** in MyGitGUI under `src/` — C#, Avalonia.

Read this before touching either side. Status as of 2026-10-04, branch `mygitgui`.

## Hard rules
- **License:** never copy Unreal Engine source into the repo (EULA); only call engine APIs. `KennethBuijssen/MergeAssist` has no license, so don't reuse it. `SeanAblur/BPMerge` is MIT: ideas are fine, keep its notice if code is copied.
- **No GUI automation:** don't click in MyGitGUI or Unreal windows to test. Verify the plugin with commandlets (see Testing). For UI changes, build and give the user a short checklist.
- **Build from an ASCII path:** the repo lives under `OneDrive\Masaüstü`, and UBT breaks on that path. Always build with `unreal/build-plugin.ps1`, which copies to `%LOCALAPPDATA%\Temp\gbm-<ver>` first.
- **Read the report, not the exit code:** Unreal's exit code also counts unrelated project errors. `report.json` is the source of truth.
- **Merge window UI:** buttons only; keyboard shortcuts were removed on request. Only exception (requested 2026-10-10): graph editing shortcuts via `MakeGraphCommands` (Ctrl+C in any graph; Ctrl+V, Delete, Ctrl+Z, Ctrl+Y in Result; they act on the graph under the mouse: graph panels don't take keyboard focus on a left click, so `FNodeDragProcessor::HandleKeyDownEvent` routes them via `OnGraphKeyDown`, except while a text field has focus). Don't add others. User-visible plugin strings are English.

## Build and install
```
powershell -ExecutionPolicy Bypass -File unreal\build-plugin.ps1 -EngineVersion 5.8
```
- Installs to `%APPDATA%\MyGitGUI\UnrealPlugins\5.8\GitBlueprintMerge\`. The GUI finds it there via `UnrealEngine.FindMergePlugin`.
- Also refreshes `unreal/prebuilt/5.8/GitBlueprintMerge/` (binaries, `.uplugin`, `LICENSE`; no Source/pdb). **Commit it after every plugin change:** GitO ships this copy (csproj `UnrealPlugins\**`), and `Models/UnrealPluginInstaller.cs` copies it to the path above on startup (and again when a conflict panel needs it) unless the installed DLL is newer. The conflict panel warns about hand-installed copies in the project's or engine's `Plugins` (`FindExtraCopies`), and `UnrealEngine.DescribeEarlyExit` turns a run where Unreal stopped before the plugin logged anything into an error with the log's last error, instead of falling back to Unreal's window. GitHub runners have no Unreal, so a release can only ship what is committed here.
- The prebuilt DLL carries the engine `BuildId` (`UnrealEditor.modules`); it works on Launcher installs of 5.8. Other engine versions or source builds need their own build.
- Engine: `C:\Program Files\Epic Games\UE_5.8`.
- To check a build, grep the output for `error|GitBlueprintMerge\\Source.*warning|Result:`. Engine headers emit many unrelated C4996 warnings.
- GUI build: `dotnet build src/SourceGit.csproj -c Debug`.

## End-to-end flow
1. The user clicks **Merge in Unreal** on a conflicted `.uasset`. This calls `ViewModels/Conflict.cs`, which opens the `ViewModels/UnrealMerge.cs` popup (steps, timer, Terminate).
2. `Commands/CheckoutConflictStages` writes Base/Ours/Theirs to a temp dir (`git checkout-index --stage=all --temp`; LFS is smudged).
3. `UnrealEditor-Cmd.exe <uproject> -run=GitBlueprintMerge ... -Report= -Output=` runs headless. If there are no conflicts and nothing unsupported, it writes `Merged.uasset`.
4. If there are conflicts, it runs `UnrealEditor.exe <uproject> -GitBlueprintMergeUI ...`. This hides the main frame and shows the Slate merge window; closing it writes the report and quits the editor.
5. The GUI copies `Merged` over the working file, stages it, sends a notification and calls `App.RequestAttention()`.
6. Fallback: no report means the plugin can't read the asset (e.g. an unsupported type). The GUI then opens Unreal's own merge window (`-diff theirs ours base result`).

## Supported asset kinds
`AssetMerge.cpp: GetAssetKind`. Anything else is rejected by `LoadRevision`, which triggers the fallback above.

| Kind | Merged per change | Reported as unsupported (user may "leave out" = keep ours) |
|---|---|---|
| Blueprint (`UBlueprint`, so WBP/ABP pass too) | nodes, links, pin defaults, node details-panel settings (`node/X/prop/`, incl. AnimGraph nodes and state transitions), WBP widget and slot settings (`inner/<widget>/<prop>`, `inner/<widget>/Slot.<prop>`), widgets theirs added into a panel ours has (`WidgetParents`; apply copies widget + slot settings, `InsertChildAt` at theirs' index, copies the designer guid), member variables, function graphs (add/remove/rename), CDO properties, Class Settings (`bp/`, editable ones), properties of components present on both sides | parent class, interfaces, non-function graphs (add/remove; ABP state machines/states), component add/remove/move, node moved to another graph, WBP/ABP own data (`bp/` non-editable: `WidgetTree`, `Animations`, `Bindings`, ...), under `inner/`: removed/moved/replaced widgets, widget props that are instanced, delegates or the `Slot` link, and every non-widget object (widget animations, inherited component overrides), instanced node subobjects (`node/X/prop/Binding.*`) |
| Data Asset (`UDataAsset`) | every `CPF_Edit` property; plain structs split into fields; arrays split into elements (`item/`), struct elements into fields | asset class change, instanced subobjects, properties holding instanced objects |
| Data Table | row add/remove, every row field | row struct change |
| Material Instance (`UMaterialInstanceConstant`) | parameter overrides (all `*ParameterValues` arrays), static switches, `Parent`, other editable props incl. `BasePropertyOverrides` fields | material layers, static component masks (`staticother`) |

- **Containers are one value each:** maps, sets and arrays compare as a whole, with two exceptions. MI parameter arrays are keyed by `ParameterInfo`. Data asset arrays (top level or inside plain structs, not inside an element) are split by index (2026-10-16, user request: "I edited element 3, they edited 5"):
  - Facts `item/<path>[<n>]` (entity: `SplitElementValue` for split struct elements, else the element text) and `item/<path>[<n>]/<field>`. Fields of the same element merge one by one, like plain structs; arrays inside an element stay one value.
  - Index n is only the same element on every side if nothing moved. `FindWholeArrays` (after the 3 snapshots, in `FMergeSession::Load`) keeps an array whole (`JoinArrays` puts `prop/<path>` back from `FSnapshot::Arrays`) when a side's longest common subsequence with base has more matches than same-index matches (insert/remove/move before the end), or both sides changed the length to different ends. So per-element merge covers in-place edits plus elements one side added or removed at the end. The preview snapshot is joined the same way (`FMergeSession::Snapshot`).
  - Apply (`ApplyDataAsset`): theirs' removed elements from the back, added ones appended, then values; `FindValue` reads `[n]` on an `FArrayProperty` as its element.
- **No silent drops for WBP/ABP (2026-10-04):** the widget tree, widget animations and other objects the Blueprint owns are snapshotted as `inner/` facts (all `Unmergeable`), so theirs' changes there are listed for the user. Left out of the snapshot on purpose: `WidgetVariableNameToGuidMap` (follows the tree), non-editable `AssetRegistrySearchable` props (compiler output), `AnimBlueprintExtension*` objects (compiler made), view state (`bExpandedInDesigner`, MovieScene `EditorData`).
- **Panel slots fold into their widget:** a `PanelSlot`'s properties are keyed `inner/<widget path>/Slot.<prop>`; the panel's `Slots` list and the slot's `Content`/`Parent` are skipped. Adding a widget is one listed change. Values show inner object references by name (`ShortObjectNames`).
- **Math Expression nodes are one node (2026-10-16):** `UK2Node_MathExpression` rebuilds its inner graph from `Expression` with new node guids on every rebuild, so the same expression on both sides looked like two different graphs (false conflicts, links that couldn't be found). `TakeSnapshot` skips graphs whose outer is a Math Expression node; the node's `node/X/prop/Expression` fact is compared instead, and apply sends `PostEditChangeProperty(Expression)` after copying it (the node rebuilds its graph on that; `RebuildExpression` is private).
- **Theirs' nodes need the merged C++:** the editor runs the project's current binaries. A function call theirs uses that those binaries lack (C++ added on theirs' branch, not compiled yet) can't be pasted (`CanPasteHere`), so apply reports it in words (`CopyProblem`: "compile the project's C++ with the merged source") and skips the then-unfindable connections of that node. A connection to a pin that ours' node lacks (a changed C++ signature, an exposed-on-spawn variable of another asset) is reported the same way, by node title and pin name.
- **Still not compared (silent):** timeline templates and curves (`Blueprint->Timelines`, outer is the generated class), contents of inherited component override templates, function local variables and other non-editable `UK2Node_FunctionEntry` data unless the entry node is replaced.

## Level merge (One File Per Actor levels)
Decided with the user (2026-10-14): scene merges are done **by the user in Unreal, never automatically**; GitO only asks for it. Levels that keep all actors in one `.umap` aren't merged (GitO suggests turning on One File Per Actor).

1. GitO: a conflicted actor file (`Change.UnrealActor`) shows a "Level <name>" card listing every conflicted actor of that level; no Take Ours / Take Theirs. **Resolve level in Unreal** runs `ViewModels/UnrealLevelMerge.cs`.
2. GitO extracts Base/Ours/Theirs of each actor (`CheckoutConflictStages`), writes ours into the working copy of both-modified actors (`git checkout --ours`, stays conflicted), writes a manifest (`Models/UnrealLevelMergeReport.cs`: `UnrealLevelMergeManifest`) and starts `UnrealEditor.exe <project> <level package> -GitLevelMergeUI -Manifest= -Report= -PLUGIN= -EnablePlugins=GitBlueprintMerge`.
3. Plugin (`GitBlueprintMergeModule.cpp` → `FLevelMergeSession` in `LevelMerge.*`): opens the level if needed, loads base/ours/theirs of each actor side by side (transient world per revision + `FLinkerInstancingContext` mapping the level package), compares editable actor and component properties as full text, and loads the live actors (`FLoaderAdapterActorList` for World Partition).
4. `SGitLevelMergeWindow` (user requests 2026-10-15: categories, choose-all, "neither", warnings):
   - Left: actors in two sections, "changed on both sides" and "deleted on one side" (header rows aren't selectable).
   - Right: changed properties grouped by the property's top `Category` metadata, then component. Columns Property (component below) | Change (`ELevelChangeKind`: Both changed red, Ours / Theirs changed, Same on both) | Base | Ours | Theirs | In level (live value, re-read every frame) | Use.
   - Choices: `ELevelChoice` Ours / Theirs / Level ("Neither": keeps whatever the live actor has, so the user can set it in Details). Ours/Theirs are applied to the live actor at once (`ImportText` + `PostEditChangeProperty`) and the resulting live text is kept in `Applied`; a later different live value = edited by hand (amber + warning icon, counted in the footer).
   - Choose-all toggles (`ChooseAll` / `IsAllChosen`) on each category header, the actor header ("This actor") and the top ("Whole level"). Keep / delete decisions take Ours/Theirs only; Neither leaves them.
   - Deleted on one side: Keep/Delete (a deleted actor is only hidden), a warning when Delete is chosen, and the properties the other side changed since base (`KeptSideChanges`, read-only).
   - Merge is enabled when everything is decided; it shows a summary dialog first (saved / deleted actors, Neither values, hand edits, other dirty packages from `FEditorFileUtils::GetDirty*Packages`), then saves kept actors (`UEditorLoadingAndSavingUtils::SavePackages`), writes the report (`written`, per actor `saved` / `unchanged` / `deleted`) and quits.
   - Cancel, the window's X (`SetRequestDestroyWindowOverride`) and closing the editor (`IMainFrameModule::RegisterCanCloseEditor`) ask first when choices were made; then dirty flags are cleared and the report says not written.
5. GitO stages saved/unchanged actors and `git rm`s deleted ones. It refuses to start while an `UnrealEditor` process runs (that editor would hold the old actors). "Not merged" outcomes are orange warnings (`Repository.SendWarning`, `Notification.IsWarning`), not green notices.

## Plugin architecture
Pipeline: **load 3 revisions → snapshot each into facts → plan (3-way per fact + grouping) → resolve choices → apply theirs onto a fresh copy of ours → compile/save → report**.

### Facts
`FSnapshot::Facts` is a `TMap<key, value>`. Keys use GUIDs/names that are stable across revisions:

```
parent | interface/<path> | graph/<guid>=name|kind | node/<guid>=class|graph, node/<guid>/{title,pos,comment,enabled}
pin/<node>:<in|out>:<pin> | link/<srcpin>|<dstpin> | var/<guid>=name|type|category|flags, var/<guid>/default
cdo/<prop> | component/<guid>=name|class|parent, component/<guid>/prop/<name>
node/<guid>/prop/<prop>[.<field>] | bp/<prop> | inner/<path>=class, inner/<path>/<prop>
class | prop/<A.B[1]> | item/<A[n]>, item/<A[n]>/<field> | rowstruct | row/<escaped row>, row/<row>/<field.path>
param/<ArrayProp>/<Name[@LayerN|@BlendN]> | switch/<Name...> | staticother | subobject/<path>
```

Other `FSnapshot` members:
- `Labels`: readable names, keyed by GUID (BP) or by fact key (data assets).
- `SingleLinkPins`, `LinkedInputPins`, `NodeVariables`: helpers for grouping.
- `Unmergeable`: compared but cannot be taken from theirs, so `IsUnsupported` returns true for them.

**Entities vs details:** `node/`, `var/`, `component/`, `row/` and `inner/` are entities. Keys under them (`node/X/pos`, `row/R/Field`) are owned by them (`OwnersOf`, `IsEntityKey`). When an entity is added or removed as a whole, its details are marked `bPartOfWhole` and skipped by apply and counters.

### Files
| File | Key symbols | Role |
|---|---|---|
| `BlueprintSnapshot.h/.cpp` | `TakeSnapshot(UBlueprint*)` | BP → facts |
| | `PlanMerge` → `FMergePlan{Decisions, NumGroups,...}`, `FDecision{Key, Resolution, Base/Ours/Theirs, Group, bPartOfWhole}` | 3-way rule per fact, then conflict grouping: removed-vs-edited entity, removed variable still used, same-name variables, removed graph still edited, single-link pin contested, nodes inserted into a contested link |
| | `ResolveConflicts`, `FinalizePlan` | apply group choices, recompute `bPartOfWhole` and counters |
| | `FindInsertions`, `TakeBoth` | "take both": chain both sides' nodes inserted into the same exec link |
| | `IsUnsupported`, `FindUnsupported`, `LeaveOutUnsupported` | what can't be taken from theirs yet |
| | `Describe`, `SummarizeGroup`, `DescribeSubject`, `DescribeValue`, `FNamer` | human-readable texts for the report and the window |
| `BlueprintMergeApply.h/.cpp` | `ApplyTheirs(plan, ours, theirs, problems)` | BP apply: variables → remove/replace nodes → function graphs → copy nodes (`FEdGraphUtilities` export/import, GUIDs kept) → node/pin edits → links → component props → compile → CDO props (after compile). Returns false with problems instead of saving a broken BP |
| `AssetMerge.h/.cpp` | `EAssetKind`, `GetAssetKind`, `AssetKindName` | asset kind dispatch |
| | `FindWholeArrays`, `JoinArrays`, `ApplyDataAsset` | per-element array merge, see "Containers" above |
| | `TakeDataSnapshot`, `TakeAssetSnapshot` | DA/DT/MI → facts; `TakeAssetSnapshot` picks BP or data |
| | `ApplyTheirsToData` | DA/DT/MI apply via text export → retarget → import. DT rows via `FDataTableEditorUtils`. MI: `SetParentEditorOnly`, edits param arrays directly, then `UpdateStaticPermutation(set)` + `PostEditChange` |
| | helpers `AddValues`, `FindValue`, `SplittableStruct`, `ParameterId` | property path walking (`A.B[1].C`), struct splitting (all fields `CPF_Edit`, no native text import/export), MI parameter keys |
| `MergeSession.h/.cpp` | `FMergeSession` | owns Base/Ours/Theirs `FRevision`s, snapshots, plan, preview, merge, report. Shared by the commandlet and the window |
| | `Load`, `UpdatePreview(choices)`, `Merge(choices, out, pkg, leaveOut)`, `MergeEdited` (saves the hand-edited preview), `CheckEditedPreview`, `RefreshPreviewSnapshot`, `WriteReport`, `Apply` (private: BP vs data) | |
| | `FRevision{TempFile, Package, Asset, Blueprint}`, `LoadRevision`, `RenameRevision`, `SaveRevision`, `ReleaseRevision` | revisions are copied to `Saved/Diff/GBM_<label>_<guid>.uasset` and loaded side by side. Results are renamed to the real package name before saving |
| `GitBlueprintMergeCommandlet.*` | `UGitBlueprintMergeCommandlet` | `-run=GitBlueprintMerge` |
| `SGitBlueprintMergeWindow.*` | `SGitBlueprintMergeWindow` | Slate window, described below |
| `GitBlueprintMergeModule.cpp` | `FGitBlueprintMergeModule` | `-GitBlueprintMergeUI` startup: hide the main frame, open the window, write the report on close, `QUIT_EDITOR` |
| `GitBlueprintMergeTestCaseCommandlet.*` | `UGitBlueprintMergeTestCaseCommandlet` | test fixtures and dump, see Testing |

Merge window (`SGitBlueprintMergeWindow`):
- **Left panel:** conflict cards (Keep ours / Take theirs / Take both) above a "Merged automatically" list. Both are always visible, with no tabs.
- **Columns:** Ours / (Base, toggled) / Result / Theirs. 4 layouts: Top, Side, Classic, Result.
- **Column content:** BP shows a read-only `SGraphEditor` focused on the change's nodes. Other assets show a value panel plus a read-only details view with the property highlighted.
- **Absent values:** shown via `AbsentText`, e.g. "Removed in ours (was in Base)" vs "Not in this version".
- **Result column:** the live preview (`FMergeSession::UpdatePreview`). It is **editable by hand** (2026-10-09):
  - BP: the graph is an editable `SGraphEditor` (move, wire, pin values); the details of the nodes selected in it sit below it. Nodes can be **dragged** from Ours/Base/Theirs into Result: those graphs are read-only and capture the mouse, so `FNodeDragProcessor` (a Slate input preprocessor, never consumes events) feeds `OnDragMouseDown/Move/Up`; a press on an `SGraphNode*` widget starts it, release over the result graph copies the selection at the drop point (`CopyNodes(..., DropAt)`). Header buttons: **Copy selected to result** on Ours/Base/Theirs (`CopyNodes` in `BlueprintMergeApply`, retargeted, new GUID if the node already exists) and **Delete selected** on Result.
  - Node menu (pin dropped on empty space, right click): `OnCreateResultActionMenu` fills an `SGraphActionMenu` via `FBlueprintActionMenuUtils::MakeContextMenu` (public Kismet API, no `FBlueprintEditor` needed) and keeps only `FBlueprintActionMenuItem` (node spawners); promote-to-variable and other Blueprint-changing actions are left out on purpose. The chosen action runs in a transaction, so undo/confirm cover it.
  - Details views (CDO, variables, components, `bp/` Class Settings, `inner/` widgets and slots, DA/MI asset, DT row as an `IStructureDetailsView`) are editable in the Result column only.
  - Every edit is a transaction in `GEditor->Trans`; `NumEdits()` = queue length − undo count. The buffer is reset (`ResetTransaction`) whenever the preview is rebuilt. DT rows are plain memory to the details view, so the window is the `FNotifyHook` and wraps each row edit in a transaction with `DataTable->Modify()`.
  - Edits bar: **Confirm my edits** (`CheckEditedPreview`: compile + new snapshot), **Undo last edit** (`UndoTransaction`), **Revert all edits** (asks once more, then rebuilds the preview). Any new edit or undo clears the confirmation (`OnTransactionStateChanged`). Merge stays off until edits are confirmed.
  - A new choice while edits exist asks first ("Drop my edits and apply the choice" / "Keep my edits"), because choices rebuild the preview.
  - Merge with edits calls `FMergeSession::MergeEdited`: renames the preview to the real package, compiles, saves it as is; the report gets `editedByHand: true`. Known limit: soft references to the asset's own package inside copied values keep the temp name (the normal merge renames before applying, the preview can't).

### Temp-package names (important when editing snapshot/apply)
The three revisions load under different temp package names:
- Snapshots normalize values with `FNormalizer`, which replaces the own package name with `<self>`.
- Apply rewrites theirs' references with `FRetarget` (theirs package → ours package).

Any new value copy must go through text export + `Retarget`, or references will point into theirs' temp package.

### Commandlet CLI
```
UnrealEditor-Cmd.exe <uproject> -run=GitBlueprintMerge -PLUGIN=<...>\GitBlueprintMerge.uplugin -EnablePlugins=GitBlueprintMerge
  -Base=<f> -Ours=<f> -Theirs=<f> -Report=<json> [-Output=<f> -PackageName=/Game/...]
  [-Prefer=ours|theirs | -Choices=<json {"0":"theirs","1":"both"}>] [-LeaveOutUnsupported]
  -unattended -nullrhi -nosplash -nopause -abslog=<log>
UnrealEditor.exe <uproject> -GitBlueprintMergeUI <same> -OursLabel= -TheirsLabel= -nopause
```

### Report (`report.json`, mirrored by `src/Models/BlueprintMergeReport.cs`)
- `asset`, `kind`, `canAutoMerge`, `written`, `editedByHand`
- `summary{ours,theirs,both,conflicts,resolved}`
- `conflicts[{group,text,ours,theirs,details[]}]`
- `changes[{key,resolution,text,base,ours,theirs,group,reason}]`
- `unsupported[]`, `leftOut[]`, `problems[]`

## GUI side (C#)
| File | Symbol | Role |
|---|---|---|
| `src/Models/UnrealEngine.cs` | `UnrealEngine` | `IsAssetFile`, `FindProject` (walks up to the `.uproject`), `FindEditor` (EngineAssociation → launcher manifest / registry / source-build GUID), `FindMergePlugin`, `GetPackageName` (`Content/A/B.uasset` → `/Game/A/B`, plugin content → `/<Plugin>/...`) |
| `src/Models/BlueprintMergeReport.cs` | `BlueprintMergeReport`, `...Summary`, `...Conflict`, `...Change` | report DTOs; JSON source-gen entry in `src/App.JsonCodeGen.cs` |
| `src/Commands/CheckoutConflictStages.cs` | `CheckoutConflictStages` | stage files of a conflicted path; null for missing stages |
| `src/Commands/QueryConflictFileState.cs` | `IsConflictedLFSPointer` | an LFS pointer with conflict markers counts as a binary conflict |
| `src/ViewModels/UnrealMerge.cs` | `UnrealMerge : Popup`, `Mode{Auto, Resolve, UnrealWindow}`, `UnrealMergeStep`, `UnrealMergeTarget`, `UnrealMergeOutcome` | the step-by-step popup; `RunPluginAsync` builds the command lines; `StageAsync` writes and stages the result |
| `src/ViewModels/Conflict.cs` | `IsUnrealAsset`, `HasMergePlugin`, `CanMergeInUnreal`, `CompareInUnrealAsync`, `MergeInUnrealAsync`, `ResolveInUnrealAsync`, `OpenUnrealMergeToolAsync`, `ShowUnrealOutcome` | Unreal card state and commands on the conflict panel |
| `src/Views/Conflict.axaml(.cs)` | — | "Unreal Editor" card: 3-step explanation, ⓘ flyout "What Merge in Unreal can combine", buttons, last-run status, change list. **Keep the flyout text in sync with the supported-kinds table above.** |
| `src/Views/UnrealMerge.axaml(.cs)` | — | popup view |
| `src/Models/UnrealLevel.cs` | `UnrealLevel` | One File Per Actor check of a level: `__ExternalActors__/<level path>` folder in the working copy (`UsesOneFilePerActor`) or in a commit (`UsesOneFilePerActorAsync`, `Commands/IsPathInRevision`). Feeds `Conflict.LevelNotice` (both sides one file / converted on one side only) and `WorkingCopy.LevelNoticePath` (Local Changes note, dismissed per level in `RepositoryUIStates.DismissedLevelNotices`). Levels are merged only when both sides use OFPA |
| `src/Models/UnrealActorInfo.cs` | `UnrealActorInfo` | Actor label and class of an OFPA actor file, read from its asset registry tags (`ActorLabel`, `ActorMetaDataClass`; key FString directly followed by the value FString, the name-table copy of the key is skipped). Source: working file, the local LFS object when the file is a pointer (conflict: first oid = ours), `git show HEAD:` for deletions. Cached by path/size/mtime or oid. `Fill` runs in `Repository.RefreshWorkingCopyChanges` and sets `Change.UnrealActor` (used by `ChangeCollectionView`, `ChangeTreeNode`, `Conflict.Actor`, the Local Changes filter) |
| `src/ViewModels/ConvertLevelToExternalActors.cs`, `src/Views/ConvertLevelToExternalActors.axaml` | `ConvertLevelToExternalActors : Popup` | "Turn it on..." on the Local Changes note: warnings, optional LFS lock, then the engine's own `-run=ConvertLevelsToExternalActors <package> -nosourcecontrol` (it clears read-only and saves the level + one package per actor). Refuses while any `UnrealEditor` process runs. Success = `Conversion took` in the log, errors = `LogConvertLevelsToExternalActorsCommandlet: Error:` lines (exit code is unreliable). Doesn't turn on actor folder objects, unlike the World Settings checkbox |
| `src/App.axaml.cs` | `App.RequestAttention()` | flash the taskbar and chime when the app is in the background |

## Testing (no GUI)
The test project is `C:\Users\osman\OneDrive\Belgeler\Unreal Projects\MergeLab\MergeLab.uproject` (git + LFS). Its log shows unrelated errors (`BP_Door` may contain conflict markers, GameFeatureData); ignore them.

```
-run=GitBlueprintMergeTestCase -DataFixtures -OutDir=<dir> [-Only=<Name>]
                                                                 -> DA_/DT_/MI_Fixture, DA_ArrayFixture, DA_ShiftFixture _{Base,Ours,Theirs}.uasset
                                                                    (package /Game/GBMFixtures/<Name>; -Only writes one of them)
-run=GitBlueprintMergeTestCase -BlueprintFixture -OutDir=<dir>   -> BP_Fixture_{Base,Ours,Theirs}.uasset
-run=GitBlueprintMergeTestCase -WidgetFixture -OutDir=<dir>      -> WBP_Fixture_* (theirs: Class Setting merged; title text + new button listed as unsupported)
-run=GitBlueprintMergeTestCase -AnimFixture -OutDir=<dir>        -> ABP_Fixture_* (template ABP; theirs: Slot node setting + Class Setting, all merge)
-run=GitBlueprintMergeTestCase -ActorLoadCheck -Level=/Game/<Map> -Base=<f> -Ours=<f> -Theirs=<f>
                                                                 -> loads 3 revisions of one OFPA actor side by side (transient world per revision +
                                                                    FLinkerInstancingContext level mapping), logs "DIFF key | base | ours | theirs"
-run=GitBlueprintMergeTestCase -LevelMergeCheck -Manifest=<json> [-Choose=ours|theirs|level -Report=<json>]
                                                                 -> level merge session without its window: logs "LEVEL actor/changes"
                                                                    ([category] component name kind presence | base | ours | theirs);
                                                                    with -Choose decides everything that way (ChooseAll) and saves (as Merge would)
-run=GitBlueprintMergeTestCase -Dump=<file>                      -> logs "FACT key = value" for every fact
-run=GitBlueprintMergeTestCase -CopyCheck -Ours=<bp> -Theirs=<bp> -> CopyNodes of theirs' function calls into ours, logs "COPY ..." (what the window's copy/drag does)
-run=GitBlueprintMergeTestCase -Base=<BP_Test> -OutDir= -PackageName=   (legacy BP_Test scenario)
```

Typical check:
1. Generate fixtures.
2. Run the merge with `-Prefer=theirs -Output=...`.
3. Grep the log for `LogGitBlueprintMerge`.
4. `-Dump` the output and compare the facts.

Fixture packages are `/Game/GBMFixtures/<Name>`. If MergeLab has that asset in a conflicted state (UU), the save fails with "cannot be saved as it has only been partially loaded": finish or abort the MergeLab merge first, or write only other fixtures with `-Only=`.

Output files: Windows paths ignore case, so `-Output=..._ours.uasset` overwrites the `_Ours.uasset` input. Use another name.

Each fixture has exactly one conflict group per area:
- BP: BeginPlay text, `Health` CDO, `Light` intensity, plus 16 clean changes.
- DA: `LoadFilter`.
- DA_ArrayFixture (`UPreviewMeshCollection.SkeletalMeshes`): AnimBlueprint of element 3; clean: different fields of element 0, element 1 (ours), 2 and a new 4 (theirs). In MergeLab as branches `array/base`, `array/ours`, `array/theirs` (`Content/GBMFixtures/DA_ArrayFixture.uasset`).
- DA_ShiftFixture (`UPrimaryAssetLabel.ExplicitAssets`): the whole array, because ours inserted an element at the front.
- DT: row C, which ours removed and theirs edited.
- MI: `Roughness`.

Git scenarios in MergeLab:
- `bp/base` → `bp/ours` and `bp/theirs`. All 4 fixtures; `git merge bp/theirs` on `bp/ours` gives 4 conflicts.
- `data/*`: DA/DT/MI only.
- `door/*`: older BP_Door scenario.

LFS: extract stages with `git show :N:path | git lfs smudge path`.

## Extending

### New asset kind
1. Add it to `EAssetKind` and `GetAssetKind`.
2. Snapshot it in `TakeDataSnapshot`: reuse `AddObjectProperties` / `AddValues`, and put not-yet-mergeable facts in `Unmergeable`.
3. Add a branch to `ApplyTheirsToData`.
4. If it introduces a new entity prefix, add it to `OwnersOf` / `IsEntityKey` in `BlueprintSnapshot.cpp`.
5. Add readable subjects in `FNamer::Subject`, or set `Labels[key]`.
6. Add a fixture to the test commandlet.
7. Update the GUI flyout and this doc.

### New BP capability (e.g. adding components)
1. Make `IsUnsupported` return false for it.
2. Implement it in `ApplyTheirs` in the right order: before compile for structure, after compile for CDO values.
3. Extend `-BlueprintFixture`.

### Keyed container merge
Model elements as entities with a stable key, like MI params or DT rows. Arrays without keys must stay whole-value.

## Open work (priority order)
1. Still silent: timelines, inherited component override contents, function local variables (see Supported kinds). WBP next: removing/moving widgets, then widget animations.
2. Blueprint: component add/remove/move, non-function graph add/remove, interfaces, parent class, node moved between graphs.
3. Element-wise merge for maps/sets, arrays with inserted/moved elements (diff3-style alignment) and arrays in DT rows / MI; instanced subobject contents; MI layers and masks; DT row order (theirs' new rows are appended).
4. More kinds: String Table, Curve Table, User Defined Enum/Struct, Blackboard, Behavior Tree, Material, levels.
5. Distribution:
   - GitO ships the prebuilt plugin for UE 5.8 (Launcher) only; other versions need their own build (and Visual Studio to make it).
   - The plugin name still says "Blueprint".
   - `report.json` `kind` is unused by the GUI.
   - No automated tests in CI (runners have no Unreal).
6. Housekeeping:
   - `.mcp.json` (local Unreal MCP config, `127.0.0.1:8000`) is intentionally uncommitted.
   - `Unreal Projects\MergeLabData` is a leftover test copy and can be deleted.
   - User guide: `docs/unreal-guide.md` (keep its supported-kinds table in sync with the one above).
