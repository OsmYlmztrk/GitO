"""Run only on a portable Team Preview client and a completed UE regression lab.
Each invocation creates a disposable clone and locally stages one approved asset.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from regression import digest, read, require


def exercise(cli, run, output, kind):
    repo = Path(tempfile.mkdtemp(prefix=kind+" ", dir=output))
    print(repo, flush=True)
    target = f"Content/GBMFixtures/{kind}_Fixture.uasset"
    work = repo / target
    proof = dict(cli=digest(cli), repo=str(repo), checks=[])

    def passed(label):
        proof["checks"].append(label)
        print("PASS", label, flush=True)
        (repo / ".git/blueprint08.json").write_text(json.dumps(proof, indent=2))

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
    head = git("rev-parse", "HEAD")
    before = git("ls-files", "--stage", "-z")
    original = work.read_bytes()
    require(call("status")["data"]["unreal"] == 8 and call("doctor")["data"]["ready"], "Not ready")
    analysis = call("analyze", target)["data"]
    plan = analysis["template"]
    count = 5 if kind == "WBP" else 4
    require(not plan["decisions"] and not analysis["unsupported"] and analysis["automatic"] == count,
            "Unexpected analysis")
    passed(f"{kind} analysis, {count} automatic changes")
    path = repo / ".git/plan.json"
    path.write_text(json.dumps(plan))
    args = [target, "--plan", path]

    def untouched():
        require(work.read_bytes() == original and git("ls-files", "--stage", "-z") == before,
                "Unexpected index or working tree change")

    def check(result):
        data = result["data"]
        require(data["validated"] and data["checkedValues"] == count, "Not fully reopened")
        changes = data["review"]["changes"]
        values = {c["key"]: c["result"] for c in changes}
        if kind == "WBP":
            require(values["inner/WidgetTree.PlayButton"] == "/Script/UMG.Button" and
                    "Theirs title" in values["inner/WidgetTree.Title/Text"] and values["cdo/Score"] == "0" and
                    values["bp/BlueprintDescription"] == "Theirs description" and
                    any(v.startswith("Score|Integer|") for v in values.values()), "Widget facts")
        else:
            require(values["bp/bUseMultiThreadedAnimationUpdate"] == "False" and
                    float(values["cdo/Speed"]) == 0 and any(v.startswith("Speed|Float") for v in values.values()) and
                    any(k.endswith("Node.bAlwaysUpdateSourcePose") and v == "True" for k, v in values.items()),
                    "Animation facts")
        require(data["hash"] == sha and digest(Path(data["candidate"])) == sha.lower(), "Candidate differs")

    untouched()
    preview = call("preview", *args)
    sha = preview["data"]["hash"]
    proof.update(sha=sha, preview=preview["sessionId"])
    check(preview)
    untouched()
    passed("preview reopened with expected values")
    args += ["--session", preview["sessionId"]]
    check(call("validate", *args))
    untouched()
    passed("validate confirms approved preview")
    args += ["--stage", "--expect-hash"]
    call("apply", *args, "0"*64, error="hash differs")
    untouched()
    passed("incorrect hash rejected without write")
    applied = call("apply", *args, sha)
    check(applied)
    require(applied["staged"] and Path(applied["data"]["backup"]).read_bytes() == original, "Missing backup")
    require(digest(work) == sha.lower() and sha.lower().encode() in git("show", ":"+target), "Wrong LFS object")

    def others(index):
        return [row for row in index.split(b"\0") if not row.endswith(b"\t"+target.encode())]

    require(others(before) == others(git("ls-files", "--stage", "-z")), "Other entries changed")
    require(git("rev-parse", "HEAD") == head and call("status")["data"]["unreal"] == 7, "Unexpected commit or conflict count")
    proof.update(status="pass", apply=applied["sessionId"])
    passed("approved candidate staged, backup intact, unrelated index and HEAD unchanged")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cli", type=Path)
    parser.add_argument("run", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("kind", choices=["ABP", "WBP"])
    opt = parser.parse_args()
    exercise(opt.cli.resolve(strict=True), opt.run.resolve(strict=True), opt.output.resolve(strict=True), opt.kind)
