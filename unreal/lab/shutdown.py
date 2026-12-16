"""Run the real merge window on copies of a regression run's Blueprint inputs."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from regression import SIDES, digest, load_facts, read, require


def run(root, engine, mode):
    ev = root / "Evidence"
    summary = read(ev / "summary.json")
    plugin = root.parent / "Client/UnrealPlugins/5.8/GitBlueprintMerge"
    dll = plugin / "Binaries/Win64/UnrealEditor-GitBlueprintMerge.dll"
    require(digest(dll) == summary["sha256"], "Wrong DLL")
    out = Path(tempfile.mkdtemp(dir=ev, prefix="shutdown-" + mode + "-"))
    print(out, flush=True)
    project = out / "ShutdownProbe.uproject"
    project.write_text('{"FileVersion":3,"EngineAssociation":"5.8"}')
    (out / "Content").mkdir()
    (out / "Config").mkdir()
    shutil.copyfile(root / "Config/DefaultEngine.ini", out / "Config/DefaultEngine.ini")
    inputs = []
    record = dict(mode=mode, dll=digest(dll), commands=[], inputs={}, status="incomplete")

    def save():
        (out / "result.json").write_text(json.dumps(record, indent=2))

    def state():
        index = subprocess.check_output(["git", "ls-files", "--stage"], cwd=root)
        return dict(index=index.decode(), working=digest(root / "Content/GBMFixtures/BP_Fixture.uasset"))

    def launch(label, *args):
        interactive = label == "window"
        exe = "UnrealEditor.exe" if interactive else "UnrealEditor-Cmd.exe"
        log = out / (label + ".log")
        command = [engine / "Engine/Binaries/Win64" / exe, project,
                   f"-PLUGIN={plugin / 'GitBlueprintMerge.uplugin'}", "-EnablePlugins=GitBlueprintMerge",
                   "-nopause", "-nosplash", "-NoP4", "-NoCrashDialog", f"-abslog={log}", *args]
        if not interactive:
            command.extend(["-unattended", "-nullrhi", "-NoSound"])
        start = time.monotonic()
        proc = subprocess.run(command, cwd=out, creationflags=subprocess.CREATE_NO_WINDOW)
        record["commands"].append(dict(label=label, exit=proc.returncode, seconds=round(time.monotonic()-start, 2)))
        save()
        text = log.read_text(encoding="utf8", errors="replace")
        require(proc.returncode == 0 and "LogExit: Exiting." in text, f"{label} failed to exit cleanly")
        require(dll.as_posix().lower() in text.replace(chr(92), "/").lower(), "DLL load not confirmed")
        require(not any(x in text for x in ("Assertion failed:", "Fatal error:", "Unhandled Exception:")), label)
        return log

    for side in SIDES:
        path = out / f"BP_Fixture#{side}.uasset"
        shutil.copyfile(ev / "fixtures" / f"BP_Fixture_{side}.uasset", path)
        record["inputs"][side] = digest(path)
        inputs.append(f"-{side}={path}")
    record["before"] = state()
    save()
    output = out / "Merged.uasset"
    report = out / "report.json"
    launch("window", "-GitBlueprintMergeUI", *inputs, f"-Report={report}", f"-Output={output}",
           "-PackageName=/Game/GBMFixtures/BP_Fixture")
    record["after"] = state()
    save()
    require(record["before"] == record["after"], "Working file or Git index changed")
    result = read(report)
    require(result["asset"] == "BP_Fixture" and result["protocol"] == 2 and not result["problems"], "Bad report")
    require(result["written"] == output.exists() == (mode == "mixed"), "Unexpected output")
    if mode == "mixed":
        require(result["summary"]["resolved"] == 3 and result["summary"]["conflicts"] == 0, "Incomplete decisions")
        require(not result["unsupported"] and not result["leftOut"], "Missing changes")
        launch("validate", "-run=GitBlueprintMerge", f"-Validate={output}", "-ExpectedAsset=BP_Fixture")
        facts = load_facts(launch("dump", "-run=GitBlueprintMergeTestCase", f"-Dump={output}"))
        for change in result["changes"]:
            side = change["resolution"]
            require(side in ("ours", "theirs", "both"), "Unresolved decision")
            require(facts.get(change["key"]) == change["ours" if side == "both" else side], change["key"])
        for key, value in dict(Health=150, Speed=450, Ammo=30, Armor=5).items():
            require(float(facts["cdo/" + key]) == value, key)
        require(any(k.endswith("/prop/Intensity") and float(v) == 2000 for k, v in facts.items()), "Light")
        require("Ours: BeginPlay" in facts.values(), "BeginPlay")
        record["output"] = digest(output)
    record["status"] = "pass"
    save()
    print(mode, "pass")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("root", type=Path)
    cli.add_argument("mode", choices=["cancel", "close", "mixed"])
    cli.add_argument("--engine", type=Path, default=Path("C:/Program Files/Epic Games/UE_5.8"))
    args = cli.parse_args()
    run(args.root.resolve(), args.engine.resolve(), args.mode)
