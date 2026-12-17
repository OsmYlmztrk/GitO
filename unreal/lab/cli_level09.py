"""Exercise read-only CLI analysis in a fresh index using level09_fixture.py output."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

from regression import digest, require


def check(cli, fixture, output, plugin, live_editor=None):
    repo = Path(tempfile.mkdtemp(prefix="OFPA test ", dir=output))
    print(repo, flush=True)
    shutil.copyfile(next(fixture.glob("*.uproject")), repo/"LevelTest.uproject")
    shutil.copytree(fixture/"ours", repo/"Content")

    def git(*args, data=None):
        return subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True,
                              input=data, timeout=30).stdout

    def call(*args, error=None):
        proc = subprocess.run([cli, "--repo", repo, *args], capture_output=True, timeout=360)
        doc = json.loads(proc.stdout)
        require(doc["success"] == (error is None) and proc.returncode == int(error is not None)
                and (not error or error in doc["error"]), str(doc.get("error")))
        require(not doc["staged"], "Level analysis staged a file")
        return doc["data"]

    git("init", "-q")
    root = fixture/"base"/"__ExternalActors__"
    actors = sorted(p.relative_to(fixture/"base") for p in root.rglob("*.uasset")
                    if digest(p) != digest(fixture/"ours"/p.relative_to(fixture/"base"))
                    and digest(p) != digest(fixture/"theirs"/p.relative_to(fixture/"base")))
    require(len(actors)==2, "Expected two modified lights")
    paths = ["Content/"+p.as_posix() for p in actors]
    rows = []
    for path, actor in zip(paths, actors, strict=True):
        for i, side in enumerate(["base","ours","theirs"], 1):
            oid = git("hash-object", "-w", "--stdin", data=(fixture/side/actor).read_bytes()).decode().strip()
            rows.append(f"100644 {oid} {i}\t{path}\n")
    rows.append(rows[0].replace("/TestMap/", "/OtherMap/"))
    rows.append(rows[0].replace("__ExternalActors__", "__ExternalObjects__"))
    git("update-index", "--index-info", data="".join(rows).encode())

    def snapshot():
        return git("ls-files", "-s", "-z"), {p:digest(p) for p in (repo/"Content").rglob("*") if p.is_file()}

    before = snapshot()
    groups = {g["levelPath"]:g["actors"] for g in call("conflicts")["levels"]}
    require(len(groups)==2 and groups["Content/Maps/TestMap.umap"]==paths
            and len(groups["Content/Maps/OtherMap.umap"])==1, "Incorrect grouping")
    call("analyze",paths[0],error="external actors")
    call("level-analyze",paths[0],"--stage",error="Invalid arguments")
    if plugin is None and live_editor is None:
        call("level-analyze",paths[0],error="GitOLevelProtocol")
        require(snapshot()==before, "Old plugin changed content")
        print("PASS grouping, legacy plugin refusal and write refusal")
        return
    result = call("level-analyze",paths[0],*(["--plugin",plugin] if plugin else []))
    report = result["levelReport"]
    require(result["readOnly"] and not report["written"] and report["level"]=="/Game/Maps/TestMap",
            "Level analysis flags")
    a,b = report["actors"]
    require(a["actorGuid"]!=b["actorGuid"] and a["label"]==b["label"]=="Twin", "Actor identity")
    for actor in (a,b):
        values = {row["property"]:row for row in actor["changes"]}
        require(values["Intensity"]["kind"]=="ours" and values["LightColor"]["kind"]=="theirs"
                and all(values[key]["component"] for key in ["Intensity","LightColor"]), "Property mismatch")
    require(snapshot()==before, "Changed working package or index")
    if live_editor:
        from isolated_light10 import exercise
        report_file = repo/".git"/"level.json"
        report_file.write_text(json.dumps(report),encoding="utf-8")
        exercise(live_editor,fixture,output,report_file,live=True)
        require(snapshot()==before, "Isolated scene experiment changed source content or index")
    print("PASS two GUIDs, same label, independent properties, unchanged worktree content and index")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cli",type=Path)
    parser.add_argument("fixture",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--plugin",type=Path)
    parser.add_argument("--live-editor",type=Path,help="Also run isolated light comparison with unsaved edits")
    args=parser.parse_args()
    check(args.cli.resolve(strict=True),args.fixture.resolve(strict=True),args.output.resolve(strict=True),args.plugin,args.live_editor)
