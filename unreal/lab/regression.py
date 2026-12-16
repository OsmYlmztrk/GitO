"""Opt-in UE 5.8 validation. Creates a disposable project and never opens a desktop editor."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import traceback

GROUPS = {"BP_Fixture": 3, "ABP_Fixture": 0, "WBP_Fixture": 0, "DA_Fixture": 1,
          "DA_ArrayFixture": 1, "DA_ShiftFixture": 1, "DT_Fixture": 1, "MI_Fixture": 1}
SIDES = ("Base", "Ours", "Theirs")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def load_facts(log):
    facts = {}
    for line in log.read_text(encoding="utf8", errors="replace").splitlines():
        if "LogGitBlueprintMergeTestCase: Display: FACT " in line:
            key, value = line.split("FACT ", 1)[1].split(" = ", 1)
            facts[key] = value
    require(facts, f"No package facts in {log}")
    return facts


def check_package(name, side, facts, report):
    ours = side == "ours"
    for change in report["changes"]:
        key, choice = change["key"], change["resolution"]
        require(choice in ("ours", "theirs", "both"), f"Unexpected resolution {choice}")
        expected = change["ours" if choice == "both" else choice]
        if key == "prop/ExplicitAssets":
            continue  # The dump uses individual elements even for whole-array decisions.
        require(facts.get(key) == expected, f"{key}: expected {expected!r}, reopened {facts.get(key)!r}")
    if name == "BP_Fixture":
        require(float(facts["cdo/Health"]) == (150 if ours else 80), "Health")
        require(float(facts["cdo/Speed"]) == 450 and facts["cdo/Ammo"] == "30" and facts["cdo/Armor"] == "5", "BP defaults")
        require(any(k.endswith("/prop/Intensity") and float(v) == (5000 if ours else 2000)
                    for k, v in facts.items()), "Intensity")
        require(side.title() + ": BeginPlay" in facts.values(), "BeginPlay")
    elif name == "DA_ArrayFixture":
        for i in (0, 1):
            require(facts[f"item/SkeletalMeshes[{i}]/SkeletalMesh"] == f"/Game/M{i}_Ours.M{i}_Ours", "Lost independent reference")
        require(facts["item/SkeletalMeshes[3]/AnimBlueprint"] == f"/Game/ABP_{side.title()}.ABP_{side.title()}_C", "Wrong animation reference")
        require(facts["item/SkeletalMeshes[0]/AnimBlueprint"] == "/Game/ABP_Theirs0.ABP_Theirs0_C", "Independent element field")
        require(facts["item/SkeletalMeshes[2]/SkeletalMesh"] == "/Game/M2_Theirs.M2_Theirs", "Independent element")
        require(facts["item/SkeletalMeshes[4]/SkeletalMesh"] == "/Game/M4.M4", "Missing appended mesh")
    elif name == "DA_ShiftFixture":
        refs = ["X", "A", "B", "C"] if ours else ["A", "B", "C2"]
        actual = {k: v for k, v in facts.items() if k.startswith("item/ExplicitAssets[")}
        require(actual == {f"item/ExplicitAssets[{i}]": f"/Game/{v}.{v}" for i, v in enumerate(refs)}, "Shifted array")
    elif name == "DT_Fixture":
        require(facts["row/A/DevComment"] == "ours" and facts["row/A/Tag"] == "Fixture.A2", "Independent fields")
        require(("row/C" in facts) != ours and "row/D" in facts and "row/E" in facts, "Row decisions")
    elif name == "DA_Fixture":
        require(facts["prop/LoadFilter"] == ("ClientOnly" if ours else "ServerOnly"), "LoadFilter")
        require(facts["prop/DebugColor.R"] == "255" and facts["prop/DebugColor.G"] == "200", "Struct fields")
    elif name == "WBP_Fixture":
        require(any("PlayButton" in k for k in facts) and any("Theirs title" in v for v in facts.values()), "Widget tree")
    elif name == "ABP_Fixture":
        require(any("AlwaysUpdateSourcePose" in k and v == "True" for k, v in facts.items()), "Animation slot")
    elif name == "MI_Fixture":
        require(float(facts["param/ScalarParameterValues/Metallic"]) == 1, "Metallic")
        require(abs(float(facts["param/ScalarParameterValues/Roughness"]) - (0.7 if ours else 0.2)) < 0.0001, "Roughness")


class Lab:
    def __init__(self, args):
        args.output.mkdir(parents=True, exist_ok=True)
        self.root = Path(tempfile.mkdtemp(prefix="run-", dir=args.output.resolve()))
        print(self.root, flush=True)
        self.project = self.root / "GitOProbe.uproject"
        self.plugin = args.plugin.resolve(strict=True)
        self.bin = args.engine.resolve() / "Engine/Binaries/Win64"
        self.assets = self.root / "Content/GBMFixtures"
        self.fixtures = self.root / "Evidence/fixtures"
        self.ev = self.fixtures.parent
        self.assets.mkdir(parents=True)
        self.fixtures.mkdir(parents=True)
        self.results = {"cases": [], "commands": [], "status": "incomplete"}

    def save(self):
        (self.ev / "summary.json").write_text(json.dumps(self.results, indent=2), encoding="utf8")

    def git(self, *args, code=0):
        p = subprocess.run(["git", *args], cwd=self.root, capture_output=True, text=True,
                           timeout=90, env={**os.environ, "GIT_TERMINAL_PROMPT": "0"})
        require(p.returncode == code, f"git {args}: {p.stderr} {p.stdout}")
        return p.stdout

    def ue(self, label, *args, merge=False, expected=0):
        log = self.ev / (label + ".log")
        command = "GitBlueprintMerge" if merge else "GitBlueprintMergeTestCase"
        start = time.monotonic()
        p = subprocess.run([self.bin / "UnrealEditor-Cmd.exe", self.project,
                            "-run=" + command, "-PLUGIN=" + str(self.plugin), "-EnablePlugins=GitBlueprintMerge",
                            "-unattended", "-nullrhi", "-nosplash", "-nopause", "-NoP4", "-NoSound",
                            "-NoCrashDialog", "-abslog=" + str(log), *args],
                           timeout=240, creationflags=subprocess.CREATE_NO_WINDOW, cwd=self.root)
        self.results["commands"].append(dict(label=label, seconds=round(time.monotonic()-start, 2),
                                             expected=expected, exit=p.returncode))
        self.save()
        require(p.returncode == expected, f"{label} exit {p.returncode}, expected {expected}")
        require(log.is_file(), f"Missing log {label}")
        return log

    def setup(self):
        binary = self.plugin.parent / "Binaries/Win64"
        modules = read(binary / "UnrealEditor.modules")
        require(modules["BuildId"] == read(self.bin / "UnrealEditor.modules")["BuildId"], "Engine BuildId mismatch")
        dll = binary / modules["Modules"]["GitBlueprintMerge"]
        client = self.root.parent / "Client/SourceGit.dll"
        if not client.is_file():
            client = client.with_name("GitO.exe")
        if client.is_file():
            self.results["client_file"] = client.name
            self.results["client_sha256"] = digest(client)
            self.results["descriptor_sha256"] = digest(self.plugin)
        self.results.update(build_id=modules["BuildId"], dll=str(dll), sha256=digest(dll),
                            version=read(self.plugin)["VersionName"])
        self.project.write_text(json.dumps({"FileVersion": 3, "EngineAssociation": "5.8"}))
        (self.root / "Config").mkdir()
        (self.root / "Config/DefaultEngine.ini").write_text("[/Script/EngineSettings.GameMapsSettings]\nEditorStartupMap=/Engine/Maps/Entry\n")
        for group in ("DataFixtures", "BlueprintFixture", "WidgetFixture", "AnimFixture"):
            self.ue(group, "-" + group, "-OutDir=" + str(self.fixtures))
        self.git("init", "-b", "base")
        self.git("config", "--local", "core.hooksPath", str(self.root / ".git/hooks"))
        for key, val in (("user.name", "GitO Lab"), ("user.email", "probe@example.invalid"),
                         ("commit.gpgsign", "false"), ("rerere.enabled", "false")):
            self.git("config", "--local", key, val)
        self.git("lfs", "install", "--local")
        (self.root / ".gitattributes").write_text("*.uasset filter=lfs diff=lfs merge=lfs -text\n")
        (self.root / ".gitignore").write_text("Evidence/\nSaved/\nIntermediate/\nDerivedDataCache/\nBinaries/\n")
        for side in SIDES:
            if side != "Base":
                self.git("switch", "-c", side.lower(), "base")
            for name in GROUPS:
                shutil.copyfile(self.fixtures / f"{name}_{side}.uasset", self.assets / f"{name}.uasset")
            self.git("add", "--", "Content", "Config", self.project.name, ".gitattributes", ".gitignore")
            self.git("commit", "-m", side)
        self.git("switch", "ours")
        self.git("merge", "theirs", code=1)
        self.index = self.git("ls-files", "-u")
        require(len(self.index.splitlines()) == 3 * len(GROUPS), "Missing conflict stages")
        for name in GROUPS:
            rel = f"Content/GBMFixtures/{name}.uasset"
            stage_files = self.git("checkout-index", "--stage=all", "--temp", "--", rel).split("\t")[0].split()
            require(len(stage_files) == 3, rel)
            for stage, (file, side) in enumerate(zip(stage_files, SIDES), 1):
                path = self.root / file
                sha = digest(path)
                require(sha == digest(self.fixtures / f"{name}_{side}.uasset"), f"LFS fixture mismatch: {name} {side}")
                require("oid sha256:" + sha in self.git("show", f":{stage}:{rel}"), "Missing LFS pointer")
                path.replace(self.fixtures / f"{name}_{side}.uasset")
        # Loadable working files while retaining all three unmerged stages.
        self.git("checkout", "--ours", "--", "Content")
        require(self.git("ls-files", "-u") == self.index, "Index changed during setup")

    def scenario(self, name, side):
        label = f"{name}_{side}"
        folder = self.ev / label
        folder.mkdir()
        output = folder / f"{name}.uasset"
        report = folder / "report.json"
        args = [f"-{key}={self.fixtures / (name + '_' + key + '.uasset')}" for key in SIDES]
        if side == "partial":
            choices = folder / "choices.json"
            choices.write_text('{"0":"ours"}')
            args.append("-Choices=" + str(choices))
        elif side != "analysis":
            args.append("-Prefer=" + side)
        pending = side in ("analysis", "partial") and GROUPS[name] > 0
        self.ue(label, *args, "-Output=" + str(output), "-Report=" + str(report),
                "-PackageName=/Game/GBMFixtures/" + name, merge=True, expected=int(pending))
        result = read(report)
        require(result["protocol"] == 2 and result["asset"] == name, "Unexpected plugin report")
        require(len(result["conflicts"]) == GROUPS[name], "Conflict count changed")
        if name == "DA_ShiftFixture":
            require("Entire array" in result["conflicts"][0]["text"], "Missing whole-array warning")
        require(not result["problems"] and not result["leftOut"] and not result["unsupported"], "Incomplete merge")
        require(result["written"] == output.exists() == (not pending), "Unexpected output state")
        if pending:
            return
        require(result["summary"]["conflicts"] == 0, "Unresolved groups")
        require(result["changes"], "Missing change list")
        if GROUPS[name]:
            require(result["summary"]["resolved"] > 0, "No recorded decision")
        self.ue(label + "_validate", "-Validate=" + str(output), "-ExpectedAsset=" + name, merge=True)
        log = self.ue(label + "_dump", "-Dump=" + str(output))
        check_package(name, side, load_facts(log), result)

    def negative(self):
        path = self.ev / "Pointer.uasset"
        path.write_text(self.git("show", ":2:Content/GBMFixtures/BP_Fixture.uasset"))
        self.ue("reject_pointer", "-Validate=" + str(path), "-ExpectedAsset=BP_Fixture", merge=True, expected=4)
        self.ue("reject_name", "-Validate=" + str(self.fixtures / "BP_Fixture_Base.uasset"),
                "-ExpectedAsset=WrongName", merge=True, expected=4)

    def execute(self):
        try:
            self.setup()
            runs = [(n, choice) for n in GROUPS for choice in ("analysis", "ours", "theirs")]
            for name, side in runs + [("BP_Fixture", "partial"), ("invalid", "input")]:
                item = dict(asset=name, mode=side)
                try:
                    if name == "invalid":
                        self.negative()
                    else:
                        self.scenario(name, side)
                    item["status"] = "pass"
                except Exception as error:
                    item.update(status="fail", reason=str(error), traceback=traceback.format_exc())
                self.results["cases"].append(item)
                self.save()
                print(name, side, item["status"], flush=True)
            require(self.git("ls-files", "-u") == self.index, "Commandlets altered index")
            for name in GROUPS:
                require(digest(self.assets / (name + ".uasset")) == digest(self.fixtures / (name + "_Ours.uasset")),
                        f"Commandlets overwrote working package {name}")
            require(all(x["status"] == "pass" for x in self.results["cases"]), "Regression failures")
            self.results["status"] = "pass"
        except Exception as error:
            self.results.update(status="fail", error=str(error))
            raise
        finally:
            self.save()
            table = ["# GitO Unreal regression", "", "Status **" + self.results["status"] + "**",
                     "", "| Asset | Mode | Result | Detail |", "|---|---|---|---|"]
            for r in self.results["cases"]:
                detail = r.get("reason", "").replace("|", "/").replace("\n", " ")
                table.append(f"| {r['asset']} | {r['mode']} | {r['status']} | {detail} |")
            table += ["", self.results.get("error", ""), "", "See summary.json for plugin identity, command times and exit codes."]
            (self.ev / "summary.md").write_text("\n".join(table), encoding="utf8")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--plugin", type=Path, required=True, help="Path to the staged GitBlueprintMerge.uplugin")
    cli.add_argument("--engine", type=Path, default=Path("C:/Program Files/Epic Games/UE_5.8"))
    cli.add_argument("--output", type=Path, default=Path("C:/UnrealTest/GitORegression"))
    Lab(cli.parse_args()).execute()
