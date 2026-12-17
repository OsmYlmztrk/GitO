"""UE Python worker for the isolated Twin point-light fixture only."""
import json
from pathlib import Path
import uuid
import time

import unreal as u


root = Path(u.Paths.convert_relative_path_to_full(u.Paths.project_dir())).resolve()
plan = json.loads((root / "isolated10.json").read_text())
mode = plan["mode"]
if root.name != mode and not (mode == "reopen" and root.name == "apply"):
    raise RuntimeError("Invalid lab project")
actors = u.get_editor_subsystem(u.EditorActorSubsystem)
levels = u.get_editor_subsystem(u.LevelEditorSubsystem)
if not levels.load_level("/Game/Maps/TestMap"):
    raise RuntimeError("Map load failed")

wp = u.WorldPartitionBlueprintLibrary
wp.load_actors([d.guid for d in wp.get_actor_descs()])
lights = {}
for actor in actors.get_all_level_actors():
    if not isinstance(actor, u.PointLight):
        continue
    guid = str(uuid.UUID(actor.actor_guid.to_string()))
    if guid in lights or actor.get_actor_label() != "Twin":
        raise RuntimeError("Duplicate GUID or unexpected fixture")
    lights[guid] = actor
if set(lights) != set(plan["lights"]):
    raise RuntimeError("Unexpected lights " + str(lights))


def lookup():
    targets = {}
    for guid, row in plan["lights"].items():
        matches = [c for c in lights[guid].get_components_by_class(u.PointLightComponent)
                   if c.get_name() == row["component"]]
        if len(matches) != 1:
            raise LookupError("missing component " + guid)
        targets[guid] = matches[0]
    return targets


def read(c):
    color = c.get_editor_property("light_color")
    return dict(intensity=c.get_editor_property("intensity"), rgba=[color.r, color.g, color.b, color.a])


try:
    targets = lookup()
except LookupError as e:
    if mode != "missing":
        raise
    result = {"blocked": str(e)}
else:
    result = {key: read(c) for key, c in targets.items()}
    side = {"theirs": "theirs", "apply": "ours", "live": "ours", "reopen": "merged"}[mode]
    for guid, row in plan["lights"].items():
        if result[guid] != row[side]:
            raise RuntimeError("Unexpected " + side + " " + str(result))
    if mode == "live":
        # Keep a real editor object dirty while separate UE processes read disk copies.
        guid = next(iter(targets))
        component = targets[guid]
        lights[guid].modify()
        component.modify()
        component.set_intensity(9876.0)
        utils = u.EditorLoadingAndSavingUtils

        def dirty():
            packages = utils.get_dirty_content_packages() + utils.get_dirty_map_packages()
            return sorted(p.get_name() for p in packages if "/__ExternalActors__/" in p.get_name())

        saved = dirty()
        if not saved or read(component)["intensity"] != 9876.0:
            raise RuntimeError("Failed to create unsaved edit")
        (root / "ready").touch()
        end = time.monotonic() + 420
        while not (root / "done").exists():
            if time.monotonic() >= end:
                raise RuntimeError("Lab did not finish")
            time.sleep(.2)
        expected = dict(result[guid], intensity=9876.0)
        if read(component) != expected or dirty() != saved:
            raise RuntimeError("Lost unsaved light or dirty package")
        result = dict(guid=guid, dirty=saved, intensity=read(component)["intensity"])
    if mode == "apply":
        for guid, c in targets.items():
            lights[guid].modify()
            c.modify()
            r, g, b, a = plan["lights"][guid]["merged"]["rgba"]
            c.set_editor_property("light_color", u.Color(r=r, g=g, b=b, a=a))
        result = {key: read(c) for key, c in targets.items()}
        if any(result[k] != row["merged"] for k, row in plan["lights"].items()):
            raise RuntimeError("In-memory copy mismatch")
        utils = u.EditorLoadingAndSavingUtils
        packages = utils.get_dirty_content_packages() + utils.get_dirty_map_packages()
        selected = [p for p in packages if p.get_name().startswith("/Game/__ExternalActors__/Maps/TestMap/")]
        if len(selected) != 2 or not utils.save_packages(selected, True):
            raise RuntimeError("Save failed " + str(packages))
(root / (mode + ".json")).write_text(json.dumps(result, indent=2))
