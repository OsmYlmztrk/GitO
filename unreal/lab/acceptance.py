"""Collect release evidence for one isolated client. Never deploy or launch an editor."""
import argparse
import json
from pathlib import Path
from regression import GROUPS, digest, read, require

CHECKS = {
    "shutdown": "Kaydet, iptal et ve pencereyi kapat. Editör temiz çıkmalı.",
    "failed_exit": "Hatalı çıkışta index ve çalışma dosyası değişmemeli.",
    "array": "Her iki seçimde bağımsız dizi alanları korunmalı.",
    "native": "Yerleşik pencerede boş çıktı, onay ve ret ayrı ayrı kontrol edilmeli.",
    "recovery": "Geri yükleme yedek almalı ve index aynı kalmalı.",
    "io": "Disk, izin, kilit, eksik LFS ve eşzamanlı kayıt hataları kayıp yaratmamalı.",
    "dependencies": "Gerçek proje bağımlılıkları yüklenmeli ve PIE çalışmalı.",
    "install": "Temiz kurulum ve paketli DLL kimliği doğrulanmalı.",
    "aot": "AOT istemcisiyle aynı eklenti ve kritik akışlar doğrulanmalı.",
}


def evaluate(run):
    ev = run / "Evidence"
    summary = read(ev / "summary.json")
    plugin = run.parent / "Client/UnrealPlugins/5.8/GitBlueprintMerge"
    binary = plugin / "Binaries/Win64"
    dll = binary / "UnrealEditor-GitBlueprintMerge.dll"
    require(Path(summary["dll"]).resolve() == dll.resolve(), "Unexpected client path")
    require(summary["sha256"] == digest(dll), "DLL changed since regression")
    require(summary["build_id"] == read(binary / "UnrealEditor.modules")["BuildId"], "BuildId mismatch")
    require(summary["version"] == read(plugin / "GitBlueprintMerge.uplugin")["VersionName"], "Version mismatch")
    expected = {(n, mode) for n in GROUPS for mode in ("analysis", "ours", "theirs")}
    expected.update({("BP_Fixture", "partial"), ("invalid", "input")})
    cases = summary["cases"]
    require(summary["status"] == "pass" and len(cases) == len(expected) and
            {(c["asset"], c["mode"]) for c in cases if c["status"] == "pass"} == expected,
            "Incomplete or failed regression")
    require(summary["commands"] and all(c["expected"] == c["exit"] for c in summary["commands"]),
            "Unexpected commandlet exit")
    client = summary.get("client_file", "SourceGit.dll")
    require(client in ("GitO.exe", "SourceGit.dll"), "Unexpected client filename")
    identity = {"run":run.name, "dll":digest(dll), "client":digest(run.parent / "Client" / client),
                "descriptor":digest(plugin / "GitBlueprintMerge.uplugin"), "summary":digest(ev / "summary.json")}
    require(summary["client_sha256"] == identity["client"] and
            summary["descriptor_sha256"] == identity["descriptor"], "Client or descriptor changed since regression")
    form = ev / "acceptance.json"
    if not form.exists():
        template = {k:dict(task=v, status="pending", evidence="", notes="") for k,v in CHECKS.items()}
        with form.open("x", encoding="utf8") as f:
            json.dump(dict(identity=identity, checks=template), f, ensure_ascii=False, indent=2)
    record = read(form)
    require(record["identity"] == identity, "Evidence belongs to a different build or run")
    pending, files = [], {}
    for key in CHECKS:
        item = record["checks"][key]
        require(item["status"] in ("pass", "pending"), f"Failed or invalid live check: {key}")
        path = (ev / item["evidence"]).resolve()
        if (item["status"] != "pass" or not item["notes"].strip() or
                not path.is_relative_to(ev.resolve()) or not path.is_file() or
                path.name in ("acceptance.json","release.json","summary.json") or path.stat().st_size == 0):
            pending.append(key)
        else:
            files[key] = digest(path)
    return dict(identity=identity, pending=pending, evidence=files,
                status="pending" if pending else "review-ready")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("run", type=Path)
    run = cli.parse_args().run.resolve(strict=True)
    target = run / "Evidence/release.json"
    try:
        result = evaluate(run)
    except Exception as error:
        result = dict(status="blocked", reason=str(error))
    target.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf8")
    print(target, result["status"])
    raise SystemExit({"review-ready":0, "pending":2, "blocked":1}[result["status"]])
