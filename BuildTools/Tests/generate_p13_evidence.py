#!/usr/bin/env python3
"""Generate P1.3/P1.4 local evidence under versions/DEV/p13-p14 without touching p101 evidence."""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]


def run(case: str, app: Path, work: Path, cache: Path, data: Path) -> dict:
    out = work / f"{case}.json"
    env = os.environ.copy()
    env["CHDOPT_TEST_CACHE"] = str(cache)
    env["CHDOPT_DATA_ROOT"] = str(data)
    cp = subprocess.run([str(app), "--p13-test", case, str(out)], env=env,
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=180)
    if not out.is_file():
        raise RuntimeError(f"{case}: missing report rc={cp.returncode} {cp.stderr[-300:]}")
    data_json = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data_json.get("passed") is not True:
        raise RuntimeError(f"{case}: failed {data_json.get('detail')}")
    return data_json


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    ap.add_argument("--out", default=str(REPO / "versions/DEV/p13-p14"))
    args = ap.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="p13-evidence-"))
    cache = work / "cache"
    data = work / "data"
    cache.mkdir(); data.mkdir()
    cases = ["early_metadata", "cancel_extraction", "cancel_prefetch", "cancel_encoding",
             "cancel_verify", "cancel_post_verify", "preferences_restore", "changelog",
             "settings_translations", "profile_notes"]
    results = {c: run(c, app, work, cache, data) for c in cases}
    # Profiles catalog for matrix evidence.
    profiles_path = work / "profiles.json"
    env = os.environ.copy(); env["CHDOPT_TEST_CACHE"] = str(cache); env["CHDOPT_DATA_ROOT"] = str(data)
    cp = subprocess.run([str(app), "--p10-test", "profiles", str(profiles_path)], env=env,
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
    profiles = json.loads(profiles_path.read_text(encoding="utf-8")).get("profiles", []) if profiles_path.is_file() else []
    generated = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())

    cancel_cases = {name: {k: v for k, v in results[name].items() if k in ("passed", "detail", "metrics")}
                    for name in ("cancel_extraction", "cancel_prefetch", "cancel_encoding",
                                 "cancel_verify", "cancel_post_verify")}
    (out / "cancel-metrics.json").write_text(json.dumps({
        "phase": "P1.3+P1.4", "generatedAt": generated, "cases": cancel_cases,
        "note": "Latencies are measured around Engine.CancelNow() on the reporting thread; UI responsiveness/close/restart metrics are in suite-report.json (p13_ui_*)."
    }, indent=2), encoding="utf-8")

    early = {"phase": "P1.3+P1.4", "generatedAt": generated,
             "timestampTest": {k: v for k, v in results["early_metadata"].items()
                               if k in ("passed", "detail", "metrics")}}
    live_path = out / "metadata-during-extraction.json"
    if live_path.is_file():
        early["liveUiEvidence"] = json.loads(live_path.read_text(encoding="utf-8"))
        early["liveUiEvidence"]["screenshot"] = str(out / "metadata-during-extraction.png")
    (out / "early-metadata-evidence.json").write_text(json.dumps(early, indent=2), encoding="utf-8")

    changelog_raw = json.loads((REPO / "fontes/Assets/changelog.json").read_text(encoding="utf-8"))
    dev_entries = {}
    for lang, lines in changelog_raw.items():
        start = next((i for i, l in enumerate(lines) if l.startswith("2.7.0 DEV")), -1)
        entry = []
        if start >= 0:
            for i in range(start, len(lines)):
                if i > start and (lines[i].startswith("2.7.0 — ") or lines[i].startswith("2.7.0 DEV")):
                    break
                entry.append(lines[i])
        dev_entries[lang] = {"title": entry[0] if entry else "", "topics": [l for l in entry if l.startswith("• ")]}
    (out / "changelog-check.json").write_text(json.dumps({
        "phase": "P1.3+P1.4", "generatedAt": generated, "test": results["changelog"],
        "entries": {k: {"title": v["title"], "topicCount": len(v["topics"]), "topics": v["topics"]}
                    for k, v in dev_entries.items()}
    }, indent=2, ensure_ascii=False), encoding="utf-8")

    matrix = {
        "phase": "P1.3+P1.4", "generatedAt": generated,
        "emulatorsOnHostReadOnly": {
            "DuckStation": {"version": "0.1.13207", "runtimeExecuted": False,
                            "evidence": "Documented (libchdr source includes zlib/LZMA/FLAC/Zstd and CD codecs)"},
            "PCSX2": {"version": "2.9.226", "runtimeExecuted": False,
                      "evidence": "Documented (libchdr source includes v5 codecs and CD/DVD reader)"},
            "RetroArch": {"runtimeExecuted": False,
                          "evidence": "Documented (libchdr/RetroArch docs; codec build options matter)"}
        },
        "evidenceCategories": ["Tested locally (chdman 0.289 create/verify/info/extract)",
                               "Documented (official source/docs)",
                               "Unknown/partial (older readers/firmware/manual combinations)"],
        "note": "chdman verify is integrity validation, not emulator runtime validation; no BIOS/commercial games downloaded.",
        "profiles": profiles,
        "docs": ["docs/COMPATIBILITY.md", "docs/pt-BR/COMPATIBILITY.md"]
    }
    (out / "compatibility-matrix.json").write_text(json.dumps(matrix, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"P13_EVIDENCE_OK out={out} cases={len(results)} profiles={len(profiles)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
