"""Run with UnrealEditor-Cmd -run=pythonscript in a disposable LevelTest.uproject."""
import json
from pathlib import Path
import shutil

import unreal as u


root = Path(u.Paths.convert_relative_path_to_full(u.Paths.project_dir())).resolve()
content = root / "Content"
sides = ("base", "theirs", "ours")
if (not (root / "LevelTest.uproject").is_file() or not (root / "AI09.empty").is_file()
        or not content.is_dir() or any(path.is_file() for path in content.rglob("*"))
        or any((root / name).exists() for name in (*sides, "manifest.json"))):
    raise RuntimeError("Use a new LevelTest project with empty Content and an AI09.empty marker")

levels = u.get_editor_subsystem(u.LevelEditorSubsystem)
actors = u.get_editor_subsystem(u.EditorActorSubsystem)
level = "/Game/Maps/TestMap"
if not levels.new_level(level, is_partitioned_world=True):
    raise RuntimeError("Could not create partitioned map")

lights = [actors.spawn_actor_from_class(u.PointLight, u.Vector(x, 0, 100)) for x in (0, 200)]
for light in lights:
    light.set_actor_label("Twin")
    light.light_component.set_intensity(1000)

for side in sides:
    for i, light in enumerate(lights):
        light.modify()
        light.light_component.modify()
        light.light_component.set_intensity(3000 + i if side == "ours" else 1000)
        color = u.LinearColor(1, .2, .1) if side == "theirs" else u.LinearColor(1, 1, 1)
        light.light_component.set_light_color(color)
    if not levels.save_current_level():
        raise RuntimeError("Could not save " + side)
    u.EditorLoadingAndSavingUtils.save_dirty_packages(True, True)
    shutil.copytree(content, root / side)

# Only the two light packages differ on both sides. Keep the other world actors untouched.
rows = []
for asset in sorted((root / "base" / "__ExternalActors__").rglob("*.uasset")):
    relative = asset.relative_to(root / "base")
    files = {side: root / side / relative for side in sides}
    if len({path.read_bytes() for path in files.values()}) != 3:
        continue
    rows.append(dict(path="Content/" + relative.as_posix(),
                     package="/Game/" + relative.with_suffix("").as_posix(), label="", className="",
                     **{side: path.as_posix() for side, path in files.items()}))
if len(rows) != 2:
    raise RuntimeError("Expected two independently changed light packages")
(root / "manifest.json").write_text(json.dumps(dict(level=level, actors=rows), indent=2), encoding="utf-8")
print("LEVEL_FIXTURE_READY")
