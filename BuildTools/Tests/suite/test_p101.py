"""P1.0.1 tests: UI refinement, responsive/ultrawide/native telemetry, real conversion evidence and representative benchmarks."""
from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path
from suite import common
from suite.isolated_desktop import run_on_isolated_desktop

REPO = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO / "BuildTools/Tests"))
import p101_common  # noqa: E402


def _smoke(ctx, data_root: Path, report_path: Path, timeout: int = 240) -> dict:
    data_root.mkdir(parents=True, exist_ok=True)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    rc = run_on_isolated_desktop(ctx.app, ["--ui-smoke", str(report_path)], cwd=ctx.app_root,
                                 env=ctx.env({"CHDOPT_DATA_ROOT": str(data_root)}), timeout=timeout)
    text = report_path.read_text(encoding="utf-8", errors="replace") if report_path.is_file() else ""
    if not text or text.startswith("FAILURE:"):
        raise AssertionError(f"smoke failed rc={rc}: {text[:1200]}")
    values = {}
    for line in text.splitlines():
        if "=" in line:
            k, v = line.split("=", 1)
            values[k.strip()] = v.strip()
    values["_rc"] = rc
    values["_text"] = text
    return values


def _png_info(path: Path) -> tuple[int, int, int]:
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise AssertionError(f"not PNG: {path}")
    width = int.from_bytes(data[16:20], "big")
    height = int.from_bytes(data[20:24], "big")
    return width, height, len(data)


@common.test("p101_ui_refinement_responsive_ultrawide_native_telemetry", "ui-smoke",
             "P1.0.1 UI refinement: modes/ultrawide/DPI, processing horizontal, log adaptive/maximize/dedupe/autoscroll, native telemetry, real vs simulated", 300)
def ui_refinement(ctx):
    work = ctx.test_dir("p101_ui_refinement")
    r = _smoke(ctx, work / "data", work / "report.txt")
    for key in ("WinUI3", "Navigation", "TitleBar", "Shell", "Maximized layout", "MaximizedStartup",
                "Progress/Timer", "Speed", "LogPanel", "LogFilter", "LogExport", "LogBurst",
                "LogMaximize", "LogAdaptive", "LogDedupe", "LogAutoScrollNoLoss", "ProcessingHorizontal",
                "CoverProportional", "GameFacts", "GameFactsMapping", "Responsive", "Persistence",
                "Accessibility", "Reflow after language", "HighContrastMapping", "PaletteContrast",
                "HighContrastSimulated", "Profiles"):
        if r.get(key) != "OK":
            raise AssertionError(f"{key}={r.get(key)}")
    if r.get("Telemetry") != "OK" or int(r.get("TelemetryHistory", "0") or 0) < 1:
        raise AssertionError(f"native telemetry not ready: {r.get('Telemetry')} history={r.get('TelemetryHistory')}")
    if r.get("WebView2") != "Not used (native charts)":
        raise AssertionError(f"WebView2 status={r.get('WebView2')}")
    for key, exp in {"Size1280x720": "mode=2", "Size1366x768": "mode=2",
                     "Size1920x1080": "mode=3", "Size2560x1440": "mode=3",
                     "Size900x900": "mode=1", "Size620x900": "mode=0",
                     "DPI125Shot": "mode=1", "DPI150Shot": "mode=1", "DPI200Shot": "mode=0"}.items():
        if exp not in r.get(key, ""):
            raise AssertionError(f"{key}={r.get(key)} expected {exp}")
    if r.get("Simulated4K") != "3" or r.get("SimulatedUltraWide") != "3":
        raise AssertionError("simulated 4K/ultrawide evidence missing")
    if r.get("DPI100") != "3" or r.get("DPI125") != "2" or r.get("DPI150") != "2" or r.get("DPI200") != "1":
        raise AssertionError("DPI simulation modes wrong")
    text = r.get("_text", "")
    for marker in ("RealSizes=", "SimulatedSizes=", "LogMaximizeDetail=", "CoverDetail=",
                   "LogHeights=", "Size4KNote=SIMULATED"):
        if marker not in text:
            raise AssertionError(f"missing evidence marker {marker}")
    suffixes = [
        ".png", ".maximized.png", ".maximized-restored.png", ".1280x720.png", ".1280x720-log.png",
        ".1366x768.png", ".1920x1080.png", ".2560x1440.png", ".4k-simulated.png", ".dpi125.png",
        ".dpi150.png", ".dpi200.png", ".narrow.png", ".minimal.png", ".minimal-ptbr.png", ".manual.png",
        ".settings.png", ".about.png", ".telemetry.png", ".highcontrast-simulated.png", ".log-maximized.png"
    ]
    for suffix in suffixes:
        shot = work / f"report.txt{suffix}"
        if not shot.is_file() or shot.stat().st_size < 500:
            raise AssertionError(f"missing screenshot {shot.name}")
    for name, min_w in (("report.txt.1920x1080.png", 1850), ("report.txt.telemetry.png", 1850)):
        width, height, size = _png_info(work / name)
        if width < min_w or height < 980 or size < 20000:
            raise AssertionError(f"{name} invalid/blank risk {width}x{height} bytes={size}")
    sample = text.split("LogHeights=", 1)[1].split("\n", 1)[0]
    a, b = [int(float(x)) for x in sample.split("->")]
    if b <= a:
        raise AssertionError(f"log height not adaptive: {sample}")
    if not any(line.startswith("Size900x900=") and "|game=" in line for line in text.splitlines()):
        raise AssertionError("medium layout evidence missing")
    return "modes 3-col/4-col/ultrawide/DPI, horizontal processing, adaptive/maximizable log, native telemetry, 21 screenshots OK"


@common.test("p101_real_conversion_ui_evidence", "ui-smoke",
             "Real conversion on isolated desktop: real telemetry history/metrics, log steps, verified/extracted CHD and non-blank screenshots", 300)
def real_conversion_ui(ctx):
    work = ctx.test_dir("p101_real_conversion")
    out = work / "evidence"
    cp = subprocess.run([sys.executable, "-B", str(REPO / "BuildTools/Tests/run_real_conversion_ui.py"),
                         "--app", str(ctx.app), "--out", str(out), "--size-mb", "64"],
                        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=280)
    report_path = out / "report.json"
    if cp.returncode != 0 or not report_path.is_file():
        raise AssertionError(f"real conversion UI failed rc={cp.returncode} {cp.stdout[-500:]} {cp.stderr[-500:]}")
    data = json.loads(report_path.read_text(encoding="utf-8"))
    if data.get("passed") is not True or data.get("maximizedStartup") is not True:
        raise AssertionError(f"real conversion report not passed: {data.get('error') or data.get('runner')}")
    verify = data.get("verify", {})
    if verify.get("ok") is not True or verify.get("outputsOk") is not True:
        raise AssertionError(f"output CHD verify/all outputs failed: {verify}")
    extraction = data.get("extraction", {})
    if extraction.get("ok") is not True:
        raise AssertionError(f"extraction/SHA-256 integrity failed: {extraction}")
    capture_checks = data.get("captureChecks", {})
    if (capture_checks.get("ok") is not True or data.get("runner", {}).get("exitCode") != 0
            or data.get("captureDetails", {}).get("converting", {}).get("stagePercent", 0) <= 0
            or data.get("captureDetails", {}).get("convertingLate", {}).get("stagePercent", 0)
                <= data.get("captureDetails", {}).get("converting", {}).get("stagePercent", 0)):
        raise AssertionError(f"active-encoding capture metadata invalid: {capture_checks}")
    effective = data.get("effective", {})
    if effective.get("command") not in ("createcd", "createdvd") or data.get("detectedMedia") not in ("CD", "DVD"):
        raise AssertionError(f"effective media/command not recorded: {effective} / {data.get('detectedMedia')}")
    if data.get("sourceFingerprint") != p101_common.source_fingerprint(ctx.repo):
        raise AssertionError("real conversion evidence source fingerprint is stale")
    fixture = data.get("fixture", {})
    if fixture.get("minimal_iso9660") is not True or fixture.get("bytes", 0) < 64 * 1024 * 1024:
        raise AssertionError(f"real conversion fixture invalid: {fixture}")
    metrics = data.get("metrics", {})
    if (data.get("samples") is None or len(data["samples"]) < 2
            or metrics.get("maxCpuPercent", 0) <= 0
            or metrics.get("maxDiskMiBps", 0) <= 0
            or metrics.get("maxSpeedMiBps", 0) <= 0
            or (metrics.get("maxStagePercent", 0) <= 0 and metrics.get("maxBatchPercent", 0) <= 0)):
        raise AssertionError(f"real telemetry/metrics insufficient: {metrics} samples={len(data.get('samples', []))}")
    checks = data.get("logChecks", {})
    if not all(checks.get(k) for k in ("profile", "encode", "verify", "done", "toolOutput")):
        raise AssertionError(f"real conversion log checks failed: {checks}")
    outputs = data.get("outputs", [])
    if len(outputs) != 1 or outputs[0].get("version") != effective.get("chdVersion") or outputs[0].get("bytes", 0) <= 0:
        raise AssertionError(f"real conversion output invalid: {outputs}")
    shots = data.get("screenshotStats", {})
    if len(shots) < 3 or not all(v.get("nonBlank") and v.get("width", 0) >= 1800 for v in shots.values()):
        raise AssertionError(f"real conversion screenshots invalid/blank: {shots}")
    return (f"verified/extracted CHD v{outputs[0]['version']} {outputs[0]['bytes']} bytes "
            f"({effective.get('profileId')}/{data.get('detectedMedia')}); samples={len(data['samples'])} "
            f"CPU={metrics['maxCpuPercent']:.1f}% disk={metrics['maxDiskMiBps']:.1f}MiB/s "
            f"speed={metrics['maxSpeedMiBps']:.1f}MiB/s; {len(shots)} non-blank screenshots")


@common.test("p101_representative_benchmark_report", "conversion",
             "Historical representative 64-512MB mixed fixture benchmark artifact (>=3-run metrics/integrity/comparisons; no new benchmark rerun)", 60)
def representative_bench(ctx):
    report = ctx.repo / "versions/DEV/p13-p14/profile-benchmarks-representative.json"
    if not report.is_file():
        report = ctx.repo / "versions/DEV/p101/profile-benchmarks-representative.json"
    if not report.is_file():
        raise common.TestBlocked("local historical representative benchmark artifact not present (ignored under versions/DEV)")
    data = json.loads(report.read_text(encoding="utf-8"))
    env = data.get("environment", {})
    size_mb = env.get("fixture_size_mb", 0)
    if not (64 <= size_mb <= 512) or env.get("runs_per_variant", 0) < 3:
        raise AssertionError(f"fixture size/runs invalid: size={size_mb} runs={env.get('runs_per_variant')}")
    if env.get("parallelism") != 1 or env.get("priority") != "BELOW_NORMAL_PRIORITY_CLASS":
        raise AssertionError(f"resource limits not recorded: {env}")
    # P1.5: no new benchmarks. The historical artifact remains linked to its
    # recorded source fingerprint (pre-P1.5); fixture generator and integrity are
    # still verified deterministically.
    historical_fp = env.get("source_fingerprint", "")
    if len(historical_fp) != 64 or any(c not in "0123456789abcdef" for c in historical_fp.lower()):
        raise AssertionError(f"historical benchmark source fingerprint missing/invalid: {historical_fp}")
    if env.get("generator_sha256") != p101_common.sha256_file(REPO / "BuildTools/Tests/p101_fixtures.py"):
        raise AssertionError("representative benchmark generator hash mismatch")
    fixtures = env.get("fixtures", {})
    cd = fixtures.get("cd_multitrack", {})
    dvd = fixtures.get("dvd_iso", {})
    if cd.get("audio_tracks") != 2 or cd.get("data_sectors", 0) <= 0 or cd.get("bytes", 0) < 64 * 1024 * 1024:
        raise AssertionError(f"CD multi-track fixture invalid: {cd}")
    if dvd.get("bytes", 0) < 64 * 1024 * 1024 or dvd.get("minimal_iso9660") is not True:
        raise AssertionError(f"DVD ISO fixture invalid: {dvd}")
    for fx in (cd, dvd):
        joined = " ".join(fx.get("composition", [])).lower()
        for term in ("structured", "entropy", "repeated", "pcm"):
            if term not in joined:
                raise AssertionError(f"fixture composition missing {term}: {joined}")
    if not data.get("allIntegrity"):
        raise AssertionError("representative benchmark integrity false")
    variants = data.get("variants", [])
    ids = {v["profileId"] for v in variants}
    if ids != {"ps1-performance", "ps1-smallest", "ps2-performance", "ps2-smallest", "legacy-v4", "manual"}:
        raise AssertionError(f"benchmark profile coverage wrong: {ids}")
    if len(variants) != 10:
        raise AssertionError(f"expected 10 variants (incl PS2 CD/DVD), got {len(variants)}")
    for v in variants:
        if v.get("runs", 0) < 3 or not v.get("integrity"):
            raise AssertionError(f"variant runs/integrity invalid: {v['profileId']}/{v['media']}")
        for s in v.get("samples", []):
            for key in ("encode_seconds", "verify_seconds", "extract_seconds", "final_bytes",
                        "original_bytes", "compression_ratio", "throughput_mb_per_second",
                        "cpu_user_seconds", "cpu_kernel_seconds", "peak_working_set_mb", "hunk_reported"):
                if key not in s:
                    raise AssertionError(f"missing metric {key} in {v['profileId']}")
            if s["final_bytes"] <= 0 or s["throughput_mb_per_second"] <= 0 or s["peak_working_set_mb"] <= 0:
                raise AssertionError(f"non-positive metric in {v['profileId']}")
            if s["hunk_reported"] != v["hunk"] or s["chd_version"] != v["chdVersion"]:
                raise AssertionError(f"reported hunk/version mismatch in {v['profileId']}/{v['media']}")
    comparisons = data.get("comparisons", [])
    if len(comparisons) < 5:
        raise AssertionError(f"missing performance/smallest/PS2 CD-DVD comparisons: {len(comparisons)}")
    if "content" not in data.get("profileCaveat", "").lower():
        raise AssertionError("content-dependency caveat missing from benchmark report")
    return (f"historical artifact runs={env['runs_per_variant']} sizeMB={size_mb} variants={len(variants)} "
            f"comparisons={len(comparisons)} integrity OK (no benchmark rerun)")


@common.test("p101_fixture_generator_composition", "unit",
             "Representative fixture generator mixes structured/high-low entropy/repeated/per-sector PCM blocks deterministically", 60)
def fixture_gen(ctx):
    import p101_fixtures
    a = p101_fixtures.MixedContent(20261219)
    b = p101_fixtures.MixedContent(20261219)
    blocks = [a.next_block(2048) for _ in range(10)]
    blocks_b = [b.next_block(2048) for _ in range(10)]
    if blocks != blocks_b or any(len(x) != 2048 for x in blocks):
        raise AssertionError("fixture generator not deterministic/size wrong")
    if not (blocks[0].startswith(b"REC|") and blocks[1].startswith(b"REC|")):
        raise AssertionError("structured block missing")
    entropy = blocks[2]
    unique = len(set(entropy))
    if unique < 180:
        raise AssertionError(f"high entropy block weak entropy: unique={unique}")
    if blocks[4] != blocks[5]:
        raise AssertionError("repeated block policy not repeated")
    if blocks[6] == blocks[4] or len(set(blocks[6])) > 40:
        raise AssertionError("low-entropy/zero block missing")
    if blocks[7] == blocks[8] or blocks[8] == blocks[9] or len(set(blocks[7])) < 100:
        raise AssertionError("per-sector PCM blocks not varied")
    return f"deterministic mixed blocks: structured/random(unique={unique})/repeated/low-entropy/per-sector PCM"
