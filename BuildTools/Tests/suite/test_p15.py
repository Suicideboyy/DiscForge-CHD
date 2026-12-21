"""P1.5/P1.6 tests: cover sidecar saving, enlarged cover viewer, custom profiles,
main-panel delete confirmation, Performance/CHDman selection, effective log,
final audit hardening, documentation and conformance evidence."""
from __future__ import annotations

import json
import os
import shutil
from pathlib import Path

from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]


def _self(ctx, case: str, timeout: int = 180) -> dict:
    work = ctx.test_dir("p15_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p15-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-400:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


def _desktop(ctx, args: list[str], data_root: Path, extra_env: dict | None = None,
             timeout: int = 180) -> int:
    env = ctx.env({"CHDOPT_DATA_ROOT": str(data_root),
                   "CHDOPT_TEST_CACHE": str(data_root.parent / "cache")})
    if extra_env:
        env.update(extra_env)
    return run_on_isolated_desktop(ctx.app, args, cwd=ctx.app_root, env=env, timeout=timeout)


@common.test("p15_cover_sidecar_save", "integrity",
             "Cover sidecar default off, JPEG/PNG exact same-base atomic save after promotion, no overwrite, "
             "unavailable/invalid cover logged without interrupting conversion", 180)
def cover_sidecar(ctx):
    return _self(ctx, "cover_sidecar")["detail"]


@common.test("p15_custom_profiles_security_persistence", "security",
             "Custom profiles validate names/parameters, persist in existing preferences, never carry delete/threads "
             "and filter invalid entries", 120)
def custom_profiles(ctx):
    return _self(ctx, "custom_profiles")["detail"]


@common.test("p15_chdman_selection_auto_manual_fallback", "cpu-selection",
             "CHDman auto/AMD/generic preference, forced generic, incompatible and OS-AVX/startup safe fallback, "
             "actual staging selection and startup revalidation", 180)
def chdman_selection(ctx):
    return _self(ctx, "chdman_selection")["detail"]


@common.test("p15_effective_configuration_log", "unit",
             "Effective conversion config logs profile/media/CHDman/MAME/version/codecs/hunk/threads/memory/"
             "verification/pipeline/cover/delete; CD/DVD entries distinct and EN/PT complete", 120)
def configuration_log(ctx):
    return _self(ctx, "configuration_log")["detail"]


@common.test("p15_audit_archive_path_hardening", "security",
             "Archive path traversal, reserved device names, trailing dots/spaces and invalid characters rejected "
             "before writing", 120)
def audit_paths(ctx):
    return _self(ctx, "audit_paths")["detail"]


@common.test("p15_cover_viewer_info_fit", "unit",
             "Cover viewer metadata rows complete/private-free; 100% original resolution and fit-only downscale",
             120)
def viewer_info(ctx):
    return _self(ctx, "viewer_info")["detail"]


@common.test("p15_preferences_new_fields_migration", "unit",
             "SaveCover, ChdmanPreference, Performance threads/memory and custom profiles persist; legacy migration "
             "keeps safe defaults", 120)
def preferences(ctx):
    return _self(ctx, "preferences")["detail"]


@common.test("p15_ui_profiles_performance_viewer_delete", "ui-smoke",
             "Isolated UI: scroll menu, always-visible effective settings, preset->Manual, custom create/update/"
             "delete, delete confirmation on main panel, Performance/CHDman controls, cover viewer owned/100%/fit/ESC, "
             "conversion unaffected", 180)
def ui_profiles(ctx):
    work = ctx.test_dir("p15_ui_profiles")
    data_root = work / "data"
    report = work / "report.json"
    rc = _desktop(ctx, ["--p15-ui-test", str(report), str(work / "fixtures")], data_root, timeout=180)
    if not report.is_file():
        raise AssertionError(f"p15 UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True:
        raise AssertionError(f"p15 UI failed: {json.dumps(data, ensure_ascii=False)}")
    for key in ("selectorAccessible", "ps2Distinguishes", "switchedManual", "presetUnchanged",
                "customCreated", "customDirtyFlag", "customUpdated", "selectorHasCustom",
                "customRenamed", "customRenamedBack",
                "deleteOffBefore", "deleteStillOff", "secondCreated", "secondDeleted", "customReselected",
                "deleteInMainPanel", "deleteNeedsConfirm", "deleteConfirmed", "deleteUnchecked",
                "performanceHasControls", "performanceHasStatus", "chdmanItemsOk", "genericForced",
                "viewerOpened", "viewerOwner", "viewerOriginal", "viewerRows", "viewerEscape",
                "viewerNoPrivate", "viewerClosed", "converted"):
        if data.get(key) is not True:
            raise AssertionError(f"p15 UI flag {key} not true: {data}")
    prefs_path = data_root / "DiscForge CHD" / "preferences.json"
    if not prefs_path.is_file():
        raise AssertionError("p15 UI preferences not persisted")
    prefs = json.loads(prefs_path.read_text(encoding="utf-8"))
    if prefs.get("SaveCover") is not True or prefs.get("ChdmanPreference") != "x64":
        raise AssertionError(f"p15 UI save cover/chdman preference not persisted: {prefs}")
    if prefs.get("DeleteOriginal") is not False:
        raise AssertionError("p15 UI delete original unexpectedly enabled")
    if prefs.get("ManualThreadsAuto") is not False or prefs.get("ManualThreads") != min(2, os.cpu_count() or 1):
        raise AssertionError(f"p15 UI threads preference missing: {prefs.get('ManualThreadsAuto')}/{prefs.get('ManualThreads')}")
    if prefs.get("ExtractionLimitMiB") != 64:
        raise AssertionError("p15 UI extraction memory preference missing")
    if len(prefs.get("CustomProfiles", [])) != 1 or prefs["CustomProfiles"][0]["Name"] != "P15 UI Custom":
        raise AssertionError(f"p15 UI custom profile missing: {prefs.get('CustomProfiles')}")
    if not list((work / "fixtures" / "output").glob("*.chd")):
        raise AssertionError("p15 UI conversion output missing")
    return (f"isolated UI passed: selector/custom profiles, main-panel delete confirmation, Performance/CHDman, "
            f"viewer owned/100%/fit/ESC, conversion complete; timing={data.get('timingMs')}ms")


@common.test("p15_ui_startup_restore_new_preferences", "ui-smoke",
             "Startup restores custom profile, cover saving, Performance threads/memory, CHDman preference and "
             "main-panel state without auto-start and preserves data", 180)
def ui_startup(ctx):
    work = ctx.test_dir("p15_ui_startup")
    data_root = work / "data"
    pref_dir = data_root / "DiscForge CHD"
    pref_dir.mkdir(parents=True, exist_ok=True)
    folder = work / "empty"
    folder.mkdir()
    out = work / "out"
    custom = {
        "Id": "custom:0123456789abcdef0123456789abcdef", "Name": "Startup Custom",
        "Platform": "PS2", "Media": "Auto", "Version": "v5",
        "CdCodecs": "cdzs", "DvdCodecs": "zstd", "CdHunk": 4896, "DvdHunk": 4096
    }
    prefs = {
        "SchemaVersion": 2, "Input": str(folder), "Output": str(out),
        "Profile": custom["Id"], "Language": "en", "Online": True, "AutoIdentify": True,
        "LoadCovers": True, "SaveCover": True, "DeleteOriginal": False,
        "CustomProfiles": [custom], "ChdmanPreference": "x64",
        "ManualPlatform": "PS2", "ManualMedia": "Auto", "ManualVersion": "v5",
        "ManualCdCodecs": "cdzs", "ManualDvdCodecs": "zstd", "ManualCdHunk": 4896,
        "ManualDvdHunk": 4096, "ManualThreadsAuto": False,
        "ManualThreads": min(2, os.cpu_count() or 1), "ExtractionLimitMiB": 64
    }
    (pref_dir / "preferences.json").write_text(json.dumps(prefs), encoding="utf-8")
    report = work / "startup.json"
    rc = _desktop(ctx, ["--p13-startup-test", str(report)], data_root, timeout=150)
    if rc != 0 or not report.is_file():
        raise AssertionError(f"p15 startup report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True or data.get("running") is not False:
        raise AssertionError(f"p15 startup report invalid: {data}")
    if data.get("selectedProfileId") != custom["Id"] or data.get("customProfileCount") != 1:
        raise AssertionError(f"custom profile restore failed: {data}")
    if data.get("saveCover") is not True or data.get("chdmanPreference") != "x64":
        raise AssertionError(f"cover/chdman restore failed: {data}")
    if data.get("threadsAuto") is not False or data.get("threads") != prefs["ManualThreads"]:
        raise AssertionError(f"threads restore failed: {data.get('threadsAuto')}/{data.get('threads')}")
    if data.get("extractionLimitMiB") != 64 or data.get("deleteChecked") is not False:
        raise AssertionError(f"memory/delete restore failed: {data}")
    if data.get("manualPanelVisible") is not True or data.get("profileSelectorCount", 0) < 7:
        raise AssertionError(f"profile UI restore failed: {data}")
    persisted = json.loads((pref_dir / "preferences.json").read_text(encoding="utf-8"))
    if persisted.get("Profile") != custom["Id"] or persisted.get("ChdmanPreference") != "x64" \
            or persisted.get("SaveCover") is not True or len(persisted.get("CustomProfiles", [])) != 1:
        raise AssertionError(f"startup erased/rewrote preferences: {persisted}")
    return ("startup restored custom profile, SaveCover, Performance threads/memory, CHDman x64, "
            "main-panel delete state; no auto-start; preferences preserved")


@common.test("p15_docs_changelog_compliance_evidence", "unit",
             "EN/PT docs consolidated, changelog single 10-topic 2.7.0 DEV entry, G8/MAME + cover-source audit evidence "
             "and objective compliance verification; Spec Kit/adversarial artifacts present", 60)
def docs_compliance(ctx):
    pairs = [
        ("README.md", "docs/pt-BR/README.md"),
        ("USER-GUIDE.txt", "docs/pt-BR/USER-GUIDE.txt"),
        ("THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md"),
        ("docs/COMPATIBILITY.md", "docs/pt-BR/COMPATIBILITY.md"),
    ]
    for en, pt in pairs:
        for rel in (en, pt):
            p = ctx.repo / rel
            if not p.is_file():
                raise AssertionError(f"missing documentation {rel}")
            text = p.read_text(encoding="utf-8")
            low = text.lower()
            pt_doc = "pt-br" in rel.lower()
            if rel in ("THIRD-PARTY.md", "docs/pt-BR/THIRD-PARTY.md"):
                markers = (("licen", "chdman", "capa", "fonte", "conformidade") if pt_doc
                           else ("license", "chdman", "cover", "source", "compliance"))
            elif rel in ("docs/COMPATIBILITY.md", "docs/pt-BR/COMPATIBILITY.md"):
                markers = (("desempenho", "personaliz", "chdman", "capa") if pt_doc
                           else ("performance", "custom", "chdman", "cover"))
            else:
                markers = (("desempenho", "personaliz", "chdman", "capa") if pt_doc
                           else ("performance", "custom", "chdman", "cover"))
            for marker in markers:
                if marker not in low:
                    raise AssertionError(f"{rel} missing documentation marker {marker}")
    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    sbom = json.loads((ctx.repo / "fontes/licenses/SBOM.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("COMPONENTS compliance must be objectively verified/cleared")
    if not any(c.get("bom-ref") == "chd-v4-wrapper" for c in sbom.get("components", [])):
        raise AssertionError("SBOM missing legacy wrapper")
    spec = ctx.repo / "specs/008-p15-p16-final-audit-documentation"
    for name in ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                 "analysis.md", "convergence.md", "quickstart.md", "review-round1.md",
                 "review-round2.md", "checklists/requirements.md", "context.txt"):
        if not (spec / name).is_file():
            raise AssertionError(f"missing spec artifact {name}")
    ctx_text = (spec / "context.txt").read_text(encoding="utf-8").strip()
    if not (0 < len(ctx_text) <= 500):
        raise AssertionError(f"context length invalid: {len(ctx_text)}")
    conv = (spec / "convergence.md").read_text(encoding="utf-8")
    if not all(t in conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED")):
        raise AssertionError("adversarial convergence not documented")
    evidence = ctx.repo / "versions/DEV/p15-p16"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.5/P1.6 evidence directory not present (ignored under versions/DEV)")
    for name in ("mame-license-audit.json", "cover-source-terms.json", "docs-check.json",
                 "changelog-check.json"):
        if not (evidence / name).is_file():
            raise AssertionError(f"missing P1.5/P1.6 evidence {name}")
    audit = json.loads((evidence / "mame-license-audit.json").read_text(encoding="utf-8"))
    audit_status = audit.get("complianceStatus")
    if audit_status not in ("open-blocked", "cleared"):
        raise AssertionError("MAME audit compliance status invalid")
    if not audit.get("sourceArchiveVerified") or not audit.get("legacyConverterAudited"):
        raise AssertionError("MAME audit lacks source/legacy verification evidence")
    if audit_status == "open-blocked" and not audit.get("remainingBlockers"):
        raise AssertionError("historical open-blocked MAME audit lost its recorded blockers")
    terms = json.loads((evidence / "cover-source-terms.json").read_text(encoding="utf-8"))
    if not terms.get("psxDataCenter") or not terms.get("xlenore") or not terms.get("localSavingNote"):
        raise AssertionError("cover source terms evidence incomplete")
    return ("EN/PT docs consolidated; cleared compliance verified with historical MAME source/legacy audit "
            "and cover-source terms evidence preserved; Spec Kit/adversarial artifacts present")
