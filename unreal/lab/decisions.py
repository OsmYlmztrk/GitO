"""Focused UE commandlet checks, independent of the release acceptance matrix."""
import argparse
from pathlib import Path

from regression import Lab, SIDES, digest, read, require


def run(lab):
    lab.project.write_text('{"FileVersion":3,"EngineAssociation":"5.8"}')
    lab.results["sha256"] = digest(lab.plugin.parent / "Binaries/Win64/UnrealEditor-GitBlueprintMerge.dll")
    lab.ue("data", "-DataFixtures", f"-OutDir={lab.fixtures}")
    name = "DA_ArrayFixture"
    inputs = [f"-{side}={lab.fixtures}/{name}_{side}.uasset" for side in SIDES]
    for label, text in {
        "invalid_key": '{"x":"ours"}',
        "duplicate": '{"0":"ours","0":"theirs"}',
        "outside": '{"1":"ours"}',
        "bad_side": '{"0":"maybe"}',
        "bad_type": '{"0":false}',
        "mixed": '{"0":"theirs"}',
        "pending": '{}',
        "valid": '{"0":"ours"}\n',
    }.items():
        folder = lab.ev / label
        folder.mkdir()
        plan = folder / "choices.json"
        plan.write_text(text)
        output = folder / (name + ".uasset")
        report = folder / "report.json"
        extra = ["-Prefer=ours"] if label == "mixed" else []
        valid = label == "valid"
        expected = 0 if valid else 1 if label == "pending" else 2
        log = lab.ue(label, *inputs, *extra, f"-Choices={plan}", f"-Output={output}",
                     f"-Report={report}", f"-PackageName=/Game/GBMFixtures/{name}",
                     merge=True, expected=expected)
        require(output.exists() == valid, label)
        if valid:
            require(read(report)["written"], label)
        elif label == "pending":
            result = read(report)
            require(not result["written"] and result["summary"]["conflicts"] == 1, label)
        else:
            require("Invalid merge decisions" in log.read_text(encoding="utf8", errors="replace"), label)
        print(label, "pass", flush=True)
    for side in ("ours", "theirs"):
        lab.scenario(name, side)
        print(name, side, "pass", flush=True)
    lab.results["status"] = "pass"
    lab.save()


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--plugin", type=Path, required=True)
    cli.add_argument("--engine", type=Path, default=Path("C:/Program Files/Epic Games/UE_5.8"))
    cli.add_argument("--output", type=Path, default=Path("C:/UnrealTest/GitODecisions"))
    run(Lab(cli.parse_args()))
