"""AI-08 independent CLI acceptance in fresh local UE 5.8 lab clones."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import argparse
import json
import os
import shutil
import subprocess
import tempfile

from regression import check_package, digest, load_facts, read, require


def exercise(cli, run, output, kind, lab_stage):
    repo = Path(tempfile.mkdtemp(prefix=kind+" ", dir=output))
    print(kind, repo, flush=True)
    name = kind+"_Fixture"
    target = "Content/GBMFixtures/"+name+".uasset"
    proof = dict(cli=digest(cli), repo=str(repo), checks=[])
    evidence = repo / ".git/assets08.json"

    def passed(label):
        proof["checks"].append(label)
        evidence.write_text(json.dumps(proof, indent=2))
        print("PASS", kind, label, flush=True)

    def git(*args, code=0, data=None):
        proc = subprocess.run(["git", "-C", repo, *args], capture_output=True, timeout=90, input=data)
        require(proc.returncode == code, f"{args} {proc.stderr!r}")
        return proc.stdout

    def call(*args, error=None):
        proc = subprocess.run([cli, "--repo", repo, *args], capture_output=True, timeout=480)
        result = json.loads(proc.stdout)
        require(result["success"] == (error is None) and proc.returncode == int(error is not None)
                and (not error or error in result["error"]), str(result.get("error")))
        return result

    subprocess.run(["git", "clone", "-q", "--no-hardlinks", "--no-checkout", run, repo],
                   check=True, env=dict(os.environ, GIT_LFS_SKIP_SMUDGE="1"))
    for key, value in (("user.name","Test"), ("user.email","test@example.invalid"),
                       ("core.hooksPath",str(repo / ".git/hooks")), ("rerere.enabled","false"),
                       ("lfs.storage",str(repo / ".git/lfs"))):
        git("config", "--local", key, value)
    git("lfs", "install", "--local")
    shutil.copytree(run / ".git/lfs/objects", repo / ".git/lfs/objects", dirs_exist_ok=True)
    git("switch", "ours")
    git("merge", "origin/theirs", code=1)
    git("checkout", "--ours", "--", "Content")
    (repo / "keep.txt").write_text("unrelated staged file")
    git("add", "keep.txt")
    doctor = call("doctor",target)["data"]
    require(doctor["ready"], "Unready test clone")
    original = digest(repo/target)
    head = git("rev-parse","HEAD")
    index = git("ls-files","--stage","-z")

    def unchanged():
        require(original == digest(repo/target) and head == git("rev-parse","HEAD")
                and index == git("ls-files","--stage","-z"), "Worktree, HEAD or index changed")

    plan_path = repo / ".git/plan.json"
    args = [target, "--plan", plan_path]

    def analyze():
        data = call("analyze",target)["data"]
        require(not data["unsupported"], "Unsupported fixture")
        plan = data["template"]
        for row in plan["decisions"]:
            row["choice"] = "theirs"
        plan_path.write_text(json.dumps(plan))
        unchanged()
        passed(f"analysis {len(data['changes'])} changes {len(plan['decisions'])} decisions")
        return data

    analysis = analyze()
    if kind == "DT":
        require(any(c["requiresHuman"] for c in analysis["review"]["changes"]), "Missing manual flag")
        denied = call("preview",*args,error="manual review")
        require(not (Path(denied["session"])/Path(target).name).exists(),"Unexpected candidate")
        unchanged()
        passed("delete/edit blocked before writing a candidate")
        # Synthetic three-stage index where ours equals base. Exercise additions
        # and updates without the deleted C row of the original lab conflict.
        blob = git("rev-parse",":1:"+target).strip().decode()
        git("update-index","--index-info",data=f"100644 {blob} 2\t{target}\n".encode())
        git("checkout","--ours","--",target)
        original = digest(repo/target)
        index = git("ls-files","--stage","-z")
        analysis = analyze()
        require(not analysis["decisions"],"Synthetic case still conflicted")
    preview = call("preview",*args)
    candidate = Path(preview["data"]["candidate"])
    sha = preview["data"]["hash"]
    require(preview["data"]["validated"] and digest(candidate) == sha.lower(),"Candidate mismatch")
    unchanged()
    passed("preview verified")
    session = ["--session", preview["sessionId"]]
    validation = call("validate",*args,*session)
    require(validation["data"]["validated"] and validation["data"]["hash"] == sha, "Validation failed")
    unchanged()
    passed("reused preview hash confirmed")
    log = repo / ".git/independent.log"
    editor = Path(doctor["editor"])
    editor = editor.with_name("UnrealEditor-Cmd.exe")
    subprocess.run([editor, doctor["project"], "-run=GitBlueprintMergeTestCase",
                    "-PLUGIN="+doctor["plugin"], "-EnablePlugins=GitBlueprintMerge",
                    "-unattended","-nullrhi","-nopause","-nosplash","-NoP4","-NoSound","-NoCrashDialog",
                    "-abslog="+str(log), "-Dump="+str(candidate)],check=True,
                   timeout=480,stdout=subprocess.DEVNULL)
    facts = load_facts(log)
    report = read(Path(preview["session"])/"preview.json")
    if kind == "DT":
        for row in report["changes"]:
            require(facts.get(row["key"]) == row["theirs"], "Wrong DT field "+row["key"])
        require(facts["row/A/Tag"]=="Fixture.A2" and facts["row/C/DevComment"]=="theirs"
                and "row/E" in facts and "row/D" not in facts, "DT row mismatch")
    else:
        check_package(name, "theirs", facts, report)
    require(digest(candidate) == sha.lower(), "Dump changed candidate")
    unchanged()
    passed(f"independent reopen {len(report['changes'])} values")
    if lab_stage:
        for result in (preview, validation):
            require(result["data"]["checkedValues"] == len(report["changes"]) > 0, "Incomplete verification")
        apply_args = ["apply",*args,*session,"--stage","--expect-hash"]
        call(*apply_args,"0"*64,error="hash differs")
        unchanged()
        passed("incorrect digest rejected")
        result = call(*apply_args,sha)
        require(result["staged"] and result["data"]["checkedValues"] == len(report["changes"])
                and digest(Path(result["data"]["backup"])) == original, "Stage or backup failure")
        require(digest(repo/target)==sha.lower() and sha.lower().encode() in git("show",":"+target)
                and not git("ls-files","--unmerged","--",target), "LFS candidate mismatch")
        def others(raw):
            return [row for row in raw.split(b"\0") if not row.endswith(b"\t"+target.encode())]
        require(others(index)==others(git("ls-files","--stage","-z")) and head==git("rev-parse","HEAD"),
                "Unrelated index entries or HEAD changed")
        passed("lab stage exact hash, backup matches, unrelated records and HEAD unchanged")
        return
    call("apply",*args,*session,"--stage","--expect-hash",sha,error="limited to Blueprint")
    unchanged()
    passed("stage blocked with correct SHA, worktree, index and HEAD intact")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cli",type=Path)
    parser.add_argument("run",type=Path)
    parser.add_argument("output",type=Path)
    parser.add_argument("--lab-stage",action="store_true",help="Require isolated stage-enabled lab build")
    parser.add_argument("--jobs",type=int,default=1)
    parser.add_argument("--cases",nargs="+",choices=("DA","MI","DT"),default=("DA","MI","DT"))
    opt = parser.parse_args()
    require(read(opt.run/"Evidence/summary.json")["status"]=="pass","Expected completed lab")
    with ThreadPoolExecutor(max_workers=opt.jobs) as pool:
        tasks = [pool.submit(exercise,opt.cli.resolve(strict=True),opt.run.resolve(strict=True),
                             opt.output.resolve(strict=True),case,opt.lab_stage) for case in opt.cases]
        for task in tasks:
            task.result()
