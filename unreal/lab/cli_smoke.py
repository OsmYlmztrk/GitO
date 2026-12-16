"""Run against the trusted eight-conflict Merge Lab fixture, without Desktop."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile


def smoke(cli, run):
    target = "Content/GBMFixtures/BP_Fixture.uasset"
    plugin = run.parent / "Client/UnrealPlugins/5.8/GitBlueprintMerge/GitBlueprintMerge.uplugin"

    def snapshot():
        index = subprocess.check_output(["git", "-C", run, "ls-files", "-u", "-z"])
        files = {entry.split(b"\t", 1)[1].decode() for entry in index.split(b"\0") if entry}
        return index, {f: hashlib.sha256((run / f).read_bytes()).digest() for f in files}

    before = snapshot()

    def call(*args, error=None):
        result = subprocess.run([cli, *args, "--repo", run, "--plugin", plugin, "--json"],
                                stdout=subprocess.PIPE, timeout=360)
        response = json.loads(result.stdout)
        assert response["schemaVersion"] == 1 and snapshot() == before, response
        if error:
            assert result.returncode == 1 and not response["success"] and error in response["error"], response
            assert not (Path(response["session"]) / "choices.json").exists()
            print("Rejected", response["error"])
        else:
            assert result.returncode == 0 and response["success"], response
            return response["data"]

    assert call("status")["unreal"] == len(call("conflicts")["conflicts"]) == 8
    doctor = call("doctor")
    assert doctor["ready"] and doctor["pointers"] == 24, doctor
    analysis = call("analyze", target)
    plan = analysis["template"]
    rows = plan["decisions"]
    for row, item in zip(rows, analysis["decisions"], strict=True):
        row["choice"] = "theirs" if any("Intensity" in key for key in item["keys"]) else "ours"
    assert {r["choice"] for r in rows} == {"ours", "theirs"}, analysis["decisions"]
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "plan.json"
        for invalid, reason in [
            (dict(plan, id="old"), "stale"),
            (dict(plan, decisions=rows[:-1]), "Every conflict"),
            (dict(plan, decisions=rows + [rows[0]]), "repeated"),
            (dict(plan, decisions=rows + [dict(rows[0], id="extra")]), "unknown"),
            (dict(plan, decisions=[dict(rows[0], choice="skip"), *rows[1:]]), "Invalid"),
        ]:
            path.write_text(json.dumps(invalid), encoding="utf8")
            call("preview", target, "--plan", path, error=reason)
        path.write_text(json.dumps(dict(plan, decisions=rows[::-1])), encoding="utf8")
        preview = call("preview", target, "--plan", path)
        assert preview["validated"] and not preview["staged"] and plan["id"] == preview["id"]
        assert hashlib.sha256(Path(preview["candidate"]).read_bytes()).hexdigest().upper() == preview["hash"]
        print("PASS", preview)


if __name__ == "__main__":
    smoke(*(Path(p).resolve() for p in sys.argv[1:]))
