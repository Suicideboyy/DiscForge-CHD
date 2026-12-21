#!/usr/bin/env python3
"""P2.0 mandatory DEV gate: preserves all 55 P1.8 checks (historical p18
evidence), builds locked Release staging with zero warnings, runs the complete
isolated-desktop suite, validates the clean 2.8.0 release candidate/fresh
install/docs/GitHub Pages/compliance/cleanup evidence, then fail-closed promotes
DEV preserving DEV data/backup, updates and launches the single
`DiscForge CHD DEV` shortcut through its actual .lnk on an isolated desktop,
and verifies production versions/2.7.0 against the baseline hash manifest.
Never runs Publish.ps1/commit/push or publication.

Frozen historical P2.0 gate/evidence schema: its compliance assertions record
the phase-time `open-blocked` status. P2.1 current compliance is verified
objectively by `verify_compliance.py` and validated by `validate_p21.py`."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
sys.path.insert(0, str(HERE))
from suite.isolated_desktop import resolve_shortcut, run_on_isolated_desktop  # noqa: E402
import p101_common  # noqa: E402

P20_ADDED_CHECKS = [
    "p20_release_stage_centralized",
    "p20_clean_release_package",
    "p20_fresh_install_isolated",
    "p20_ui_capture_28_screenshots",
    "p20_docs_english_modernized",
    "p20_github_pages_and_links",
    "p20_compliance_materials_and_publication_guard",
    "p20_cleanup_private_data_gitignore",
    "p20_spec_review_converged",
    "p20_gate_coverage_preserved",
]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def snapshot_content(root: Path) -> dict:
    result = {}
    if root.is_dir():
        for p in sorted(root.rglob("*")):
            if p.is_file():
                st = p.stat()
                result[p.relative_to(root).as_posix()] = [st.st_size, sha256(p)]
    return result


def snapshot_tree(root: Path) -> dict:
    result = {}
    if root.is_dir():
        for p in sorted(root.rglob("*")):
            if p.is_file():
                st = p.stat()
                result[p.relative_to(root).as_posix()] = {"size": st.st_size, "sha256": sha256(p)}
    return result


def snapshot_meta(root: Path) -> dict:
    result = {}
    if root.is_dir():
        for p in sorted(root.rglob("*")):
            if p.is_file():
                st = p.stat()
                result[p.relative_to(root).as_posix()] = [st.st_size, st.st_mtime_ns]
    return result


def run(cmd: list[str], cwd: Path | None = None, timeout: int = 900) -> subprocess.CompletedProcess:
    print("+", " ".join(str(c) for c in cmd), flush=True)
    return subprocess.run([str(c) for c in cmd], cwd=str(cwd or REPO), capture_output=True,
                          text=True, encoding="utf-8", errors="replace", timeout=timeout)


def update_shortcut(desktop: Path, app: Path, shortcut_name: str) -> Path:
    lnk = desktop / f"{shortcut_name}.lnk"
    target = (app / "DiscForge-CHD.exe").resolve()
    icon = (app / "app/Assets/discforge.ico").resolve()
    script = Path(tempfile.mkdtemp(prefix="discforge-lnk-")) / "make.ps1"
    body = (
        "$ErrorActionPreference='Stop'\n"
        "$sh = New-Object -ComObject WScript.Shell\n"
        f"$s = $sh.CreateShortcut('{str(lnk).replace(chr(39), chr(39)*2)}')\n"
        f"$s.TargetPath = '{str(target).replace(chr(39), chr(39)*2)}'\n"
        f"$s.WorkingDirectory = '{str(app.resolve()).replace(chr(39), chr(39)*2)}'\n"
        f"$s.IconLocation = '{str(icon).replace(chr(39), chr(39)*2)},0'\n"
        "$s.Description = 'DiscForge CHD DEV'\n"
        "$s.WindowStyle = 1\n"
        "$s.Save()\n"
    )
    script.write_text(body, encoding="utf-8-sig")
    cp = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                         "-File", str(script)], capture_output=True, text=True, timeout=60)
    shutil.rmtree(script.parent, ignore_errors=True)
    if cp.returncode != 0 or not lnk.is_file():
        raise RuntimeError(f"shortcut creation failed: {cp.stdout} {cp.stderr}")
    return lnk


def launch_shortcut_startup(lnk: Path, work_dir: Path, report_path: Path,
                            target_dir: Path, data_dir: Path) -> tuple[int, str]:
    ps = Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    script = ("$ErrorActionPreference='Stop';"
              "$p = Start-Process -FilePath $env:DF_LNK -ArgumentList @('--startup-check', $env:DF_REPORT) "
              "-Wait -PassThru; exit $p.ExitCode")
    env = os.environ.copy()
    env["DF_LNK"] = str(lnk)
    env["DF_REPORT"] = str(report_path)
    env["CHDOPT_DATA_ROOT"] = str(data_dir)
    env["CHDOPT_TEST_CACHE"] = str(work_dir / "cache")
    rc = run_on_isolated_desktop(ps, ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden",
                                      "-Command", script], cwd=target_dir, env=env, timeout=120)
    text = report_path.read_text(encoding="utf-8", errors="replace") if report_path.is_file() else ""
    return rc, text


def verify_manifest_files(root: Path, entries: dict) -> tuple[bool, str]:
    for rel, meta in entries.items():
        p = root / rel
        if not p.is_file():
            return False, "missing " + str(rel)
        if p.stat().st_size != meta.get("size") or sha256(p) != meta.get("sha256"):
            return False, "hash mismatch " + str(rel)
    return True, f"{len(entries)} files hashed"


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--repo", default=str(REPO))
    p.add_argument("--shortcut-name", default="DiscForge CHD DEV")
    args = p.parse_args()
    repo = Path(args.repo).resolve()
    staging = repo / "versions/DEV.staging/application"
    dev = repo / "versions/DEV"
    dev_app = dev / "application"
    dev_data = dev / "data"
    prod = repo / "versions/2.7.0"
    evidence_dir = dev / "p20"
    hist18 = dev / "p18"
    historical_p17 = dev / "p17"
    report_path = evidence_dir / "dev-gate-report.json"
    evidence_dir.mkdir(parents=True, exist_ok=True)
    checks = {}
    errors = []
    current_fp = ""
    branch = ""
    head_before = ""

    def check(name: str, ok: bool, detail: str):
        checks[name] = {"ok": bool(ok), "detail": detail}
        if not ok:
            errors.append(f"{name}: {detail}")

    def report_base(overall_errors: list[str]) -> dict:
        return {
            "phase": "P2.0",
            "generatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "overall": "PASS" if not overall_errors else "FAIL",
            "checks": checks,
            "errors": overall_errors,
            "git": {"branch": branch, "head": head_before, "commit": False, "push": False},
            "sourceFingerprint": current_fp,
            "evidence": {
                "manifest": str(evidence_dir / "evidence-manifest.json"),
                "releaseCheck": str(evidence_dir / "release-check.json"),
                "freshInstall": str(evidence_dir / "fresh-install.json"),
                "docsCheck": str(evidence_dir / "docs-check.json"),
                "pagesCheck": str(evidence_dir / "pages-check.json"),
                "complianceCheck": str(evidence_dir / "compliance-check.json"),
                "cleanupReport": str(evidence_dir / "cleanup-report.json"),
                "uiCapture": str(evidence_dir / "ui-capture.json"),
                "uiShots": str(evidence_dir / "ui" / "shots"),
                "pagesShots": str(evidence_dir / "pages-shots"),
                "gateCoverage": str(evidence_dir / "gate-coverage.json"),
                "releasePlan": str(evidence_dir / "release-plan.json"),
                "historicalP18": str(hist18),
                "historicalRealConversion": str(hist18 / "real-conversion/report.json"),
                "historicalMameAudit": str(hist18 / "mame-license-audit.json"),
                "historicalCoverTerms": str(hist18 / "cover-source-terms.json"),
                "historicalDocsCheck": str(hist18 / "docs-check.json"),
                "historicalUiEvidence": str(hist18 / "ui-evidence.json"),
                "historicalChangelogCheck": str(hist18 / "changelog-check.json"),
                "historicalRealValidation": str(hist18 / "real-validation.json"),
                "historicalGateCoverage": str(hist18 / "gate-coverage.json"),
                "historicalP15P16": str(dev / "p15-p16"),
                "historicalP162": str(dev / "p162"),
                "historicalP17": str(historical_p17),
                "historicalModuleMatrix": str(historical_p17 / "module-matrix.json"),
                "historicalModuleMatrixMd": str(historical_p17 / "module-matrix.md"),
                "historicalVersionCheck": str(hist18 / "version-check.json"),
                "historicalP18UiShots": str(hist18 / "p18-ui" / "shots"),
            },
        }

    def fail_before_mutation(stage: str) -> bool:
        if not errors:
            return False
        report = report_base(errors)
        report["abortedBeforeMutation"] = stage
        report["mutationPerformed"] = False
        report["production"] = {"path": str(prod), "files": len(prod_before),
                                "matchesBaseline": snapshot_content(prod) == baseline_prod,
                                "baseline": str(baseline_path)}
        report_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
        print(f"DEV_GATE=FAIL abortedBefore={stage} checks={len(checks)} errors={len(errors)} report={report_path}")
        for name, item in checks.items():
            print(f"  {'PASS' if item['ok'] else 'FAIL'} {name}: {item['detail']}")
        return True

    # 1. Baselines (production, git, DEV data) against phase baseline.
    baseline_path = dev / "p101/production-2.7.0-baseline.json"
    baseline = json.loads(baseline_path.read_text(encoding="utf-8"))
    baseline_prod = {rel: [meta["size"], meta["sha256"]] for rel, meta in baseline["files"].items()}
    expected_head = baseline["git"]["head"]
    expected_branch = baseline["git"]["branch"]
    head_before = run(["git", "rev-parse", "HEAD"], repo).stdout.strip()
    status_before = run(["git", "status", "--porcelain"], repo).stdout
    branch = run(["git", "symbolic-ref", "--short", "HEAD"], repo).stdout.strip()
    prod_before = snapshot_content(prod)
    data_before = snapshot_meta(dev_data)
    check("branch_dev", branch == "dev" and branch == expected_branch, f"branch={branch}")
    check("git_head_baseline_unchanged", head_before == expected_head,
          f"head={head_before[:12]} baseline={expected_head[:12]}")
    props = (repo / "Directory.Build.props").read_text(encoding="utf-8")
    version = re.search(r"<DiscForgeVersion>(\d+\.\d+\.\d+)</DiscForgeVersion>", props)
    assembly_info = (repo / "fontes/Properties/AssemblyInfo.cs").read_text(encoding="utf-8")
    check("version_updated_2_8_0", bool(version and version.group(1) == "2.8.0")
          and "[assembly: AssemblyVersion" not in assembly_info
          and "[assembly: AssemblyFileVersion" not in assembly_info,
          f"version={version.group(1) if version else 'missing'}")
    check("production_matches_phase_baseline", prod_before == baseline_prod,
          f"files={len(prod_before)} baseline={len(baseline_prod)}")
    check("dev_data_pre_existing", len(data_before) > 0, f"files={len(data_before)}")

    # 2. Build staging (locked restore Release app + Launcher + HostPatcher).
    cp = run([sys.executable, "-B", str(HERE / "build_staging.py")], repo, timeout=600)
    text = (cp.stdout or "") + (cp.stderr or "")
    (evidence_dir / "build-staging.log").write_text(text, encoding="utf-8", errors="replace")
    warn_lines = [l for l in text.splitlines() if re.search(r": warning [A-Z]+\d+|warning CS\d+", l, re.I)]
    check("release_build", cp.returncode == 0 and "BUILD_OK" in text, f"rc={cp.returncode}")
    check("zero_warnings", len(warn_lines) == 0, f"warnings={len(warn_lines)}")
    app_path = staging / "DiscForge-CHD.exe"
    dll_path = staging / "app/DiscForge-CHD.dll"
    app_sha = sha256(app_path) if app_path.is_file() else ""
    dll_sha = sha256(dll_path) if dll_path.is_file() else ""
    current_fp = p101_common.source_fingerprint(repo)

    # 3. Component/package/syntax checks.
    for mode, extra in [("components", []), ("package", ["--app", str(staging)]), ("syntax", [])]:
        cp = run([sys.executable, "-B", str(HERE / "ci_checks.py"), mode, "--repo-root", str(repo)] + extra,
                 repo, timeout=180)
        check(f"ci_{mode}", cp.returncode == 0, (cp.stdout + cp.stderr).strip()[-300:])

    # 4. Full permanent suite (non-graphical + isolated-desktop UI).
    suite_report = evidence_dir / "suite-report.json"
    if suite_report.exists():
        suite_report.unlink()
    cp = run([sys.executable, "-B", str(HERE / "run_suite.py"), "--app", str(app_path),
              "--report", str(suite_report)], repo, timeout=1800)
    (evidence_dir / "suite-output.txt").write_text((cp.stdout or "") + (cp.stderr or ""),
                                                  encoding="utf-8", errors="replace")
    suite_ok = cp.returncode == 0 and suite_report.is_file()
    counts, total, missing = {}, 0, ["report missing"]
    if suite_report.is_file():
        data = json.loads(suite_report.read_text(encoding="utf-8"))
        counts = data.get("counts", {})
        total = data.get("total_tests", 0)
        ids = {r["id"]: r["status"] for r in data.get("results", [])}
        required_ids = [
            "unit_preferences_atomic", "unit_preferences_concurrent", "unit_http_redirect_https_allowed",
            "unit_fixture_builder_deterministic", "prior58_isolation_production_localappdata_untouched",
            "prior58_ui_ui_smoke", "prior58_ui_preferences_persisted", "prior58_ui_dev_logs_isolated",
            "prior58_ui_webview2_telemetry_status", "p05_wrapper_candidates_built",
            "p05_packaging_ci_workflows_static_validation", "p042_selection_self_test_passed",
            "p10_profiles_catalog_exact", "p10_real_profiles_ps1_ps2_cd",
            "p10_real_profiles_ps2_dvd_legacy", "p10_benchmarks_real_profiles",
            "p10_ui_fresh_restore_missing_paths", "p10_ui_responsive_log_accessibility_i18n",
            "p101_ui_refinement_responsive_ultrawide_native_telemetry",
            "p101_real_conversion_ui_evidence", "p101_representative_benchmark_report",
            "p101_fixture_generator_composition",
            "p12_serial_normalization", "p12_local_identification_cd_dvd",
            "p12_online_lookup_success_metadata", "p12_title_search_ambiguity_approx",
            "p12_online_failures_limits_retry_after", "p12_session_cache_lru_ttl_dedupe",
            "p12_covers_validation_fallback", "p12_cancellation_stale_results",
            "p12_large_queues_no_proportional_requests", "p12_offline_boundary",
            "p13_early_metadata_during_extraction", "p13_queue_analysis_cancel_helpers",
            "p13_cancel_extraction_responsive_clean",
            "p13_cancel_prefetch_responsive_clean", "p13_cancel_encoding_responsive_clean",
            "p13_cancel_verification_clean", "p13_cancel_post_verify_preserves_chd",
            "p13_preferences_restore_no_erase", "p13_changelog_single_dev_entry",
            "p13_settings_translations", "p13_profile_compatibility_notes",
            "p13_compatibility_matrix_docs", "p13_ui_cancel_responsive_restart",
            "p13_ui_close_normal_while_running", "p13_startup_restore_empty_missing_explicit",
            "p13_startup_restore_642_5000_entries", "p13_startup_stale_analysis_discard",
            "p13_residual_data_cleanup_evidence", "p13_p13_p14_evidence_and_adversarial_review",
            "p15_cover_sidecar_save", "p15_custom_profiles_security_persistence",
            "p15_chdman_selection_auto_manual_fallback", "p15_effective_configuration_log",
            "p15_audit_archive_path_hardening", "p15_cover_viewer_info_fit",
            "p15_preferences_new_fields_migration", "p15_ui_profiles_performance_viewer_delete",
            "p15_ui_startup_restore_new_preferences", "p15_docs_changelog_compliance_evidence",
            "p161_archive_probe_self", "p161_metadata_region_fallback_self",
            "p161_layout_preferences_self", "p161_ui_idle_identification_profiles_layout",
            "p161_ui_startup_collapsed_profile_preserved", "p161_docs_changelog_evidence",
            "p162_index_lifecycle_self", "p162_index_recovery_bounds_self",
            "p162_analysis_gate_cancel_self", "p162_ui_auto_lookup_all_selections",
            "p162_ui_startup_index_reuse_incremental", "p162_ui_close_during_analysis_cancels",
            "p162_gate_coverage_restored", "p162_docs_changelog_evidence",
            "p17_validation_engine_self", "p17_logging_crash_self", "p17_archive_index_self",
            "p17_tools_preferences_staging_self", "p17_gate_coverage_preserved",
            "p17_spec_audit_evidence",
            "p18_details_icons_self", "p18_progress_model_self", "p18_progress_engine_self",
            "p18_log_flow_self", "p18_version_changelog_self",
            "p18_ui_details_icons_progress_log", "p18_gate_coverage_preserved",
            "p18_docs_version_spec_review_evidence",
            "p20_release_stage_version_self", "p20_public_docs_release_notes_links",
            "p20_github_pages_static_accessibility", "p20_spec_cleanup_privacy_gitignore",
        ]
        missing = [i for i in required_ids if ids.get(i) != "PASS"]
        suite_ok = (suite_ok and data.get("exit_code") == 0 and total >= 245
                    and counts.get("FAIL", 0) == 0 and counts.get("BLOCKED", 0) == 0
                    and counts.get("SKIP", 0) == 0 and counts.get("NOT RUN", 0) == 0
                    and counts.get("PASS", 0) == total and not missing)
    check("full_test_suite", suite_ok,
          f"total={total} counts={counts} missing_or_failed={missing}")

    # 5. P1.6.1 evidence tied to current source fingerprint/app build.
    manifest_path = evidence_dir / "evidence-manifest.json"
    manifest = {}
    try:
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        check("evidence_source_and_build_link",
              manifest.get("sourceFingerprint") == current_fp and manifest.get("appSha256") == app_sha
              and manifest.get("appDllSha256") == dll_sha,
              f"sourceFp={manifest.get('sourceFingerprint', '')[:12]}/{current_fp[:12]} "
              f"app={manifest.get('appSha256', '')[:12]}/{app_sha[:12]}")
        ok_files, detail_files = verify_manifest_files(evidence_dir, manifest.get("files", {}))
        check("evidence_files_hashed", ok_files and manifest.get("count", 0) >= 15,
              f"{detail_files} count={manifest.get('count', 0)}")
    except Exception as exc:
        check("evidence_source_and_build_link", False, str(exc))

    # 5a. P1.6.2 isolated UI evidence (automatic lookup on every selection + screenshots).
    try:
        ui = json.loads((hist18 / "ui-evidence.json").read_text(encoding="utf-8"))
        p162ui = ui.get("p162Ui", {})
        uid = p162ui.get("data", {})
        required_flags = (
            "statusAnalyzingImmediately", "statusAnalyzingCleared", "allAutomatic",
            "selectionEventsFired", "idleOk", "noEncode", "logAnalysis", "logLookup",
            "idleLogged", "readyFinal", "indexFile",
        )
        flags_ok = all(uid.get(k) is True for k in required_flags)
        per_item = uid.get("perItem", [])
        per_item_ok = len(per_item) == 5 and all(
            i.get("selected") and i.get("identified") and i.get("cover") and i.get("noManual")
            and 2 <= i.get("requestsDelta", 0) <= 4 for i in per_item)
        p162_shots = list((hist18 / "ui" / "shots").glob("*.png"))
        check("p162_ui_evidence", ui.get("passed") is True and p162ui.get("passed") is True
              and flags_ok and per_item_ok and len(p162_shots) >= 3,
              f"p162Ui={p162ui.get('passed')} flags={flags_ok} perItem={per_item_ok} "
              f"shots={len(p162_shots)}")
    except Exception as exc:
        check("p162_ui_evidence", False, str(exc))

    # 5b. Real-conversion report + screenshots (functional, not a benchmark).
    real_dir = hist18 / "real-conversion"
    try:
        real = json.loads((real_dir / "report.json").read_text(encoding="utf-8"))
        hist_manifest = json.loads((hist18 / "evidence-manifest.json").read_text(encoding="utf-8"))
        metrics = real.get("metrics", {})
        shots = real.get("screenshotStats", {})
        capture_checks = real.get("captureChecks", {})
        real_ok = (
            real.get("passed") is True and real.get("maximizedStartup") is True
            and real.get("runner", {}).get("exitCode") == 0
            and real.get("verify", {}).get("ok") is True
            and real.get("verify", {}).get("outputsOk") is True
            and real.get("extraction", {}).get("ok") is True
            and capture_checks.get("ok") is True
            and real.get("sourceFingerprint") == hist_manifest.get("sourceFingerprint")
            and real.get("appSha256") == hist_manifest.get("appSha256")
            and real.get("fixture", {}).get("minimal_iso9660") is True
            and real.get("fixture", {}).get("bytes", 0) >= 64 * 1024 * 1024
            and len(real.get("samples", [])) >= 2
            and metrics.get("maxCpuPercent", 0) > 0 and metrics.get("maxDiskMiBps", 0) > 0
            and metrics.get("maxSpeedMiBps", 0) > 0
            and (metrics.get("maxStagePercent", 0) > 0 or metrics.get("maxBatchPercent", 0) > 0)
            and all(real.get("logChecks", {}).get(k) for k in ("profile", "encode", "verify", "done", "toolOutput"))
            and len(shots) >= 3
            and all(v.get("nonBlank") and v.get("width", 0) >= 1800 for v in shots.values())
            and real.get("effective", {}).get("command") in ("createcd", "createdvd")
            and real.get("detectedMedia") in ("CD", "DVD")
        )
        check("real_conversion_ui_evidence", real_ok,
              f"samples={len(real.get('samples', []))} verify={real.get('verify', {}).get('ok')} "
              f"extraction={real.get('extraction', {}).get('ok')} captures={capture_checks.get('ok')} "
              f"shots={len(shots)}")
    except Exception as exc:
        check("real_conversion_ui_evidence", False, str(exc))

    # 5c. Historical benchmark evidence only (no new benchmarks).
    rep_bench = dev / "p13-p14/profile-benchmarks-representative.json"
    try:
        rdata = json.loads(rep_bench.read_text(encoding="utf-8"))
        renv = rdata.get("environment", {})
        variants = rdata.get("variants", [])
        fixtures = renv.get("fixtures", {})
        fx_text = " ".join(
            " ".join(fixtures.get(k, {}).get("composition", [])) for k in ("cd_multitrack", "dvd_iso")
        ).lower()
        samples_ok = all(
            s.get("hunk_reported") == v.get("hunk") and s.get("chd_version") == v.get("chdVersion")
            and s.get("final_bytes", 0) > 0 and s.get("peak_working_set_mb", 0) > 0
            and s.get("throughput_mb_per_second", 0) > 0
            for v in variants for s in v.get("samples", [])
        )
        hist_fp = renv.get("source_fingerprint", "")
        rep_ok = (
            rdata.get("allIntegrity") is True and len(variants) == 10
            and len(hist_fp) == 64
            and renv.get("generator_sha256") == p101_common.sha256_file(HERE / "p101_fixtures.py")
            and renv.get("runs_per_variant", 0) >= 3
            and 64 <= renv.get("fixture_size_mb", 0) <= 512
            and renv.get("parallelism") == 1
            and renv.get("priority") == "BELOW_NORMAL_PRIORITY_CLASS"
            and fixtures.get("cd_multitrack", {}).get("audio_tracks") == 2
            and fixtures.get("cd_multitrack", {}).get("data_sectors", 0) > 0
            and fixtures.get("cd_multitrack", {}).get("bytes", 0) >= 64 * 1024 * 1024
            and fixtures.get("dvd_iso", {}).get("bytes", 0) >= 64 * 1024 * 1024
            and fixtures.get("dvd_iso", {}).get("minimal_iso9660") is True
            and all(t in fx_text for t in ("structured", "entropy", "repeated", "pcm"))
            and all(v.get("runs", 0) >= 3 and v.get("integrity") is True for v in variants)
            and samples_ok and len(rdata.get("comparisons", [])) >= 5
            and "content" in rdata.get("profileCaveat", "").lower()
        )
        check("representative_benchmark_evidence_historical", rep_ok,
              f"variants={len(variants)} runs={renv.get('runs_per_variant')} "
              f"sizeMB={renv.get('fixture_size_mb')} calls={len(rdata.get('comparisons', []))}")
    except Exception as exc:
        check("representative_benchmark_evidence_historical", False, str(exc))

    bench = dev / "p10/profile-benchmarks.json"
    try:
        bdata = json.loads(bench.read_text(encoding="utf-8")) if bench.is_file() else {}
        alt = bdata.get("alternateHunks", [])
        hunk_defaults = {("ps1-smallest", "cd"): 19584, ("ps2-smallest", "cd"): 19584,
                         ("ps2-smallest", "dvd"): 4096}
        hunk_ok = len(alt) == 3 and all(
            hunk_defaults.get((a["profileId"], a["media"])) == a["selectedHunk"] for a in alt)
        check("p10_profile_benchmarks_evidence",
              bdata.get("allIntegrity") is True and len(bdata.get("variants", [])) == 10 and hunk_ok,
              f"variants={len(bdata.get('variants', []))} alternates={len(alt)}")
    except Exception as exc:
        check("p10_profile_benchmarks_evidence", False, str(exc))

    # 5d. Profile guidance + Spec Kit artifacts/context (P1.6.2 spec 010).
    desc = (repo / "fontes/Configuration/EncoderProfiles.cs").read_text(encoding="utf-8")
    hist_dir = dev / "p15-p16"
    spec_dir = repo / "specs/010-p162-idle-index-auto-lookup"
    old_spec_dir = repo / "specs/009-p161-profiles-layout-identification"
    ctx_path = spec_dir / "context.txt"
    ctx_text = ctx_path.read_text(encoding="utf-8") if ctx_path.is_file() else ""
    spec_artifacts = all((spec_dir / name).is_file() for name in (
        "spec.md", "plan.md", "research.md", "data-model.md", "tasks.md", "quickstart.md",
        "benchmark-analysis.md", "analysis.md", "convergence.md", "review-round1.md",
        "review-round2.md"))
    check("profile_description_evidence",
          "usually smaller, slower (content-dependent)" in desc, "smallest profiles caveat present")
    check("spec_context_and_artifacts", 0 < len(ctx_text) <= 500 and spec_artifacts
          and (spec_dir / "checklists/requirements.md").is_file(),
          f"contextChars={len(ctx_text)} artifacts={spec_artifacts}")

    # 5e. Compliance docs/audits + historical P1.5/P1.6 evidence preserved.
    try:
        mame = json.loads((hist18 / "mame-license-audit.json").read_text(encoding="utf-8"))
        mame_ok = (mame.get("passed") is True and mame.get("complianceStatus") == "open-blocked"
                   and mame.get("legalClearance") is False and mame.get("binaryHashesVerified") is True
                   and mame.get("sourceArchiveVerified") is True and mame.get("sourceKeyFilesVerified") is True
                   and mame.get("buildScriptsFlagsVerified") is True and mame.get("legacyConverterAudited") is True
                   and mame.get("historicalLegacyChdmanRemoved") is True
                   and mame.get("componentsManifestConsistent") is True and mame.get("sbomConsistent") is True
                   and mame.get("licenseTextsOk") is True and mame.get("sourceOfferMaterialPrepared") is True
                   and len(mame.get("remainingBlockers", [])) > 0)
        check("p16_mame_license_audit", mame_ok,
              f"binaries={mame.get('binaryHashesVerified')} source={mame.get('sourceArchiveVerified')} "
              f"keyFiles={mame.get('sourceKeyFilesVerified')} legacy={mame.get('legacyConverterAudited')} "
              f"blockers={len(mame.get('remainingBlockers', []))}")
        terms = json.loads((hist18 / "cover-source-terms.json").read_text(encoding="utf-8"))
        terms_ok = (terms.get("openBlocked") is True and terms.get("legalClearance") is False
                    and terms.get("psxDataCenter", {}).get("licenseFound") is False
                    and terms.get("xlenore", {}).get("licenseFound") is False
                    and bool(terms.get("localSavingNote")))
        check("p16_cover_source_terms_audit", terms_ok,
              f"openBlocked={terms.get('openBlocked')} legalClearance={terms.get('legalClearance')}")
        docs = json.loads((hist18 / "docs-check.json").read_text(encoding="utf-8"))
        check("p162_documentation_consolidated", docs.get("passed") is True
              and len(docs.get("documents", {})) >= 8,
              f"docs={len(docs.get('documents', {}))} passed={docs.get('passed')}")
        cl = json.loads((hist18 / "changelog-check.json").read_text(encoding="utf-8"))
        entries = cl.get("entries", {})
        cl_ok = (cl.get("passed") is True and cl.get("test", {}).get("passed") is True
                 and len(entries) == 2
                 and all(v.get("topicCount") == 10
                         and v.get("title", "").startswith("DiscForge CHD 2.8.0 DEV")
                         for v in entries.values()))
        check("p162_changelog_evidence", cl_ok,
              f"entries={len(entries)} topics={[v.get('topicCount') for v in entries.values()]}")
        hist_gate = json.loads((hist_dir / "dev-gate-report.json").read_text(encoding="utf-8"))
        check("p15_p16_historical_gate_preserved",
              hist_gate.get("overall") == "PASS" and (hist_dir / "evidence-manifest.json").is_file(),
              f"historicalOveral={hist_gate.get('overall')}")
        conv = (spec_dir / "convergence.md").read_text(encoding="utf-8") \
            if (spec_dir / "convergence.md").is_file() else ""
        review_ok = all(t in conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED"))
        check("p162_adversarial_review_converged", review_ok,
              f"reviewRounds={(spec_dir / 'review-round2.md').is_file()} convergence={review_ok}")
    except Exception as exc:
        check("p16_mame_license_audit", False, str(exc))

    # 5e-restored. Historical gate coverage restored after P1.6.1 consolidated 37 -> 35.
    try:
        cancel = json.loads((dev / "p13-p14/cancel-metrics.json").read_text(encoding="utf-8"))
        cases = cancel.get("cases", {})
        check("p13_cancel_latency_evidence_historical",
              len(cases) == 5 and all(c.get("passed") is True for c in cases.values()),
              f"cases={len(cases)}")
        matrix = json.loads((dev / "p13-p14/compatibility-matrix.json").read_text(encoding="utf-8"))
        emulators = matrix.get("emulatorsOnHostReadOnly", {})
        check("p13_compatibility_matrix_evidence_historical",
              len(matrix.get("profiles", [])) == 6 and len(emulators) == 3
              and all(em.get("runtimeExecuted") is False for em in emulators.values()),
              f"profiles={len(matrix.get('profiles', []))} emulatorsNotExecuted={len(emulators)}")
        residual = json.loads((dev / "p13-p14/residual-cleanup.json").read_text(encoding="utf-8"))
        check("p13_residual_cleanup_evidence_historical",
              residual.get("removedCount") == 6 and residual.get("freedBytes", 0) > 0
              and len(residual.get("preserved", [])) >= 2,
              f"freedBytes={residual.get('freedBytes')} removed={residual.get('removedCount')}")
    except Exception as exc:
        check("p13_cancel_latency_evidence_historical", False, str(exc))

    try:
        old_ui = json.loads((hist_dir / "ui-evidence.json").read_text(encoding="utf-8"))
        check("p15_ui_smoke_evidence",
              old_ui.get("passed") is True and old_ui.get("p15Ui", {}).get("passed") is True
              and old_ui.get("uiSmoke", {}).get("passed") is True
              and len(list((hist_dir / "ui").glob("*.png"))) >= 20,
              f"p15Ui={old_ui.get('p15Ui', {}).get('passed')} smoke={old_ui.get('uiSmoke', {}).get('passed')} "
              f"screenshots={len(list((hist_dir / 'ui').glob('*.png')))}")
        old_cl = json.loads((hist_dir / "changelog-check.json").read_text(encoding="utf-8"))
        old_entries = old_cl.get("entries", {})
        check("p16_changelog_evidence",
              old_cl.get("passed") is True and len(old_entries) == 2
              and all(v.get("topicCount") == 10 for v in old_entries.values()),
              f"entries={len(old_entries)} topics={[v.get('topicCount') for v in old_entries.values()]}")
        old_docs = json.loads((hist_dir / "docs-check.json").read_text(encoding="utf-8"))
        check("p16_documentation_consolidated",
              old_docs.get("passed") is True and len(old_docs.get("documents", {})) >= 8,
              f"docs={len(old_docs.get('documents', {}))} passed={old_docs.get('passed')}")
    except Exception as exc:
        check("p15_ui_smoke_evidence", False, str(exc))

    try:
        old_conv = (old_spec_dir / "convergence.md").read_text(encoding="utf-8")
        old_review = all((old_spec_dir / name).is_file()
                         for name in ("review-round1.md", "review-round2.md"))
        old_ok = old_review and all(t in old_conv for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED"))
        check("p15_adversarial_review_converged", old_ok,
              f"reviewRounds={old_review} convergence={old_ok}")
    except Exception as exc:
        check("p15_adversarial_review_converged", False, str(exc))

    # 5f. P1.6.2 real read-only validation + gate coverage explanation/restoration.
    try:
        rv = json.loads((hist18 / "real-validation.json").read_text(encoding="utf-8"))
        first = rv.get("firstAnalysis", {})
        reopen = rv.get("reopen", {})
        real = rv.get("realSelection", {})
        reopen_diag = reopen.get("diagnostics", {})
        items = real.get("items", [])
        shots = list((hist18 / "real-ui-shots").glob("*.png"))
        rv_ok = (
            rv.get("passed") is True
            and all(v is True for v in rv.get("checks", {}).values())
            and rv.get("folderSnapshot", {}).get("unchangedMetadataOnly") is True
            and first.get("queueCount", 0) > 100
            and first.get("indexCount") == first.get("queueCount")
            and first.get("diagnostics", {}).get("contentReads", 0) > 0
            and reopen_diag.get("contentReads") == 0
            and reopen_diag.get("archiveOpens") == 0
            and reopen_diag.get("discHeaderReads") == 0
            and reopen_diag.get("chdInfoRuns") == 0
            and reopen_diag.get("indexReused") == reopen.get("queueCount")
            and rv.get("reopenIndexSignature", {}).get("unchanged") is True
            and reopen.get("idleReadBytes", 999999) <= 65536
            and reopen.get("idleWriteBytes", 999999) <= 65536
            and real.get("passed") is True and real.get("selectedCount", 0) >= 5
            and real.get("allIdentified") is True and real.get("logLookups") is True
            and real.get("noEncode") is True and real.get("idleQuiet") is True
            and len(items) >= 5 and all(i.get("selected") and i.get("identified") and i.get("cover")
                                        for i in items)
            and len(shots) >= 5
        )
        check("p162_index_reuse_real_validation", rv_ok,
              f"queue={first.get('queueCount')} reopenReads={reopen_diag.get('contentReads')} "
              f"reused={reopen_diag.get('indexReused')} indexUnchanged="
              f"{rv.get('reopenIndexSignature', {}).get('unchanged')} realSelected={real.get('selectedCount')} "
              f"realPassed={real.get('passed')} shots={len(shots)}")
    except Exception as exc:
        check("p162_index_reuse_real_validation", False, str(exc))

    try:
        cov = json.loads((hist18 / "gate-coverage.json").read_text(encoding="utf-8"))
        cov_ok = (cov.get("passed") is True and cov.get("historicalGate", {}).get("checks") == 37
                  and cov.get("p161Gate", {}).get("checks") == 35
                  and cov.get("delta") == -2
                  and len(cov.get("removedInP161", [])) == 7
                  and len(cov.get("addedInP161", [])) == 5
                  and len(cov.get("restoredInP162", [])) == 7
                  and len(cov.get("addedInP162", [])) == 4
                  and cov.get("targetGateCoverageAtLeast") == 44)
        check("p162_gate_coverage_restored", cov_ok,
              f"historical={cov.get('historicalGate', {}).get('checks')} "
              f"p161={cov.get('p161Gate', {}).get('checks')} delta={cov.get('delta')} "
              f"restored={len(cov.get('restoredInP162', []))} target=44 "
              f"preMutation={len(checks) + 1}")
    except Exception as exc:
        check("p162_gate_coverage_restored", False, str(exc))

    # 5g. P1.7 integrated module audit: specs, module matrix, adversarial reviews,
    # regressions and preserved 44-check gate coverage.
    spec17 = repo / "specs/011-p17-integrated-module-audit"
    try:
        spec17_names = ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                        "analysis.md", "convergence.md", "quickstart.md", "review-round1.md",
                        "review-round2.md", "checklists/requirements.md", "context.txt")
        missing_spec = [n for n in spec17_names if not (spec17 / n).is_file()]
        ctx17_path = spec17 / "context.txt"
        ctx17 = ctx17_path.read_text(encoding="utf-8").strip() if ctx17_path.is_file() else ""
        check("p17_spec_artifacts_context",
              not missing_spec and 0 < len(ctx17) <= 500,
              f"missing={missing_spec} contextChars={len(ctx17)}")
    except Exception as exc:
        check("p17_spec_artifacts_context", False, str(exc))

    try:
        conv17 = (spec17 / "convergence.md").read_text(encoding="utf-8")
        matrix_early = json.loads((historical_p17 / "module-matrix.json").read_text(encoding="utf-8"))
        rounds_ok = len(matrix_early.get("modules", [])) >= 15 and all(
            m.get("reviewRounds", 0) >= 2 for m in matrix_early.get("modules", []))
        conv_ok = all(t in conv17 for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED"))
        check("p17_adversarial_review_converged",
              conv_ok and rounds_ok
              and (spec17 / "review-round1.md").is_file()
              and (spec17 / "review-round2.md").is_file(),
              f"convergence={conv_ok} perModuleRounds={rounds_ok}")
    except Exception as exc:
        check("p17_adversarial_review_converged", False, str(exc))

    try:
        matrix = json.loads((historical_p17 / "module-matrix.json").read_text(encoding="utf-8"))
        modules = matrix.get("modules", [])
        expected_ids = {f"M{i:02d}" for i in range(1, 16)}
        found_ids = {m.get("module") for m in modules}
        rows_ok = expected_ids.issubset(found_ids) and all(
            all(m.get("severity", {}).get(k) == 0 for k in ("P0", "P1", "P2", "P3"))
            and m.get("rootCauses") and m.get("fixes") and m.get("tests")
            and m.get("reviewRounds", 0) >= 2 for m in modules)
        overall = matrix.get("overall", {})
        overall_ok = all(overall.get(k) == 0 for k in ("P0", "P1", "P2", "P3")) \
            and matrix.get("converged") is True
        check("p17_module_matrix_complete", rows_ok and overall_ok,
              f"modules={len(modules)} missing={sorted(expected_ids - found_ids)} "
              f"rows={rows_ok} overall={overall_ok}")
    except Exception as exc:
        check("p17_module_matrix_complete", False, str(exc))

    try:
        p17_ids = ["p17_validation_engine_self", "p17_logging_crash_self",
                   "p17_archive_index_self", "p17_tools_preferences_staging_self",
                   "p17_gate_coverage_preserved", "p17_spec_audit_evidence"]
        suite17 = {}
        if suite_report.is_file():
            suite17 = {r["id"]: r["status"]
                       for r in json.loads(suite_report.read_text(encoding="utf-8")).get("results", [])}
        check("p17_audit_regressions_verified",
              all(suite17.get(i) == "PASS" for i in p17_ids),
              f"p17Tests={ {i: suite17.get(i) for i in p17_ids} }")
    except Exception as exc:
        check("p17_audit_regressions_verified", False, str(exc))

    try:
        p162_gate = json.loads((dev / "p162/dev-gate-report.json").read_text(encoding="utf-8"))
        p162_names = set(p162_gate.get("checks", {}))
        cov_path = hist18 / "gate-coverage.json"
        cov17 = json.loads(cov_path.read_text(encoding="utf-8")) if cov_path.is_file() else {}
        p17_added = cov17.get("p17Added", [])
        # Checks recorded only after promotion run later in this same gate.
        post_promotion_checks = {
            "dev_candidate_hash_matches_staging", "dev_application_updated", "dev_data_preserved",
            "single_shortcut", "shortcut_metadata",
            "shortcut_isolated_startup_through_lnk_maximized_clean_exit",
            "production_2_7_0_untouched", "production_checksum_file_matches",
            "git_head_unchanged", "git_status_unchanged",
        }
        # The P1.8 required version update supersedes the P1.7 numeric-version check.
        check_aliases = {"version_unchanged_2_7_0": "version_updated_2_8_0"}
        missing_p162 = sorted(n for n in p162_names - set(checks) - post_promotion_checks
                              if check_aliases.get(n) not in checks)
        p17_added_ok = all(n in checks or n == "p17_gate_coverage_preserved" for n in p17_added)
        ok = (p162_gate.get("overall") == "PASS" and len(p162_names) == 44
              and not missing_p162
              and cov17.get("p162Gate", {}).get("checks") == 44
              and cov17.get("p17TargetAtLeast", 0) >= 49
              and len(p17_added) >= 5 and p17_added_ok)
        check("p17_gate_coverage_preserved", ok,
              f"p162Checks={len(p162_names)} missingFromP17={missing_p162} "
              f"p17Added={len(p17_added)} target={cov17.get('p17TargetAtLeast')}")
    except Exception as exc:
        check("p17_gate_coverage_preserved", False, str(exc))

    # 5h. P1.8 UI, details window, icons, progress, log, versioning and changelog.
    try:
        ui18 = json.loads((hist18 / "ui-evidence.json").read_text(encoding="utf-8"))
        p18ui = ui18.get("p18Ui", {})
        d18 = p18ui.get("data", {})
        details = d18.get("details", {})
        icons = d18.get("icons", {})
        log18 = d18.get("log", {})
        prog18 = d18.get("progress", {})
        details_ok = all(details.get(k) is True for k in (
            "opened", "owner", "title", "zoom200", "multiColumn", "scrollable", "fitRemoved",
            "escape", "noDownload", "screenshot", "narrowColumns", "closed"))
        icons_ok = (icons.get("symbolIcons") == 0 and icons.get("malformed") == 0
                    and icons.get("appIcons", 0) >= 12 and icons.get("nav") is True
                    and icons.get("actions") is True and icons.get("final") is True)
        log_ok = all(log18.get(k) is True for k in (
            "colors", "tokens", "filterErrors", "filterWarnings", "scrollable",
            "autoScrollOffPersisted", "keptReading", "autoScrollOnPersisted",
            "autoScrollLatest", "dynamic"))
        prog_ok = all(prog18.get(k) is True for k in (
            "monotonic", "done", "barsDone", "details", "output", "capturedDuring",
            "pauseActive", "pauseCleared", "pauseStatus", "pauseCompletedCurrent",
            "cancelActive", "cancelCleared", "cancelStatus", "cancelProgress",
            "cancelTelemetry", "cancelCleanup"))
        p18_shots = list((hist18 / "p18-ui" / "shots").glob("*.png"))
        p18_ui_ok = (ui18.get("passed") is True and p18ui.get("passed") is True
                     and d18.get("passed") is True
                     and d18.get("versionUi") is True and d18.get("changelogTopics") == 10
                     and details_ok and icons_ok and log_ok and prog_ok
                     and len(p18_shots) >= 6)
        check("p18_ui_evidence", p18_ui_ok,
              f"p18Ui={p18ui.get('passed')} details={details_ok} icons={icons_ok} "
              f"log={log_ok} progress={prog_ok} shots={len(p18_shots)}")
    except Exception as exc:
        check("p18_ui_evidence", False, str(exc))

    try:
        props_txt = (repo / "Directory.Build.props").read_text(encoding="utf-8")
        asm_txt = (repo / "fontes/Properties/AssemblyInfo.cs").read_text(encoding="utf-8")
        app_txt = (repo / "fontes/Properties/AppInfo.cs").read_text(encoding="utf-8")
        manifest_txt = (repo / "fontes/app.manifest").read_text(encoding="utf-8")
        publish_txt = (repo / "Publish.ps1").read_text(encoding="utf-8")
        build_txt = (repo / "fontes/build.ps1").read_text(encoding="utf-8")
        ver_check = json.loads((hist18 / "version-check.json").read_text(encoding="utf-8"))
        central_ok = (
            "<DiscForgeVersion>2.8.0</DiscForgeVersion>" in props_txt
            and "<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>" in props_txt
            and "[assembly: AssemblyVersion" not in asm_txt
            and "[assembly: AssemblyFileVersion" not in asm_txt
            and "typeof(AppInfo).Assembly.GetName().Version" in app_txt
            and 'version="2.8.0.0"' in manifest_txt
            and "Directory.Build.props" in publish_txt and "Directory.Build.props" in build_txt
            and ver_check.get("passed") is True and ver_check.get("version") == "2.8.0"
            and ver_check.get("displayVersion") == "2.8.0 DEV"
        )
        check("p18_version_centralized", central_ok,
              f"props=2.8.0 display={ver_check.get('displayVersion')} "
              f"selftest={ver_check.get('passed')}")
    except Exception as exc:
        check("p18_version_centralized", False, str(exc))

    try:
        spec18 = repo / "specs/012-p18-details-icons-progress-log-version"
        names18 = ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                   "analysis.md", "convergence.md", "quickstart.md", "review-round1.md",
                   "review-round2.md", "checklists/requirements.md", "context.txt")
        missing18 = [n for n in names18 if not (spec18 / n).is_file()]
        ctx18_path = spec18 / "context.txt"
        ctx18 = ctx18_path.read_text(encoding="utf-8").strip() if ctx18_path.is_file() else ""
        conv18 = (spec18 / "convergence.md").read_text(encoding="utf-8") \
            if (spec18 / "convergence.md").is_file() else ""
        conv18_ok = all(t in conv18 for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED"))
        check("p18_spec_artifacts_review_converged",
              not missing18 and 0 < len(ctx18) <= 500 and conv18_ok
              and (spec18 / "review-round1.md").is_file()
              and (spec18 / "review-round2.md").is_file(),
              f"missing={missing18} contextChars={len(ctx18)} convergence={conv18_ok}")
    except Exception as exc:
        check("p18_spec_artifacts_review_converged", False, str(exc))

    try:
        docs18 = json.loads((hist18 / "docs-check.json").read_text(encoding="utf-8"))
        cl18 = json.loads((hist18 / "changelog-check.json").read_text(encoding="utf-8"))
        e18 = cl18.get("entries", {})
        cl18_ok = (cl18.get("passed") is True and cl18.get("test", {}).get("passed") is True
                   and len(e18) == 2
                   and all(v.get("topicCount") == 10
                           and v.get("title", "").startswith("DiscForge CHD 2.8.0 DEV")
                           for v in e18.values()))
        check("p18_changelog_docs_evidence",
              docs18.get("passed") is True and len(docs18.get("documents", {})) >= 8 and cl18_ok,
              f"docs={len(docs18.get('documents', {}))} passed={docs18.get('passed')} "
              f"changelogEntries={len(e18)}")
    except Exception as exc:
        check("p18_changelog_docs_evidence", False, str(exc))

    try:
        p18_ids = ["p18_details_icons_self", "p18_progress_model_self",
                   "p18_progress_engine_self", "p18_log_flow_self",
                   "p18_version_changelog_self", "p18_ui_details_icons_progress_log",
                   "p18_gate_coverage_preserved", "p18_docs_version_spec_review_evidence"]
        suite18 = {}
        if suite_report.is_file():
            suite18 = {r["id"]: r["status"]
                       for r in json.loads(suite_report.read_text(encoding="utf-8")).get("results", [])}
        check("p18_regressions_verified",
              all(suite18.get(i) == "PASS" for i in p18_ids),
              f"p18Tests={ {i: suite18.get(i) for i in p18_ids} }")
    except Exception as exc:
        check("p18_regressions_verified", False, str(exc))

    try:
        p17_gate = json.loads((historical_p17 / "dev-gate-report.json").read_text(encoding="utf-8"))
        cov18 = json.loads((hist18 / "gate-coverage.json").read_text(encoding="utf-8"))
        p18_added = cov18.get("p18Added", [])
        check("p18_gate_coverage_preserved",
              p17_gate.get("overall") == "PASS" and len(p17_gate.get("checks", {})) == 49
              and cov18.get("passed") is True
              and cov18.get("p17Gate", {}).get("checks") == 49
              and cov18.get("p18TargetAtLeast", 0) >= 55
              and len(p18_added) >= 6
              and all(n in checks or n == "p18_gate_coverage_preserved" for n in p18_added),
              f"p17Checks={len(p17_gate.get('checks', {}))} p18Added={len(p18_added)} "
              f"target={cov18.get('p18TargetAtLeast')}")
    except Exception as exc:
        check("p18_gate_coverage_preserved", False, str(exc))

    # 5i. P2.0 release, fresh install, docs, GitHub Pages, compliance, cleanup and spec evidence.
    try:
        rel = json.loads((evidence_dir / "release-check.json").read_text(encoding="utf-8"))
        props_txt = (repo / "Directory.Build.props").read_text(encoding="utf-8")
        csproj_txt = (repo / "fontes/DiscForge-CHD.csproj").read_text(encoding="utf-8")
        appinfo_txt = (repo / "fontes/Properties/AppInfo.cs").read_text(encoding="utf-8")
        changelog_txt = (repo / "fontes/Properties/AppChangelog.cs").read_text(encoding="utf-8")
        staging_txt = (repo / "BuildTools/Tests/build_staging.py").read_text(encoding="utf-8")
        stable_txt = (repo / "fontes/build.ps1").read_text(encoding="utf-8")
        p20_ok = (
            rel.get("passed") is True and rel.get("version") == "2.8.0"
            and rel.get("stage") == "" and rel.get("displayVersion") == "2.8.0"
            and rel.get("assemblyVersion") == "2.8.0.0" and rel.get("fileVersion") == "2.8.0.0"
            and rel.get("productVersion") == "2.8.0"
            and rel.get("changelogTitle") == "DiscForge CHD 2.8.0 — 20/12/2026"
            and rel.get("devSelfTest", {}).get("passed") is True
            and "visible 2.8.0 DEV" in rel.get("devSelfTest", {}).get("detail", "")
            and rel.get("stableSelfTest", {}).get("passed") is True
            and "visible 2.8.0," in rel.get("stableSelfTest", {}).get("detail", "")
            and "2.8.0 DEV" not in rel.get("stableSelfTest", {}).get("detail", "")
            and "<DiscForgeVersion>2.8.0</DiscForgeVersion>" in props_txt
            and ">Stable</DiscForgeStage>" in props_txt
            and "DISCFORGE_STAGE_DEV" in csproj_txt and "DISCFORGE_STAGE_DEV" in appinfo_txt
            and "ApplyStage" in changelog_txt
            and "-p:DiscForgeStage=DEV" in staging_txt and "-p:DiscForgeStage=Stable" in stable_txt)
        check("p20_release_stage_centralized", p20_ok,
              f"stable={rel.get('displayVersion')} stage='{rel.get('stage')}' "
              f"dev={rel.get('devSelfTest', {}).get('passed')} stableSelf={rel.get('stableSelfTest', {}).get('passed')}")
    except Exception as exc:
        check("p20_release_stage_centralized", False, str(exc))

    try:
        rel = json.loads((evidence_dir / "release-check.json").read_text(encoding="utf-8"))
        pkg = rel.get("package", {})
        pkg_path = repo / pkg.get("path", "")
        manifest = rel.get("manifest", {})
        notes = rel.get("releaseNotes", {})
        corr = rel.get("correspondingSource", {})
        corr_path = repo / corr.get("path", "")
        clean = rel.get("cleanContentChecks", {})
        src = rel.get("sourceArchive", {})
        src_path = repo / src.get("path", "")
        ok = (rel.get("passed") is True
              and pkg_path.is_file() and sha256(pkg_path) == pkg.get("sha256")
              and pkg_path.stat().st_size == pkg.get("bytes")
              and manifest.get("matchesApplication") is True and manifest.get("files", 0) > 500
              and rel.get("sha256File", {}).get("matches") is True
              and notes.get("topics") == 10 and notes.get("bytes", 0) > 500
              and corr_path.is_file() and sha256(corr_path) == corr.get("sha256")
              and corr.get("separateFromPortable") is True
              and corr.get("containsMameArchive") is True
              and corr.get("containsWrapperSource") is True
              and corr.get("containsSourceOffer") is True
              and corr.get("containsBuildScripts") is True
              and corr.get("sha256SumsVerified") is True
              and src_path.is_file() and sha256(src_path) == src.get("sha256")
              and src.get("containsRequired") is True and src.get("excludedIgnored") is True
              and rel.get("packagedDocsMatchRepo") is True
              and rel.get("packagedDocsLinksOk") is True
              and all(clean.get(k) is True for k in (
                  "noSourceCode", "noTestsOrFixtures", "noDevDocs", "noUserData", "noLogsOrIndex",
                  "noStoredCovers", "noPrivatePaths", "noCorrespondingSourceInsideZip", "noOldChdman"))
              )
        check("p20_clean_release_package", ok,
              f"zip={pkg.get('bytes')}B/{str(pkg.get('sha256', ''))[:12]} manifestFiles={manifest.get('files')} "
              f"corr={corr.get('bytes')}B source={src.get('files')} docsMatch={rel.get('packagedDocsMatchRepo')} "
              f"links={rel.get('packagedDocsLinksOk')} clean={all(clean.values())}")
    except Exception as exc:
        check("p20_clean_release_package", False, str(exc))

    try:
        fresh = json.loads((evidence_dir / "fresh-install.json").read_text(encoding="utf-8"))
        st = fresh.get("startup", {})
        ok = (fresh.get("passed") is True and fresh.get("extractedOutsideRepo") is True
              and fresh.get("independentOfDotnetRoot") is True
              and st.get("startupCheck") is True and st.get("maximized") is True
              and st.get("state") == "Maximized" and st.get("version") == "2.8.0"
              and st.get("stage") == "" and st.get("profileCount") == 6
              and st.get("customProfiles") == 0 and st.get("queue") == 0
              and st.get("running") is False and st.get("fresh") is True
              and st.get("inputEmpty") is True and st.get("outputEmpty") is True
              and st.get("language") == "en" and st.get("deleteOriginal") is False
              and st.get("autoIdentify") is True and st.get("online") is True
              and st.get("loadCovers") is True and st.get("saveCover") is False
              and st.get("chdmanPreference") == "auto"
              and st.get("chdmanFile") in ("chdman-amd-zen3.exe", "chdman-x64.exe")
              and bool(st.get("chdmanVariant")) and bool(st.get("chdmanReason"))
              and bool(st.get("mameVersion")) and st.get("preferencesUnderIsolatedRoot") is True
              and st.get("noDevDataInherited") is True and st.get("webView2Native") is True)
        check("p20_fresh_install_isolated", ok,
              f"extractedOutsideRepo={fresh.get('extractedOutsideRepo')} version={st.get('version')} "
              f"maximized={st.get('maximized')} profiles={st.get('profileCount')} "
              f"inputEmpty={st.get('inputEmpty')} outputEmpty={st.get('outputEmpty')} chdman={st.get('chdmanFile')}")
    except Exception as exc:
        check("p20_fresh_install_isolated", False, str(exc))

    try:
        cap = json.loads((evidence_dir / "ui-capture.json").read_text(encoding="utf-8"))
        shots = cap.get("screenshots", {})
        ok = (cap.get("passed") is True and cap.get("version") == "2.8.0"
              and cap.get("stage") == "" and cap.get("displayVersion") == "2.8.0"
              and cap.get("maximized") is True and cap.get("fresh") is True
              and cap.get("profileCount") == 6 and cap.get("inputEmpty") is True
              and cap.get("outputEmpty") is True and set(shots) >= {"conversion.png", "settings.png", "about.png"}
              and all(v.get("nonBlank") is True and v.get("width", 0) >= 900 and v.get("height", 0) >= 500
                      and v.get("docsShaMatches") is True and v.get("bytes", 0) > 5000
                      for v in shots.values()))
        check("p20_ui_capture_28_screenshots", ok,
              f"captured={sorted(shots)} version={cap.get('version')} docsSha={all(v.get('docsShaMatches') for v in shots.values())}")
    except Exception as exc:
        check("p20_ui_capture_28_screenshots", False, str(exc))

    try:
        docs = json.loads((evidence_dir / "docs-check.json").read_text(encoding="utf-8"))
        ok = (docs.get("passed") is True and docs.get("releaseTopics") == 10
              and docs.get("publicDevLabels") is False and not docs.get("brokenLinks")
              and len(docs.get("documents", {})) >= 18
              and all(v.get("ok") is True for v in docs.get("documents", {}).values()))
        check("p20_docs_english_modernized", ok,
              f"documents={len(docs.get('documents', {}))} topics={docs.get('releaseTopics')} "
              f"brokenLinks={len(docs.get('brokenLinks', []))}")
    except Exception as exc:
        check("p20_docs_english_modernized", False, str(exc))

    try:
        pages = json.loads((evidence_dir / "pages-check.json").read_text(encoding="utf-8"))
        headless = pages.get("headless", {}).get("screenshots", {})
        ok = (pages.get("passed") is True and len(pages.get("pages", {})) == 6
              and pages.get("linkChecks") is True and pages.get("cssAndAccessibility") is True
              and pages.get("placeholderChecks") is True
              and len(headless) >= 6
              and all(v.get("nonBlank") is True and v.get("width", 0) >= 1000 and v.get("height", 0) >= 700
                      and v.get("bytes", 0) > 5000 for v in headless.values())
              and pages.get("downloadChecksumMatchesPackage") is True
              and pages.get("noExternalFrameworks") is True)
        check("p20_github_pages_and_links", ok,
              f"pages={len(pages.get('pages', {}))} headless={len(headless)} "
              f"links={pages.get('linkChecks')} placeholders={pages.get('placeholderChecks')}")
    except Exception as exc:
        check("p20_github_pages_and_links", False, str(exc))

    try:
        comp = json.loads((evidence_dir / "compliance-check.json").read_text(encoding="utf-8"))
        publish_txt = (repo / "Publish.ps1").read_text(encoding="utf-8")
        ok = (comp.get("passed") is True and comp.get("complianceStatus") == "open-blocked"
              and comp.get("legalClearance") is False and len(comp.get("remainingBlockers", [])) > 0
              and comp.get("components", {}).get("version") == "2.8.0"
              and comp.get("components", {}).get("status") == "open-blocked"
              and comp.get("components", {}).get("hashesOk") is True
              and comp.get("sbom", {}).get("version") == "2.8.0"
              and comp.get("sbom", {}).get("status") == "open-blocked"
              and comp.get("sbom", {}).get("hashesOk") is True
              and comp.get("thirdParty", {}).get("en") is True
              and comp.get("thirdParty", {}).get("pt") is True
              and comp.get("thirdParty", {}).get("xlenore") is True
              and comp.get("mameNotice", {}).get("openBlocked") is True
              and comp.get("mameNotice", {}).get("hasP20") is True
              and comp.get("mameNotice", {}).get("hasA5da980") is True
              and comp.get("correspondingSourcePrepared") is True
              and comp.get("correspondingSourceInPortableZip") is False
              and comp.get("coverSourcesOpen") is True
              and comp.get("notLegalClearance") is True
              and comp.get("publicationGuard") is True
              and "complianceStatus -ne 'cleared'" in publish_txt)
        check("p20_compliance_materials_and_publication_guard", ok,
              f"status={comp.get('complianceStatus')} legalClearance={comp.get('legalClearance')} "
              f"sourcePrepared={comp.get('correspondingSourcePrepared')} guard={comp.get('publicationGuard')} "
              f"blockers={len(comp.get('remainingBlockers', []))}")
    except Exception as exc:
        check("p20_compliance_materials_and_publication_guard", False, str(exc))

    try:
        cleanup = json.loads((evidence_dir / "cleanup-report.json").read_text(encoding="utf-8"))
        gitignore = (repo / ".gitignore").read_text(encoding="utf-8")
        removed_txt = json.dumps(cleanup.get("removed", []))
        ok = (cleanup.get("passed") is True and cleanup.get("freedBytes", 0) > 0
              and "versions/DEV/p11" in removed_txt
              and not (dev / "p11").exists()
              and len(cleanup.get("preserved", [])) >= 2
              and cleanup.get("productionFiles") == 571
              and all(p in gitignore for p in ("versions/", "**/bin/", "**/obj/", "*.log", "*.tmp", ".env"))
              and cleanup.get("privateScanClean") is True)
        check("p20_cleanup_private_data_gitignore", ok,
              f"freedBytes={cleanup.get('freedBytes')} removed={len(cleanup.get('removed', []))} "
              f"productionFiles={cleanup.get('productionFiles')}")
    except Exception as exc:
        check("p20_cleanup_private_data_gitignore", False, str(exc))

    try:
        spec20 = repo / "specs/013-p20-release-docs-pages"
        names20 = ("spec.md", "plan.md", "research.md", "data-model.md", "tasks.md",
                   "analysis.md", "convergence.md", "quickstart.md", "review-round1.md",
                   "review-round2.md", "checklists/requirements.md", "context.txt")
        missing20 = [n for n in names20 if not (spec20 / n).is_file()]
        ctx20_path = spec20 / "context.txt"
        ctx20 = ctx20_path.read_text(encoding="utf-8").strip() if ctx20_path.is_file() else ""
        conv20 = (spec20 / "convergence.md").read_text(encoding="utf-8") \
            if (spec20 / "convergence.md").is_file() else ""
        rev1 = (spec20 / "review-round1.md").read_text(encoding="utf-8") \
            if (spec20 / "review-round1.md").is_file() else ""
        rev2 = (spec20 / "review-round2.md").read_text(encoding="utf-8") \
            if (spec20 / "review-round2.md").is_file() else ""
        ok = (not missing20 and 0 < len(ctx20) <= 500
              and all(t in conv20 for t in ("P0=0", "P1=0", "P2=0", "P3=0", "CONVERGED"))
              and len(rev1) > 200 and len(rev2) > 200
              and "Pending" not in rev1 and "Pending" not in rev2
              and "pending" not in conv20.lower()
              and (repo / "specs/README.md").is_file()
              and (repo / ".specify/memory/constitution.md").is_file())
        check("p20_spec_review_converged", ok,
              f"missing={missing20} contextChars={len(ctx20)} convergence={all(t in conv20 for t in ('P0=0','P1=0','P2=0','P3=0','CONVERGED'))}")
    except Exception as exc:
        check("p20_spec_review_converged", False, str(exc))

    try:
        p18_gate = json.loads((hist18 / "dev-gate-report.json").read_text(encoding="utf-8"))
        p18_names = set(p18_gate.get("checks", {}))
        cov20 = json.loads((evidence_dir / "gate-coverage.json").read_text(encoding="utf-8"))
        post_promotion_p18 = {
            "dev_candidate_hash_matches_staging", "dev_application_updated", "dev_data_preserved",
            "single_shortcut", "shortcut_metadata",
            "shortcut_isolated_startup_through_lnk_maximized_clean_exit",
            "production_2_7_0_untouched", "production_checksum_file_matches",
            "git_head_unchanged", "git_status_unchanged",
        }
        missing_p18 = sorted(p18_names - set(checks) - post_promotion_p18)
        ok = (p18_gate.get("overall") == "PASS" and len(p18_names) == 55
              and all(v.get("ok") is True for v in p18_gate.get("checks", {}).values())
              and not missing_p18
              and cov20.get("passed") is True
              and cov20.get("p18Gate", {}).get("checks") == 55
              and cov20.get("p20TargetAtLeast", 0) >= 65
              and len(cov20.get("p20Added", [])) >= 10
              and all(n in checks or n == "p20_gate_coverage_preserved" for n in cov20.get("p20Added", [])))
        check("p20_gate_coverage_preserved", ok,
              f"p18Checks={len(p18_names)} missingP18={missing_p18} "
              f"postPromotionCheckedLater={len(post_promotion_p18)} "
              f"p20Added={len(cov20.get('p20Added', []))} target={cov20.get('p20TargetAtLeast')}")
    except Exception as exc:
        check("p20_gate_coverage_preserved", False, str(exc))

    # 6. Fail-closed: no DEV application/shortcut/data mutation if any check above failed.
    if fail_before_mutation("before-promotion"):
        return 1

    # 7. Promote staging to versions/DEV/application atomically by full hash, preserving DEV data.
    candidate = dev / f"application.new-{int(time.time())}"
    backup = dev / "application.previous"
    if candidate.exists():
        shutil.rmtree(candidate)
    shutil.copytree(staging, candidate)
    staging_hashes = snapshot_tree(staging)
    candidate_hashes = snapshot_tree(candidate)
    same_files = staging_hashes == candidate_hashes and len(staging_hashes) > 0
    check("dev_candidate_hash_matches_staging", same_files,
          f"files={len(candidate_hashes)} staging={len(staging_hashes)}")
    promoted = False
    if not same_files:
        shutil.rmtree(candidate, ignore_errors=True)
    else:
        try:
            if dev_app.exists():
                if backup.exists():
                    shutil.rmtree(backup)
                dev_app.rename(backup)
            try:
                candidate.rename(dev_app)
                promoted = True
            except Exception:
                if not dev_app.exists() and backup.exists():
                    backup.rename(dev_app)
                elif dev_app.exists() and backup.exists():
                    shutil.rmtree(backup, ignore_errors=True)
                raise
            check("dev_application_updated", True,
                  f"files={len(candidate_hashes)} backup={backup.name}")
        except Exception as exc:
            check("dev_application_updated", False, str(exc))
            try:
                if not dev_app.exists() and backup.exists():
                    backup.rename(dev_app)
                elif dev_app.exists() and backup.exists():
                    shutil.rmtree(backup, ignore_errors=True)
            except Exception as rollback_exc:
                errors.append(f"pre-report rollback error: {rollback_exc}")
        if not promoted and candidate.exists():
            shutil.rmtree(candidate, ignore_errors=True)

    data_after = snapshot_meta(dev_data)
    check("dev_data_preserved", data_before == data_after,
          f"before={len(data_before)} after={len(data_after)}")
    if errors:
        if promoted:
            try:
                if dev_app.exists():
                    shutil.rmtree(dev_app, ignore_errors=True)
                if backup.exists():
                    backup.rename(dev_app)
            except Exception as exc:
                errors.append(f"post-promotion rollback error: {exc}")
        fail_before_mutation("after-promotion")
        return 1

    # 8. Single shortcut + launch through the actual .lnk on an isolated desktop (rollback on failure).
    desktop = Path(os.path.expanduser("~")) / "Desktop"
    public_desktop = Path(r"C:\Users\Public\Desktop")
    existing_lnk = desktop / f"{args.shortcut_name}.lnk"
    old_lnk_bytes = existing_lnk.read_bytes() if existing_lnk.is_file() else None
    shortcut_ok = promoted
    shortcut_error = ""
    info = {}
    try:
        lnk = update_shortcut(desktop, dev_app, args.shortcut_name)
        links = [p for p in list(desktop.glob("*.lnk")) + (list(public_desktop.glob("*.lnk"))
                 if public_desktop.exists() else [])
                 if p.stem.lower() == args.shortcut_name.lower()]
        single_ok = len(links) == 1 and links[0] == lnk
        info = resolve_shortcut(lnk)
        expected_target = str((dev_app / "DiscForge-CHD.exe").resolve())
        expected_icon = str((dev_app / "app/Assets/discforge.ico").resolve()) + ",0"
        meta_ok = (Path(info["target"]).resolve() == Path(expected_target).resolve()
                   and Path(info["working_directory"]).resolve() == dev_app.resolve()
                   and info["icon"].lower() == expected_icon.lower())
        startup_dir = Path(tempfile.mkdtemp(prefix="discforge-startup-"))
        startup_report = startup_dir / "startup.txt"
        startup_data = startup_dir / "data"
        # Fresh isolated startup data avoids scanning the owner's real collection
        # during gate validation; queue restore uses controlled fixtures in suite.
        startup_data.mkdir()
        startup_ok = False
        startup_detail = ""
        try:
            if single_ok and meta_ok:
                rc, startup_text = launch_shortcut_startup(
                    lnk, startup_dir, startup_report, Path(info["working_directory"]), startup_data)
                startup_ok = (rc == 0 and "StartupCheck=OK" in startup_text
                              and "Maximized=True" in startup_text and "State=Maximized" in startup_text
                              and "ProfileCount=6" in startup_text
                              and "Version=2.8.0 DEV" in startup_text
                              and "WebView2=Not used (native charts)" in startup_text)
                startup_detail = f"rc={rc} " + startup_text.replace("\n", " | ")[:500]
            else:
                startup_detail = "shortcut metadata/single check failed"
        finally:
            shutil.rmtree(startup_dir, ignore_errors=True)
        check("single_shortcut", single_ok, f"links={[str(x) for x in links]}")
        check("shortcut_metadata", meta_ok, f"target={info.get('target')} cwd={info.get('working_directory')} icon={info.get('icon')}")
        check("shortcut_isolated_startup_through_lnk_maximized_clean_exit", startup_ok, startup_detail)
        if not (single_ok and meta_ok and startup_ok):
            shortcut_ok = False
            shortcut_error = startup_detail or "shortcut validation failed"
    except Exception as exc:
        shortcut_ok = False
        shortcut_error = f"{type(exc).__name__}: {exc}"
        check("single_shortcut", False, shortcut_error)
        check("shortcut_isolated_startup_through_lnk_maximized_clean_exit", False, shortcut_error)

    rolled_back = False
    if not shortcut_ok and promoted:
        try:
            if dev_app.exists():
                shutil.rmtree(dev_app, ignore_errors=True)
            if backup.exists():
                backup.rename(dev_app)
            if old_lnk_bytes is not None:
                existing_lnk.write_bytes(old_lnk_bytes)
            elif existing_lnk.exists():
                existing_lnk.unlink()
            rolled_back = True
        except Exception as exc:
            shortcut_error += f"; rollback error: {exc}"
        check("rolled_back_to_previous_dev_after_shortcut_failure", rolled_back,
              f"promoted={promoted} rolledBack={rolled_back} detail={shortcut_error}")

    # 9. Production untouched, checksum file matches, git state unchanged, no commit/push.
    post_cleanup = {}
    if promoted and shortcut_ok and not errors:
        for label, target in (("previousDevApplication", backup),
                              ("devStaging", repo / "versions/DEV.staging")):
            if target.exists():
                files = [p for p in target.rglob("*") if p.is_file()]
                bytes_freed = sum(p.stat().st_size for p in files)
                shutil.rmtree(target, ignore_errors=True)
                post_cleanup[label] = {"path": str(target), "files": len(files),
                                       "bytes": bytes_freed, "removed": not target.exists()}
        if post_cleanup:
            (evidence_dir / "post-promotion-cleanup.json").write_text(
                json.dumps({"phase": "P2.0", "removed": post_cleanup}, indent=2), encoding="utf-8")
    prod_after = snapshot_content(prod)
    check("production_2_7_0_untouched", prod_before == prod_after == baseline_prod,
          f"files={len(prod_after)} baseline={len(baseline_prod)}")
    prod_sha_ok = False
    try:
        sha_lines = [line.split() for line in (prod / "SHA256.txt").read_text(encoding="utf-8").splitlines() if line.strip()]
        prod_sha_ok = len(sha_lines) > 0 and all(
            len(parts) >= 2 and (prod / parts[-1].lstrip("*")).is_file()
            and sha256(prod / parts[-1].lstrip("*")).lower() == parts[0].lower()
            for parts in sha_lines)
    except Exception:
        prod_sha_ok = False
    check("production_checksum_file_matches", prod_sha_ok, "SHA256.txt verified against files")
    head_after = run(["git", "rev-parse", "HEAD"], repo).stdout.strip()
    status_after = run(["git", "status", "--porcelain"], repo).stdout
    check("git_head_unchanged", head_before == head_after == expected_head,
          f"before={head_before[:12]} after={head_after[:12]} baseline={expected_head[:12]}")
    check("git_status_unchanged", status_before == status_after,
          f"entries={len(status_before.splitlines())}")

    # 10. Written report.
    report = report_base(errors)
    report.update({
        "staging": {"path": str(staging), "files": len(staging_hashes),
                    "appSha256": app_sha, "dllSha256": dll_sha},
        "dev": {"application": str(dev_app), "backup": str(backup),
                "dataFiles": len(data_after), "rolledBack": rolled_back},
        "production": {"path": str(prod), "files": len(prod_after),
                       "sha256SnapshotUnchanged": prod_after == baseline_prod,
                       "baseline": str(baseline_path)},
        "shortcut": info,
        "postPromotionCleanup": post_cleanup,
        "git": {"branch": branch, "head": head_after, "commit": False, "push": False},
        "suite": {"total": total, "counts": counts},
    })
    report_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"DEV_GATE={report['overall']} checks={len(checks)} errors={len(errors)} report={report_path}")
    for name, item in checks.items():
        print(f"  {'PASS' if item['ok'] else 'FAIL'} {name}: {item['detail']}")
    return 0 if not errors else 1


if __name__ == "__main__":
    raise SystemExit(main())
