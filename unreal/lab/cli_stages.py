"""Check CLI conflict labels against a disposable local index. No editor required."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def check(cli):
    with tempfile.TemporaryDirectory() as repo:
        def run(*args, data=None):
            return subprocess.run(args, cwd=repo, input=data, capture_output=True, check=True).stdout

        run("git", "init", "-q")
        kinds = {"23": "add/add", "12": "modify/delete", "13": "delete/modify",
                 "123": "three-way", "1": "incomplete"}
        oid = run("git", "hash-object", "-w", "--stdin", data=b"test").strip().decode()
        rows = "".join(f"100644 {oid} {i}\t{mask}.uasset\n" for mask in kinds for i in mask)
        run("git", "update-index", "--index-info", data=rows.encode())
        before = run("git", "ls-files", "--stage")
        data = json.loads(run(cli, "conflicts"))["data"]["conflicts"]
        if {Path(c["path"]).stem: c["conflictType"] for c in data} != kinds:
            raise AssertionError(data)
        if run("git", "ls-files", "--stage") != before:
            raise AssertionError("Index changed")
        print("PASS five conflict stage patterns, index unchanged")


if __name__ == "__main__":
    check(Path(sys.argv[1]).resolve(strict=True))
