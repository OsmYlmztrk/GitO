"""Exercise the AI-09 Twin fixture. Only writes to a new disposable lab directory."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time

from regression import require


def hashes(folder):
    return {p.relative_to(folder).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in folder.rglob("*") if p.is_file()}


def exercise(editor, fixture, output, report_file=None, live=False):
    report = json.loads((report_file or fixture / "sameLabel-report.json").read_text(encoding="utf-8-sig"))
    require(report["levelProtocol"] == 1 and not report["problems"] and not report["written"]
            and report["level"] == "/Game/Maps/TestMap" and len(report["actors"]) == 2, "Invalid level analysis")
    lab = Path(tempfile.mkdtemp(prefix="Light10-", dir=output))
    print(lab, flush=True)
    lights = {}
    for actor in report["actors"]:
        require(actor["label"] == "Twin" and actor["className"] == "PointLight" and
                not actor["existenceConflict"] and actor["result"] == "analyzed", "Unexpected actor")
        fields = {f["property"]: f for f in actor["changes"]}
        intensity, color = fields["Intensity"], fields["LightColor"]
        require(len(actor["changes"]) == 2 and intensity["kind"] == "ours" and color["kind"] == "theirs"
                and intensity["component"] == color["component"] == "LightComponent0", "Unexpected plan")

        def side(key):
            raw = dict(re.findall(r"([RGBA])=(\d+)", color[key]))
            return dict(intensity=float(intensity[key]), rgba=[int(raw[n]) for n in "RGBA"])

        lights[actor["actorGuid"]] = dict(component=color["component"], ours=side("ours"), theirs=side("theirs"))
    require(len(lights) == 2, "Duplicate actor")
    before = {s: hashes(fixture / s) for s in ("base", "ours", "theirs", "Content")}

    def command(project, mode):
        return [editor, project / "LevelTest.uproject", "-run=pythonscript",
                "-script=" + str(Path(__file__).with_name("isolated_light10_worker.py").resolve()),
                "-unattended", "-nullrhi", "-nopause", "-nosplash", "-NoP4", "-NoSound",
                "-NoCrashDialog", "-abslog=" + str(project / (mode + ".log"))]

    work = lab / "live"
    def run(mode):
        project = lab / ("apply" if mode == "reopen" else mode)
        origin = "theirs" if mode == "theirs" else "ours"
        if mode != "reopen":
            project.mkdir()
            shutil.copyfile(fixture / "LevelTest.uproject", project / "LevelTest.uproject")
            source_dir = work / "Content" if live and origin == "ours" else fixture / origin
            shutil.copytree(source_dir, project / "Content")
        plan = json.loads(json.dumps(dict(mode=mode, lights=lights)))
        if mode == "missing":
            plan["lights"][list(lights)[1]]["component"] = "AbsentLightComponent"
        (project / "isolated10.json").write_text(json.dumps(plan))
        with (project / (mode + ".out")).open("w") as out:
            subprocess.run(command(project,mode),stdout=out,stderr=out,timeout=240,check=True)
        result = json.loads((project / (mode + ".json")).read_text())
        if mode in ("missing", "theirs"):
            require(hashes(project / "Content") == before[origin], "Unexpected package write")
        print("PASS", mode, result, flush=True)
        return result

    source = run("theirs")
    for guid, row in lights.items():
        row["merged"] = dict(intensity=row["ours"]["intensity"], rgba=source[guid]["rgba"])
    def merge():
        require(run("missing")["blocked"] == "missing component " + list(lights)[1], "Did not block")
        merged = run("apply")
        saved = hashes(lab / "apply" / "Content")
        require(set(saved) == set(before["ours"]) and
                {k for k in saved if saved[k] != before["ours"][k]} ==
                {a["path"].removeprefix("Content/") for a in report["actors"]}, "Unexpected changed packages")
        require(run("reopen") == merged and saved == hashes(lab / "apply" / "Content"), "Reopen changed packages")

    if live:
        work.mkdir()
        shutil.copyfile(fixture / "LevelTest.uproject", work / "LevelTest.uproject")
        shutil.copytree(fixture / "ours", work / "Content")
        (work / "isolated10.json").write_text(json.dumps(dict(mode="live",lights=lights)))
        with (work / "live.out").open("w") as out:
            proc = subprocess.Popen(command(work,"live"), stdout=out, stderr=out)
            try:
                end = time.monotonic()+180
                while not (work / "ready").exists():
                    require(proc.poll() is None and time.monotonic()<end, "Live fixture failed to start")
                    time.sleep(.2)
                merge()
            finally:
                (work / "done").touch()
                proc.wait(timeout=180)
        require(proc.returncode == 0 and hashes(work/"Content")==before["ours"],"Live package modified")
        result = json.loads((work/"live.json").read_text())
        require(result["intensity"]==9876 and result["dirty"], "Unsaved change lost")
        print("PASS live unsaved change and dirty package retained",result,flush=True)
    else:
        merge()
    require(all(hashes(fixture / k) == v for k, v in before.items()), "Fixture changed")
    print("PASS only two isolated packages changed, source untouched")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("editor", type=Path)
    parser.add_argument("fixture", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--report-file",type=Path)
    parser.add_argument("--live",action="store_true")
    exercise(**vars(parser.parse_args()))
