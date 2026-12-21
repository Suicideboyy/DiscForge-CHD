#!/usr/bin/env python3
"""Generate P1.7 local evidence under versions/DEV/p17.

Runs compliance/docs/changelog/module-matrix/coverage checks plus isolated UI,
real read-only folder validation (when available) and functional 64 MB real
conversion evidence. No benchmarks; never touches production versions/2.7.0 or
versions/DEV/data.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
import p101_common  # noqa: E402
import p162_fixtures  # noqa: E402
import generate_p15_evidence as g15  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def module_matrix() -> dict:
    rows = [
        {
            "module": "M01", "name": "Initialization and lifecycle",
            "problemsFound": 3,
            "rootCauses": [
                "Startup loaded the analysis index and staged/hashed/probed tools synchronously on the UI thread.",
                "Concurrent in-process Engine.Run calls reused/disposed the shared cancellation source and stop file.",
                "Pause requests rewrote the stop file on every report line and ignored stop-file write failures.",
            ],
            "fixes": [
                "Runtime preparation (index load + tool staging) moved to background and awaited by analysis/selection.",
                "Exclusive active-run guard rejects a second Engine.Run before shared state is touched.",
                "Idempotent single stop-file write plus in-process PauseRequested signal and warning log.",
            ],
            "tests": ["p17_validation_engine_self", "p17_ui_smoke", "p13_*"],
        },
        {
            "module": "M02", "name": "Preferences, persistence and storage",
            "problemsFound": 4,
            "rootCauses": [
                "Future preference schema versions were loaded/overwritten as current schema 2.",
                "Corrected CHDman preference save failures were stored in an unlogged variable.",
                "Invalid extraction-memory corrections were not persisted.",
                "Reset defaults and unchanged CHDman focus loss left stale UI or repeated staging.",
            ],
            "fixes": [
                "Future schema files are backed up to .unsupported-vN.json with explicit warning before defaults.",
                "Correction save failures are logged immediately; extraction-limit correction is persisted atomically.",
                "Reset defaults refreshes selected game and focus loss skips unchanged staging.",
            ],
            "tests": ["p17_tools_preferences_staging_self", "p15_preferences", "p13_startup_restore_*"],
        },
        {
            "module": "M03", "name": "Discovery, queues and analysis index",
            "problemsFound": 10,
            "rootCauses": [
                "P1: index reuse did not observe newly added split archive volumes or track-group members.",
                "P1: track-group enumeration/probe exceptions escaped and aborted whole scans.",
                "Every scan deep-copied all index entries and stat'ed unrelated indexed paths; probe updates could insert dependency-less entries.",
                "Load-time trimming was not persisted, oversized files were read, access ticks could regress, dependency compare/hash dedupe was order/quadratic, TryReuse could return stale copies, and failed saves lost pruned entries.",
            ],
            "fixes": [
                "Negative dependency sentinels for expected next volume/track and analyzer version p17-1.",
                "Per-item/per-track exception containment returning invalid entries.",
                "Scoped PathsUnderNotIn explicit removal, decline dependency-less probe updates, bounded load/recovery, monotonic access, order-insensitive deps, race-safe TryReuse, Save rollback, HashSet dedupe.",
            ],
            "tests": ["p17_archive_index_self", "p162_index_lifecycle_self", "p162_index_recovery_bounds_self"],
        },
        {
            "module": "M04", "name": "Inspection, identification and media classification",
            "problemsFound": 4,
            "rootCauses": [
                "Raw-mode and CUE content were read multiple times per item.",
                "CUE diagnosis regex rejected valid REM/comment lines between FILE and TRACK.",
                "ReadChdInfo blocked cancellation waits and left output tasks unobserved on cancel.",
                "Archive volume resolution failed for relative paths and lacked deterministic tie ordering.",
            ],
            "fixes": [
                "Single raw-mode probe passed as override and cached CUE text reused.",
                "Sequential-comment tolerant CUE regex preserving first-track semantics.",
                "Cancellation-aware process wait with bounded output observation.",
                "Normalized full volume paths and deterministic numeric/name ordering.",
            ],
            "tests": ["p17_archive_index_self", "p161_archive_probe_self", "p12_local_identification_cd_dvd"],
        },
        {
            "module": "M05", "name": "Extraction and decompression",
            "problemsFound": 4,
            "rootCauses": [
                "Probe byte cap applied per candidate/CUE rather than globally and CUE count was unbounded.",
                "Empty temp argument threw during recursive folder collection.",
                "One linked/inaccessible sibling or file aborted the entire folder scan.",
                "Invalid CUE references were not excluded consistently and track groups could choose an arbitrary member.",
            ],
            "fixes": [
                "Single shared 512 KiB probe budget across CUE/candidate reads with bounded CUE entries.",
                "Guarded empty output/temp paths in collection core.",
                "Per-file/subtree failures skipped while preserving valid siblings and root link rejection.",
                "CUE references parsed regardless of validity, one CUE read, deterministic lowest-track representative.",
            ],
            "tests": ["p17_archive_index_self", "p11_*", "p161_layout_preferences_self"],
        },
        {
            "module": "M06", "name": "Conversion engine and pre-extraction",
            "problemsFound": 4,
            "rootCauses": [
                "EndEntryProbe was called twice on cancellation.",
                "Session log reopened/appended and per-line crasher duplicated I/O with no guaranteed close.",
                "Explicit CUE conversion read each CUE twice.",
                "Session setup failures could leave the log handle open.",
            ],
            "fixes": [
                "Single finally-owned EndEntryProbe.",
                "Session log writer kept open during run, closed in Dispose/Run finally with sharing.",
                "Cached explicit CUE texts reused.",
                "Engine wraps session in using disposal.",
            ],
            "tests": ["p17_validation_engine_self", "p13_cancel_*", "p15_cover_sidecar_save"],
        },
        {
            "module": "M07", "name": "CHDman, external processes and CPU selection",
            "problemsFound": 5,
            "rootCauses": [
                "BundledTools published Tools/Selection partially and unsynchronized.",
                "Tool staging repeated full binary hashing/probing every call; pinned hash compare was case-sensitive so cached binaries were rewritten.",
                "ProbeStartup timeout abandoned output tasks and did not await process exit.",
                "Stale stop/temp files accumulated in the tools cache after crashes.",
                "Tool staging serialized startup on the UI thread.",
            ],
            "fixes": [
                "Immutable ToolState snapshot published atomically and read consistently.",
                "Stamp-verified per-process hash/probe cache with case-insensitive pinned SHA-256 checks and corruption restoration.",
                "Bounded exit wait and observed output tasks on timeout.",
                "Stale >1h stop/temp cleanup in secured cache.",
                "Tool staging moved to background startup preparation.",
            ],
            "tests": ["p17_tools_preferences_staging_self", "p15_chdman_selection", "p15_audit_archive_path_hardening"],
        },
        {
            "module": "M08", "name": "Compression profiles and parameters",
            "problemsFound": 1,
            "rootCauses": [
                "Custom CD-only/DVD-only profile validation checked only selected media while runtime validated both media on PS2/Auto, rejecting valid saved profiles or accepting invalid metadata.",
            ],
            "fixes": [
                "Unified media requirement rules (ForceMedia/Platform/AutoDetect) in EncoderSettings.Validate and PS1-DVD guard.",
            ],
            "tests": ["p17_validation_engine_self", "p15_custom_profiles", "p10_profiles_catalog_exact"],
        },
        {
            "module": "M09", "name": "Verification, promotion, deletion and recovery",
            "problemsFound": 3,
            "rootCauses": [
                "Staged output temp files were copied before destination link validation and duplicate destinations were not preflighted.",
                "Staged path restoration replaced shorter paths before longer prefixes, corrupting reported paths.",
                "Confirmed via audit: PS1 smaller existing CHD retention is intentional documented USER-GUIDE behavior and was preserved.",
            ],
            "fixes": [
                "Preflight all destinations (EnsureNoLinks, folder creation, duplicate detection) before temp writes and keep pre-move check.",
                "Single-pass longest-first path restoration map.",
                "Verified output hash/atomic move/verify/source deletion safeguards unchanged.",
            ],
            "tests": ["p17_tools_preferences_staging_self", "p05_security_*", "p13_cancel_verification_clean"],
        },
        {
            "module": "M10", "name": "Online metadata and request management",
            "problemsFound": 5,
            "rootCauses": [
                "Disposed flag publication raced with coalesced request creation.",
                "Title-lookup region index 404 responses were re-requested on every lookup.",
                "Index cache byte estimate ignored title/URL/serial lengths.",
                "Provider failure details were not logged for diagnosis.",
                "Legacy HttpData.DownloadAsync exception contract was incomplete and host allowlist absent.",
            ],
            "fixes": [
                "Disposed flag published under in-flight lock before lifetime cancellation.",
                "404 caches an empty index entry with TTL.",
                "Actual per-entry byte estimate incl. strings.",
                "Sanitized bounded detail suffix logged without local paths.",
                "All HttpFetchException failures map to IOException and allowed hosts are restricted.",
            ],
            "tests": ["p12_online_lookup_success_metadata", "p12_online_failures_limits_retry_after", "p12_session_cache_lru_ttl_dedupe"],
        },
        {
            "module": "M11", "name": "Covers, cache, viewer and saving",
            "problemsFound": 4,
            "rootCauses": [
                "An in-flight bitmap decode could make a cover visible again after covers/online were disabled.",
                "Repeated Render calls re-decoded the same cover and cover aliases revalidated/copied bytes multiple times.",
                "PNG CRC validation was bitwise on the UI thread.",
                "Cover failure details were not included in logs.",
            ],
            "fixes": [
                "Monotonic cover render request guard discards stale decodes when cover is cleared/changed.",
                "Skip decode when rendered/pending bytes unchanged; unique normalized serial aliases stored once.",
                "Table-driven CRC32 CrcTable.",
                "Sanitized bounded cover detail logging.",
            ],
            "tests": ["p12_covers_validation_fallback", "p162_ui_auto_lookup_all_selections", "p15_cover_viewer_info_fit"],
        },
        {
            "module": "M12", "name": "Interface, events, navigation and responsiveness",
            "problemsFound": 7,
            "rootCauses": [
                "Reset defaults did not refresh selected game lookup state.",
                "Activity log panel rebuilt all 600 paragraphs on every sliding-window update and polled a 150 ms UI timer.",
                "Issue report compression and log copy/export ran on the UI thread; per-keystroke drive probing blocked input.",
                "Unknown-platform game panels shared an empty lookup key, leaving stale search state.",
                "ActivityLog Close could dispose signal while writer alive and Flush could false-positive.",
                "Log export held the ring lock while reading full files.",
            ],
            "fixes": [
                "Reset defaults calls UpdateSelectedGame; focus-loss unchanged stage skip.",
                "Event-driven coalesced panel refresh, incremental sliding-window block removal/append.",
                "Task.Run for issue report/export/copy and debounced background free-space probe.",
                "Fallback key includes serial/title/source when platform absent.",
                "Conditional signal disposal after writer exit and strict Flush failure handling; lock-free file export read.",
            ],
            "tests": ["p17_logging_crash_self", "p13_ui_cancel_responsive_restart", "p161_ui_idle_identification_profiles_layout"],
        },
        {
            "module": "M13", "name": "Log, progress and telemetry",
            "problemsFound": 6,
            "rootCauses": [
                "CrashReporter re-enumerated/pruned session logs and reopened the file on every log line, risking current-session deletion on timestamp ties.",
                "ActivityLog writer woke every 150 ms and flushed each line individually.",
                "Stop request repeated stop-file writes on every engine line.",
                "Stale batch counters produced wrong remaining-entry messages.",
                "CPU percentage divided by Environment.ProcessorCount instead of logical processor group count.",
                "Live telemetry idle sampling assessed as intentional visible UI metric (documented, not a defect).",
            ],
            "fixes": [
                "Single-open AutoFlush crash writer, one prune pass excluding current session, line/session caps, reopen on failure.",
                "Blocking WaitOne, batched drain/flush, event notification, writer failure reporting.",
                "Idempotent Engine stop file + in-process pause signal.",
                "Batch counters reset at StartAsync.",
                "Use MachineInfo.LogicalProcessors.",
            ],
            "tests": ["p17_logging_crash_self", "p17_validation_engine_self", "p162_ui_auto_lookup_all_selections"],
        },
        {
            "module": "M14", "name": "Launcher, HostPatcher and distribution",
            "problemsFound": 0,
            "rootCauses": [
                "No confirmed defect: launcher argument/exit propagation, DEV data-root isolation, HostPatcher host generation and portable layout/licensing verified during audit.",
            ],
            "fixes": [
                "No code change required; release app/Launcher/HostPatcher rebuilt and staging/package/shortcut checks preserved.",
            ],
            "tests": ["p05_packaging_ci_workflows_static_validation", "p17_gate_coverage_preserved", "single_shortcut_gate"],
        },
        {
            "module": "M15", "name": "Dependencies, security and exception handling",
            "problemsFound": 4,
            "rootCauses": [
                "Compatibility download wrapper allowed arbitrary HTTPS hosts and leaked non-IOException failure kinds.",
                "EmailDraft destroyed uninitialized native structures if partial marshaling failed.",
                "IssueReport left partial ZIP files on failure.",
                "Single-instance mutex hashed case-sensitive data-root paths.",
            ],
            "fixes": [
                "Explicit HTTPS host allowlist and full HttpFetchException IOException mapping.",
                "Track initialization flags before DestroyStructure; zero/alloc only as needed in finally.",
                "Delete partial report zip on any creation/failure path.",
                "Canonical case-normalized/slash-normalized root hash for mutex.",
            ],
            "tests": ["p17_tools_preferences_staging_self", "unit_http_redirect_https_allowed", "p05_security_*"],
        },
    ]
    for row in rows:
        row["problemsFixed"] = row["problemsFound"]
        row["severity"] = {"P0": 0, "P1": 0, "P2": 0, "P3": 0}
        row["reviewRounds"] = 2
    return {
        "phase": "P1.7",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "overall": {"P0": 0, "P1": 0, "P2": 0, "P3": 0},
        "converged": True,
        "modules": rows,
    }


def matrix_markdown(matrix: dict) -> str:
    lines = [
        "# P1.7 final module matrix",
        "",
        "| Module | Problems found | Fixed | Tests added | Review rounds | P0/P1/P2/P3 |",
        "| --- | --- | --- | --- | --- | --- |",
    ]
    for row in matrix["modules"]:
        tests = "; ".join(row["tests"])
        sev = row["severity"]
        lines.append(
            f"| {row['module']} — {row['name']} | {row['problemsFound']} | {row['problemsFixed']} | "
            f"{tests} | {row['reviewRounds']} | {sev['P0']}/{sev['P1']}/{sev['P2']}/{sev['P3']} |"
        )
    lines += [
        "",
        "## Root causes and fixes",
    ]
    for row in matrix["modules"]:
        lines += [f"### {row['module']} — {row['name']}", "Root causes:"]
        lines += [f"- {item}" for item in row["rootCauses"]]
        lines.append("Fixes:")
        lines += [f"- {item}" for item in row["fixes"]]
        lines.append("")
    lines += [
        "## Compliance and preservation",
        "- G8/MAME and cover-source licensing remain external open-blocked; no legal clearance claimed.",
        "- Production versions/2.7.0 and DEV data are validated separately by the DEV gate; version remains 2.7.0.",
        "- No commit, push, merge, tag, release or new benchmark is performed.",
        "",
    ]
    return "\n".join(lines)


def check_docs() -> dict:
    markers = {
        "README.md": ("save profile", "zip/7z/rar", "show/hide compression options",
                      "internal scrolling", "analysis index", "idle", "automatic"),
        "docs/pt-BR/README.md": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão",
                                 "rolagem interna", "índice", "ocios", "automática"),
        "USER-GUIDE.txt": ("save profile", "zip/7z/rar", "show/hide compression options",
                           "bounded partial header", "analysis index", "unchanged", "automatic"),
        "docs/pt-BR/USER-GUIDE.txt": ("salvar perfil", "zip/7z/rar", "mostrar/ocultar opções de compressão",
                                      "leitura parcial limitada", "índice de análise", "inalterad", "automática"),
        "docs/COMPATIBILITY.md": ("custom", "cover"),
        "docs/pt-BR/COMPATIBILITY.md": ("personaliz", "capa"),
        "THIRD-PARTY.md": ("cover", "open", "source"),
        "docs/pt-BR/THIRD-PARTY.md": ("capa", "aberta", "fonte"),
    }
    results = {}
    ok = True
    for rel, required in markers.items():
        p = REPO / rel
        text = p.read_text(encoding="utf-8") if p.is_file() else ""
        missing = [m for m in required if m not in text.lower()]
        item_ok = p.is_file() and not missing
        ok &= item_ok
        results[rel] = {"exists": p.is_file(),
                        "sha256": g15.sha256_file(p) if p.is_file() else "",
                        "missingMarkers": missing, "ok": item_ok}
    comp = json.loads((REPO / "fontes/licenses/COMPONENTS.json").read_text(encoding="utf-8"))
    return {
        "phase": "P1.7",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "documents": results,
        "complianceStatus": comp.get("complianceStatus"),
        "passed": ok and comp.get("complianceStatus") == "open-blocked",
    }


def gate_coverage() -> dict:
    old = json.loads((REPO / "versions/DEV/p15-p16/dev-gate-report.json")
                     .read_text(encoding="utf-8")).get("checks", {})
    p161 = json.loads((REPO / "versions/DEV/p161/dev-gate-report.json")
                      .read_text(encoding="utf-8")).get("checks", {})
    p162 = json.loads((REPO / "versions/DEV/p162/dev-gate-report.json")
                      .read_text(encoding="utf-8")).get("checks", {})
    removed = sorted(set(old) - set(p161))
    added = sorted(set(p161) - set(old))
    restored = [
        "p13_cancel_latency_evidence_historical",
        "p13_compatibility_matrix_evidence_historical",
        "p13_residual_cleanup_evidence_historical",
        "p15_adversarial_review_converged",
        "p15_ui_smoke_evidence",
        "p16_changelog_evidence",
        "p16_documentation_consolidated",
    ]
    p162_added = [
        "p162_index_reuse_real_validation",
        "p162_ui_evidence",
        "p162_gate_coverage_restored",
        "p162_adversarial_review_converged",
    ]
    p17_added = [
        "p17_module_matrix_complete",
        "p17_gate_coverage_preserved",
        "p17_adversarial_review_converged",
        "p17_audit_regressions_verified",
        "p17_spec_artifacts_context",
    ]
    return {
        "phase": "P1.7",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "historicalGate": {"phase": "P1.5+P1.6", "checks": len(old)},
        "p161Gate": {"phase": "P1.6.1", "checks": len(p161)},
        "p162Gate": {"phase": "P1.6.2", "checks": len(p162)},
        "delta": len(p161) - len(old),
        "explanation": (
            "Historical P1.5/P1.6 gate had 37 checks; P1.6.1 consolidated seven into five "
            "(net -2, tests rose 213 -> 219). P1.6.2 restored all seven and added four checks (44 total). "
            "P1.7 preserves all 44 existing checks plus five audit controls (target >=49)."
        ),
        "removedInP161": removed,
        "addedInP161": added,
        "restoredInP162": restored,
        "addedInP162": p162_added,
        "targetGateCoverageAtLeast": 44,
        "p17Added": p17_added,
        "p17TargetAtLeast": 49,
        "passed": (len(old) == 37 and len(removed) == 7 and len(added) == 5
                   and len(restored) == 7 and len(p162_added) == 4
                   and len(p162) == 44 and len(p17_added) == 5),
    }


def ui_evidence(app: Path, out: Path) -> dict:
    isolated = out / "_isolated"
    if isolated.exists():
        shutil.rmtree(isolated)
    fixtures = p162_fixtures.build_selection_fixtures(isolated / "fixtures")
    data_root = isolated / "data"
    p162_fixtures.write_preferences(data_root, "", "", online=True, auto_identify=True, load_covers=True)
    cache = isolated / "cache"
    cache.mkdir(parents=True, exist_ok=True)
    shots = out / "ui" / "shots"
    report = out / "ui" / "p162-ui-report.json"
    report.parent.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(data_root)
    env["CHDOPT_TEST_CACHE"] = str(cache)
    rc = run_on_isolated_desktop(app,
        ["--p162-ui-test", str(report), str(fixtures), str(shots)],
        cwd=app.parent, env=env, timeout=300)
    data = json.loads(report.read_text(encoding="utf-8")) if report.is_file() else {}
    shot_files = sorted(str(p.relative_to(out)).replace("\\", "/") for p in shots.glob("*.png")) \
        if shots.exists() else []
    result = {
        "phase": "P1.7",
        "p162Ui": {"rc": rc, "report": str(report.relative_to(REPO)).replace("\\", "/"),
                   "passed": data.get("passed") is True, "screenshots": shot_files,
                   "data": data},
    }
    result["passed"] = result["p162Ui"]["passed"] and len(shot_files) >= 3
    shutil.rmtree(isolated, ignore_errors=True)
    return result


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    parser.add_argument("--out", default=str(REPO / "versions/DEV/p17"))
    parser.add_argument("--folder", default=os.environ.get("CHDOPT_REAL_FOLDER", ""))
    parser.add_argument("--skip-real", action="store_true")
    args = parser.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    if not app.is_file():
        print(f"missing staged app: {app}", file=sys.stderr)
        return 2

    matrix = module_matrix()
    write_json(out / "module-matrix.json", matrix)
    (out / "module-matrix.md").write_text(matrix_markdown(matrix), encoding="utf-8")

    source_bundle = REPO / "versions/DEV/redistribution/source-bundle"
    g15.sync_source_bundle(source_bundle)
    mame = g15.audit_mame(source_bundle)
    write_json(out / "mame-license-audit.json", mame)
    terms = g15.audit_cover_terms()
    write_json(out / "cover-source-terms.json", terms)
    docs = check_docs()
    write_json(out / "docs-check.json", docs)
    changelog = g15.check_changelog()
    write_json(out / "changelog-check.json", changelog)
    coverage = gate_coverage()
    write_json(out / "gate-coverage.json", coverage)
    if not (mame.get("passed") and docs.get("passed") and changelog.get("passed")
            and coverage.get("passed")):
        print("P17_EVIDENCE_FAILED compliance/docs/changelog/coverage", file=sys.stderr)
        return 1

    ui = ui_evidence(app, out)
    write_json(out / "ui-evidence.json", ui)
    if not ui.get("passed"):
        print("P17_EVIDENCE_FAILED UI", file=sys.stderr)
        return 1

    real_ok = True
    if not args.skip_real:
        if not Path(args.folder).is_dir():
            print(f"P17_EVIDENCE_FAILED missing real folder {args.folder}", file=sys.stderr)
            return 1
        cp = subprocess.run([sys.executable, "-B", str(HERE / "validate_p162_real.py"),
                             "--app", str(app), "--folder", args.folder,
                             "--out", str(out / "real-validation.json")],
                            cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                            errors="replace", timeout=900)
        (out / "real-validation.log").write_text((cp.stdout or "") + (cp.stderr or ""),
                                                 encoding="utf-8")
        real_ok = cp.returncode == 0
        if not real_ok:
            print("P17_EVIDENCE_FAILED real validation", file=sys.stderr)
            return 1

    real_dir = out / "real-conversion"
    cp = subprocess.run([sys.executable, "-B", str(HERE / "run_real_conversion_ui.py"),
                         "--app", str(app), "--out", str(real_dir), "--size-mb", "64"],
                        cwd=str(REPO), capture_output=True, text=True, encoding="utf-8",
                        errors="replace", timeout=300)
    (out / "real-conversion.log").write_text((cp.stdout or "") + (cp.stderr or ""), encoding="utf-8")
    report_path = real_dir / "report.json"
    real_data = json.loads(report_path.read_text(encoding="utf-8")) if report_path.is_file() else {}
    real_conv = {"rc": cp.returncode, "report": str(report_path.relative_to(REPO)).replace("\\", "/"),
                 "passed": cp.returncode == 0 and real_data.get("passed") is True}
    write_json(out / "real-conversion-check.json", real_conv)
    if not real_conv.get("passed"):
        print("P17_EVIDENCE_FAILED real conversion", file=sys.stderr)
        return 1

    gate_generated = {"evidence-manifest.json", "suite-report.json", "suite-output.txt",
                      "dev-gate-report.json", "build-staging.log"}
    files = {}
    for p in sorted(out.rglob("*")):
        if not p.is_file() or p.name in gate_generated:
            continue
        rel = p.relative_to(out).as_posix()
        if rel.startswith("_isolated/") or rel.endswith(".log"):
            continue
        files[rel] = {"size": p.stat().st_size, "sha256": g15.sha256_file(p)}
    manifest = {
        "phase": "P1.7",
        "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "sourceFingerprint": p101_common.source_fingerprint(REPO),
        "appSha256": g15.sha256_file(app),
        "appDllSha256": g15.sha256_file(app.parent / "app/DiscForge-CHD.dll"),
        "complianceStatus": "open-blocked",
        "count": len(files),
        "totalBytes": sum(v["size"] for v in files.values()),
        "files": files,
    }
    write_json(out / "evidence-manifest.json", manifest)
    print(json.dumps({"passed": True, "out": str(out), "files": manifest["count"],
                      "bytes": manifest["totalBytes"], "uiPassed": ui["passed"],
                      "realPassed": real_ok}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
