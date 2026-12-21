"""P1.6.1 tests: simplified profiles dialog/single button, pre-conversion archive
identification and cover loading while idle (mock transport), rapid switch,
offline, compression panel expand/collapse/layout and documentation/evidence."""
from __future__ import annotations

import json
import os
import shutil
from pathlib import Path

from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]
import sys
sys.path.insert(0, str(REPO / "BuildTools/Tests"))
import p161_fixtures  # noqa: E402


def _self(ctx, case: str, timeout: int = 180) -> dict:
    work = ctx.test_dir("p161_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p161-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-500:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


def _desktop(ctx, args: list[str], data_root: Path, extra_env: dict | None = None,
             timeout: int = 240) -> int:
    env = ctx.env({"CHDOPT_DATA_ROOT": str(data_root),
                   "CHDOPT_TEST_CACHE": str(data_root.parent / "cache")})
    if extra_env:
        env.update(extra_env)
    return run_on_isolated_desktop(ctx.app, args, cwd=ctx.app_root, env=env, timeout=timeout)


def _tree(root: Path) -> dict:
    result = {}
    if root.exists():
        for p in sorted(root.rglob("*")):
            if p.is_file():
                result[p.relative_to(root).as_posix()] = common.sha256(p)
    return result


@common.test("p161_archive_probe_self", "integration",
             "ZIP archive quick names/serials/title/region + bounded partial header (ISO/CUE/RAW/no-header) "
             "without extraction or online requests", 180)
def archive_probe(ctx):
    return _self(ctx, "archive_probe")["detail"]


@common.test("p161_metadata_region_fallback_self", "security",
             "Title/platform/region fallback lookup prioritizes region, approximate stays unconfirmed and "
             "region-aware cache key works", 120)
def metadata_fallback(ctx):
    return _self(ctx, "metadata_region_fallback")["detail"]


@common.test("p161_layout_preferences_self", "unit",
             "Compression options expanded/collapsed persists; legacy defaults expanded; existing custom "
             "profiles preserved", 120)
def layout_prefs(ctx):
    return _self(ctx, "layout_preferences")["detail"]


@common.test("p161_ui_idle_identification_profiles_layout", "ui-smoke",
             "Isolated idle UI: archive/mock online identification+cover without encode, rapid switch cancels "
             "old lookup, title fallback/approximate, internal-name serial, CUE, offline, single Save profile "
             "dialog/update/delete/custom preservation, expand/collapse/internal scroll/no overlap at sizes",
             300)
def ui_idle(ctx):
    work = ctx.test_dir("p161_ui_idle")
    fixtures = p161_fixtures.build_ui_fixtures(work / "fixtures")
    data_root = work / "data"
    p161_fixtures.write_preferences(data_root)
    shots = work / "shots"
    report = work / "report.json"
    before = _tree(fixtures)
    output_dir = work / "p161-output"
    if output_dir.exists():
        shutil.rmtree(output_dir)
    rc = _desktop(ctx, ["--p161-ui-test", str(report), str(fixtures), str(shots)], data_root,
                  timeout=260)
    if not report.is_file():
        raise AssertionError(f"p161 UI report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True:
        raise AssertionError(f"p161 UI failed: {json.dumps(data, ensure_ascii=False)[:4000]}")
    flags = (
        "arcOneSelected", "boundedInitialRequests", "arcOneLocal", "arcOneFacts",
        "noEncodeIdle", "noEncodeLog", "noEncodeSelection", "slowSelected",
        "slowRequestStarted", "twoSelected", "twoIdentified", "twoStillCurrent", "slowCancelled",
        "fallbackSelected", "fallbackIdentified", "fallbackRegion", "fallbackTitleIndexUsed",
        "approxSelected", "approxFlagged", "approxNotConfirmed", "nameSelected", "nameIdentified",
        "nameSerialFromEntry", "cueSelected", "cueIdentified", "cueLocal", "offlineSelected",
        "offlineIdentified", "offlineNoCover", "legacyPreservedBefore", "saveButtonBesideSelector",
        "dialogAsksName", "presetEditManual", "customCreated", "customDialogHasUpdateAndDelete",
        "customDirtyBeforeUpdate", "customUpdated", "customRenamed", "secondCreated",
        "secondDeleted", "presetNeverOverwritten", "legacyPreservedAfter", "layoutAtAllSizes",
        "internalScrollNeeded", "scrollWorks", "collapsedState", "collapsedPersisted",
        "toggleLabelCollapsed", "expandedAgain",
    )
    for key in flags:
        if data.get(key) is not True:
            raise AssertionError(f"p161 UI flag {key} not true: {data.get(key)} value={data.get(key)!r}")
    if data.get("requestsAfterIdle", 99) > 5 or data.get("queueCount", 0) < 15:
        raise AssertionError(f"initial idle requests not bounded: requests={data.get('requestsAfterIdle')} "
                             f"queue={data.get('queueCount')}")
    if not data.get("sizeDetails") or len(data["sizeDetails"]) < 4:
        raise AssertionError(f"layout size details missing: {data.get('sizeDetails')}")
    if _tree(fixtures) != before or (fixtures / "temp").exists():
        raise AssertionError("selection identification modified/extracted fixture archives")
    if output_dir.exists() and list(output_dir.glob("*.chd")):
        raise AssertionError("idle identification started a conversion/output")
    shot_files = sorted(shots.glob("*.png")) if shots.exists() else []
    if len(shot_files) < 7 or any(p.stat().st_size < 5000 for p in shot_files):
        raise AssertionError(f"p161 screenshots missing/empty: {[p.name for p in shot_files]}")
    for p in shot_files:
        if p.read_bytes()[:8] != b"\x89PNG\r\n\x1a\n":
            raise AssertionError(f"invalid screenshot PNG: {p.name}")
    prefs_path = data_root / "DiscForge CHD" / "preferences.json"
    prefs = json.loads(prefs_path.read_text(encoding="utf-8"))
    names = [c.get("Name") for c in prefs.get("CustomProfiles", [])]
    if "Legacy Kept" not in names or "P161 Custom Renamed" not in names or "P161 Delete Me" in names:
        raise AssertionError(f"custom profiles persistence mismatch: {names}")
    renamed = next(c for c in prefs["CustomProfiles"] if c["Name"] == "P161 Custom Renamed")
    if renamed.get("CdHunk") != 7344 or prefs.get("CompressionOptionsExpanded") is not True:
        raise AssertionError(f"custom profile/layout persistence mismatch: {renamed} / {prefs.get('CompressionOptionsExpanded')}")
    return (f"idle UI passed: queue={data['queueCount']} initialRequests={data['requestsAfterIdle']} "
            f"rapidCancelled={data.get('slowCancelled')} noEncode/offline/fallback/approx/cue OK; "
            f"single Save profile+preserved legacy; expanded/collapsed scroll; {len(shot_files)} screenshots; "
            f"timing={data.get('timingMs')}ms")


@common.test("p161_ui_startup_collapsed_profile_preserved", "ui-smoke",
             "Startup restores collapsed compression options and preserved custom profile without auto-start",
             180)
def ui_startup_collapsed(ctx):
    work = ctx.test_dir("p161_ui_startup")
    data_root = work / "data"
    folder = work / "empty"
    folder.mkdir()
    out = work / "out"
    out.mkdir()
    prefs_path = p161_fixtures.write_preferences(data_root, collapsed=False)
    prefs = json.loads(prefs_path.read_text(encoding="utf-8"))
    prefs["Input"] = str(folder)
    prefs["Output"] = str(out)
    prefs_path.write_text(json.dumps(prefs, indent=2), encoding="utf-8")
    report = work / "startup.json"
    rc = _desktop(ctx, ["--p13-startup-test", str(report)], data_root, timeout=150)
    if rc != 0 or not report.is_file():
        raise AssertionError(f"p161 startup report missing rc={rc}")
    data = json.loads(report.read_text(encoding="utf-8"))
    if data.get("passed") is not True or data.get("running") is not False:
        raise AssertionError(f"p161 startup report invalid: {data}")
    if data.get("compressionOptionsExpanded") is not False or data.get("manualPanelVisible") is not False:
        raise AssertionError(f"collapsed compression options not restored: {data}")
    if data.get("customProfileCount") != 1 or "Legacy Kept" not in data.get("customProfileNames", []):
        raise AssertionError(f"existing custom profile not restored: {data}")
    persisted = json.loads(prefs_path.read_text(encoding="utf-8"))
    if persisted.get("CompressionOptionsExpanded") is not False \
            or [c.get("Name") for c in persisted.get("CustomProfiles", [])] != ["Legacy Kept"]:
        raise AssertionError(f"startup altered collapsed/custom preferences: {persisted}")
    return "startup restored collapsed panel + preserved Legacy Kept custom profile; no auto-start"


@common.test("p161_docs_changelog_evidence", "unit",
             "EN/PT docs updated for P1.6.1, changelog single 10-topic 2.7.0 DEV entry, evidence p161 + "
             "Spec Kit/adversarial artifacts with compliance blockers preserved", 60)
def docs_evidence(ctx):
    for rel, markers in {
        "README.md": ("save profile", "zip/7z/rar", "show/hide compression options", "internal scrolling"),
        "docs/pt-BR/README.md": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão", "rolagem interna"),
        "USER-GUIDE.txt": ("save profile", "zip/7z/rar", "show/hide compression options", "bounded partial header"),
        "docs/pt-BR/USER-GUIDE.txt": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão", "leitura parcial limitada"),
    }.items():
        p = ctx.repo / rel
        if not p.is_file():
            raise AssertionError(f"missing documentation {rel}")
        low = p.read_text(encoding="utf-8").lower()
        for marker in markers:
            if marker not in low:
                raise AssertionError(f"{rel} missing P1.6.1 documentation marker: {marker}")
    comp = json.loads((ctx.repo / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    if comp.get("complianceStatus") != "cleared":
        raise AssertionError("compliance status is not objectively cleared")
    spec = ctx.repo / "specs/009-p161-profiles-layout-identification"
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
    evidence = ctx.repo / "versions/DEV/p161"
    if not evidence.is_dir():
        raise common.TestBlocked("local P1.6.1 evidence directory not present (ignored under versions/DEV)")
    for name in ("mame-license-audit.json", "cover-source-terms.json", "docs-check.json",
                 "changelog-check.json", "ui-evidence.json", "evidence-manifest.json"):
        if not (evidence / name).is_file():
            raise AssertionError(f"missing P1.6.1 evidence {name}")
    audit = json.loads((evidence / "mame-license-audit.json").read_text(encoding="utf-8"))
    audit_status = audit.get("complianceStatus")
    if audit_status not in ("open-blocked", "cleared") or not audit.get("sourceArchiveVerified") \
            or not audit.get("legacyConverterAudited"):
        raise AssertionError("P1.6.1 MAME audit incomplete or status invalid")
    if audit_status == "open-blocked" and not audit.get("remainingBlockers"):
        raise AssertionError("P1.6.1 historical open-blocked audit lost blockers")
    terms = json.loads((evidence / "cover-source-terms.json").read_text(encoding="utf-8"))
    if not isinstance(terms.get("openBlocked"), bool) or not terms.get("localSavingNote"):
        raise AssertionError("cover terms evidence incomplete")
    cl = json.loads((evidence / "changelog-check.json").read_text(encoding="utf-8"))
    if cl.get("passed") is not True or len(cl.get("entries", {})) != 2 \
            or any(v.get("topicCount") != 10 for v in cl["entries"].values()):
        raise AssertionError(f"changelog evidence invalid: {cl}")
    return "P1.6.1 docs/changelog/evidence/Spec Kit/adversarial convergence present; objective compliance cleared"
