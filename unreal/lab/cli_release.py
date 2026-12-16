"""Exercise the portable CLI on a new, disposable clone of the completed UE lab.

Only the CLI process created by this test is interrupted. A local test hook
pauses the private-index add, after file replacement and before publication.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from regression import digest, read, require


def exercise(cli, run, output):
    repo = Path(tempfile.mkdtemp(prefix="CLI test ", dir=output))
    print(repo, flush=True)
    target = "Content/GBMFixtures/BP_Fixture.uasset"
    work = repo / target
    proof = dict(cli=digest(cli), repo=str(repo), checks=[])

    def passed(label):
        proof["checks"].append(label)
        print("PASS", label, flush=True)
        (repo / ".git/release-test.json").write_text(json.dumps(proof, indent=2))

    def git(*args, code=0):
        proc = subprocess.run(["git", "-C", repo, *args], capture_output=True, timeout=60)
        require(proc.returncode == code, f"{args} {proc.stderr!r}")
        return proc.stdout

    def call(*args, error=None):
        proc = subprocess.run([cli, "--repo", repo, *args], capture_output=True, timeout=360)
        result = json.loads(proc.stdout)
        if error:
            require(proc.returncode == 1 and not result["success"] and error in result["error"], str(result))
        else:
            require(proc.returncode == 0 and result["success"], str(result))
        return result

    require(read(run / "Evidence/summary.json")["status"] == "pass", "Use a completed lab")
    subprocess.run(["git", "clone", "-q", "--no-hardlinks", "--no-checkout", run, repo],
                   check=True, env=dict(os.environ,GIT_LFS_SKIP_SMUDGE="1"))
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
    original = work.read_bytes()
    before = git("ls-files","--stage","-z")
    require(call("status")["data"]["unreal"]==8 and call("doctor")["data"]["ready"],"Fixture not ready")
    passed("eight conflicts and matching engine")
    analysis = call("analyze",target)["data"]
    plan = analysis["template"]
    for row, item in zip(plan["decisions"],analysis["decisions"],strict=True):
        row["choice"]="theirs" if any(k.endswith("/Intensity") for k in item["keys"]) else "ours"
    plan_path = repo / ".git/plan.json"
    plan_path.write_text(json.dumps(plan))
    args = [target,"--plan",plan_path]
    start = time.monotonic()
    detached = call("preview",*args,"--detach")["data"]
    proof["returnSeconds"] = round(time.monotonic()-start,3)
    watch = ["session","inspect","--session",detached["id"]]
    session = call(*watch)["data"]
    require(not session["completed"], "Detached call waited for preview")
    for _ in range(360):
        if session["completed"]: break
        require(not session["interrupted"], "Unexpected worker interruption")
        time.sleep(1)
        session = call(*watch)["data"]
    events = session["events"]
    require([e["sequence"] for e in events]==list(range(1,len(events)+1)), "Event gap")
    preview = read(Path(session["outcome"]))
    require(preview["success"] and preview["data"]["checkedValues"]==19,str(preview))
    sha = preview["data"]["hash"]
    proof.update(sha=sha, previewId=detached["id"])
    passed("detached preview, contiguous events, 19 reopened values")
    args += ["--session",detached["id"],"--stage","--expect-hash"]
    call("apply",*args,"0"*64,error="hash differs")
    require(work.read_bytes()==original and git("ls-files","--stage","-z")==before,"Wrong hash applied")
    passed("wrong approval hash preserves index and working file")

    hook = repo / ".git/hooks/post-index-change"
    with hook.open("x", newline="\n") as script:
        script.write('#!/bin/sh\ncase "$GIT_INDEX_FILE" in *.gito-*) touch .git/in-clean; sleep 4;; esac\n')
    hook.chmod(0o755)
    proc = subprocess.Popen([cli,"--repo",repo,"apply",*args,sha],stdout=subprocess.PIPE)
    try:
        for _ in range(2400):
            if (repo/".git/in-clean").exists() or proc.poll() is not None: break
            time.sleep(.05)
        require((repo/".git/in-clean").exists() and digest(work)==sha.lower(),"Did not reach private add")
        proc.kill()
        proc.wait(timeout=10)
    finally:
        if proc.poll() is None:
            proc.wait(timeout=300)
        hook.unlink()
    time.sleep(5)
    entries = call("sessions")["data"]["sessions"]
    interrupted = next(item for item in entries if item.get("interrupted") and item["last"]["pid"]==proc.pid)
    recover = ["recover","--session",interrupted["id"]]
    require(call(*recover)["data"]["restoreAvailable"], "Recovery not detected")
    require(git("ls-files","--stage","-z")==before, "Partial index was published")
    passed("killed CLI during private add, original index intact")
    restore = [*recover,"--restore-working","--expect-hash",sha]
    candidate = work.read_bytes()
    work.write_bytes(candidate+b"external edit")
    call(*restore,error="changed outside")
    require(work.read_bytes()==candidate+b"external edit","External edit overwritten")
    passed("external edit blocks recovery")
    work.write_bytes(candidate)
    require(call(*restore)["data"]["restored"], "Recovery failed")
    require(work.read_bytes()==original and git("ls-files","--stage","-z")==before,"Recovery mismatch")
    require(not list(work.parent.glob("*.tmp.previous")), "Displaced bytes left in working tree")
    require((Path(interrupted["last"]["backup"]).parent/"recovered.previous").read_bytes()==original,
            "Displaced bytes not preserved in recovery folder")
    passed("orphaned working copy preserved outside worktree")
    require(not call(*recover)["data"]["restoreAvailable"],"Duplicate recovery allowed")
    passed("working file restored once, index unchanged")
    applied = call("apply",*args,sha)
    require(applied["staged"] and Path(applied["data"]["backup"]).read_bytes()==original,"Missing backup")
    require(work.read_bytes()==candidate and sha.lower().encode() in git("show",":"+target),"Wrong LFS object")
    def others(data):
        return [row for row in data.split(b"\0") if not row.endswith(b"\t"+target.encode())]
    require(others(before)==others(git("ls-files","--stage","-z")), "Other index records changed")
    require(git("rev-parse","HEAD")==git("rev-parse","origin/ours"), "Unexpected commit")
    proof.update(status="pass",applyId=applied["sessionId"])
    passed("exact preview staged, seven other conflicts and unrelated staged file intact, no commit")


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cli",type=Path)
    parser.add_argument("run",type=Path)
    parser.add_argument("output",type=Path)
    opt=parser.parse_args()
    exercise(opt.cli.resolve(strict=True),opt.run.resolve(strict=True),opt.output.resolve(strict=True))
