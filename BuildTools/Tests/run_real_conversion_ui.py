#!/usr/bin/env python3
"""Drive the real conversion UI test in an isolated Windows desktop and verify evidence.

Generates a representative PS2 ISO fixture (mixed entropy/PCM/structured content
with valid SYSTEM.CNF), launches the app on a private desktop with disposable
data/output roots, captures in-window screenshots during the real conversion,
samples real telemetry history and verifies the produced CHD.
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import struct
import subprocess
import sys
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

import p101_common as common  # noqa: E402
import p101_fixtures as fixtures  # noqa: E402
from suite.isolated_desktop import run_on_isolated_desktop  # noqa: E402


def png_stats(path: Path) -> dict:
    data = Path(path).read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG: " + str(path))
    pos = 8
    width = height = bit_depth = color_type = 0
    idat = bytearray()
    while pos + 8 <= len(data):
        length = int.from_bytes(data[pos:pos + 4], "big")
        kind = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type = struct.unpack(">IIBB", body[:10])
        elif kind == b"IDAT":
            idat += body
        elif kind == b"IEND":
            break
    if width == 0 or height == 0 or bit_depth != 8 or color_type not in (2, 6):
        return {"width": width, "height": height, "bitDepth": bit_depth, "colorType": color_type,
                "decoded": False}
    channels = 4 if color_type == 6 else 3
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    prev = bytearray(stride)
    samples = []
    step_x = max(1, width // 160)
    step_y = max(1, height // 120)
    offset = 0
    for y in range(height):
        filter_type = raw[offset]
        offset += 1
        row = bytearray(raw[offset:offset + stride])
        offset += stride
        if filter_type == 1:
            for i in range(channels, stride):
                row[i] = (row[i] + row[i - channels]) & 255
        elif filter_type == 2:
            for i in range(stride):
                row[i] = (row[i] + prev[i]) & 255
        elif filter_type == 3:
            for i in range(stride):
                left = row[i - channels] if i >= channels else 0
                row[i] = (row[i] + ((left + prev[i]) >> 1)) & 255
        elif filter_type == 4:
            for i in range(stride):
                a = row[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if pa <= pb and pa <= pc else b if pb <= pc else c
                row[i] = (row[i] + pr) & 255
        if y % step_y == 0:
            for x in range(0, width, step_x):
                i = x * channels
                lum = (row[i] * 3 + row[i + 1] * 6 + row[i + 2]) // 10
                samples.append(lum)
        prev = row
    mean = sum(samples) / len(samples)
    var = sum((s - mean) ** 2 for s in samples) / len(samples)
    unique = len(set(samples))
    return {"width": width, "height": height, "decoded": True,
            "lumaMean": round(mean, 2), "lumaStdDev": round(var ** 0.5, 2),
            "sampledUniqueLuma": unique, "nonBlank": var ** 0.5 > 2.0 and unique > 4}


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--app", default=str(REPO / "versions/DEV.staging/application/DiscForge-CHD.exe"))
    p.add_argument("--out", required=True)
    p.add_argument("--size-mb", type=int, default=64)
    p.add_argument("--profile", default="ps2-smallest")
    p.add_argument("--timeout", type=int, default=300)
    p.add_argument("--keep-input", action="store_true")
    args = p.parse_args()
    app = Path(args.app).resolve()
    out = Path(args.out).resolve()
    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)
    input_dir = out / "input"
    output_dir = out / "output"
    output_dir.mkdir(parents=True)
    data_root = out / "data"
    cache_root = out / "cache"
    data_root.mkdir()
    cache_root.mkdir()
    fixture = fixtures.write_mixed_iso(input_dir / "TEST-20001.iso", args.size_mb, "PS2", "TEST-20001")
    report_path = out / "report.json"
    shot_prefix = out / "conversion"
    env = os.environ.copy()
    env["CHDOPT_DATA_ROOT"] = str(data_root)
    env["CHDOPT_TEST_CACHE"] = str(cache_root)
    try:
        rc = run_on_isolated_desktop(app, ["--conversion-ui-test", str(input_dir), str(output_dir),
                                           args.profile, str(report_path), str(shot_prefix)],
                                     cwd=app.parent, env=env, timeout=args.timeout)
        launch_error = ""
    except Exception as exc:
        rc = 1
        launch_error = f"{type(exc).__name__}: {exc}"
    report = json.loads(report_path.read_text(encoding="utf-8")) if report_path.is_file() else {"passed": False, "error": "no report"}
    report["runner"] = {"exitCode": rc, "launchError": launch_error}
    report["fixture"] = fixture
    report["appSha256"] = common.sha256_file(app)
    report["sourceFingerprint"] = common.source_fingerprint()
    report["fixtureSha256"] = fixture["sha256"]
    shots = {}
    for shot in sorted(out.glob("conversion*.png")):
        try:
            shots[shot.name] = {"bytes": shot.stat().st_size, **png_stats(shot)}
        except Exception as exc:
            shots[shot.name] = {"bytes": shot.stat().st_size, "error": str(exc), "nonBlank": False}
    report["screenshotStats"] = shots
    chdman = REPO / "fontes/tools/chdman-x64.exe"
    chds = sorted(output_dir.glob("*.chd"))
    verify_results = {}
    for chd in chds:
        cp = subprocess.run([str(chdman), "verify", "-i", str(chd)], capture_output=True, text=True,
                            timeout=180)
        verify_results[chd.name] = {"rc": cp.returncode, "stderr": cp.stderr[-300:]}
    verify_ok = bool(chds) and all(v["rc"] == 0 for v in verify_results.values())
    effective = report.get("effective") if isinstance(report.get("effective"), dict) else {}
    command = effective.get("command", "")
    expected_version = effective.get("chdVersion")
    outputs = report.get("outputs") if isinstance(report.get("outputs"), list) else []
    outputs_ok = (len(chds) > 0 and len(outputs) == len(chds)
                  and all(o.get("version") == expected_version for o in outputs))
    extraction_results = {}
    extract_work = out / "_verify_extract_tmp"
    if extract_work.exists():
        shutil.rmtree(extract_work, ignore_errors=True)
    try:
        for chd in chds:
            if command == "createdvd":
                target = extract_work / (chd.stem + ".iso")
                target.parent.mkdir(parents=True, exist_ok=True)
                cp = subprocess.run([str(chdman), "extractdvd", "-i", str(chd), "-o", str(target)],
                                    capture_output=True, text=True, timeout=240)
                ok = cp.returncode == 0 and target.is_file() and fixtures.sha256(target) == fixture["sha256"]
                extraction_results[chd.name] = {"method": "extractdvd", "rc": cp.returncode,
                                                "sha256Match": ok}
            elif command == "createcd":
                cue = extract_work / (chd.stem + ".cue")
                raw = extract_work / (chd.stem + ".bin")
                cue.parent.mkdir(parents=True, exist_ok=True)
                cp = subprocess.run([str(chdman), "extractcd", "-i", str(chd), "-o", str(cue),
                                     "-ob", str(raw)], capture_output=True, text=True, timeout=240)
                ok = cp.returncode == 0 and raw.is_file() and fixtures.sha256(raw) == fixture["sha256"]
                extraction_results[chd.name] = {"method": "extractcd", "rc": cp.returncode,
                                                "sha256Match": ok}
            else:
                extraction_results[chd.name] = {"method": "unknown", "rc": -1, "sha256Match": False}
    finally:
        shutil.rmtree(extract_work, ignore_errors=True)
    extraction_ok = bool(chds) and all(v["sha256Match"] for v in extraction_results.values())
    report["verify"] = {"ok": verify_ok, "outputsOk": outputs_ok, "chds": verify_results}
    report["extraction"] = {"ok": extraction_ok, "results": extraction_results}
    captures = report.get("captureDetails") if isinstance(report.get("captureDetails"), dict) else {}
    during = captures.get("converting") if isinstance(captures.get("converting"), dict) else {}
    late = captures.get("convertingLate") if isinstance(captures.get("convertingLate"), dict) else {}
    captures_ok = bool(
        during and late
        and during.get("stagePercent", 0) > 0
        and late.get("stagePercent", 0) > 0
        and late.get("atMs", 0) > during.get("atMs", 0)
        and (late.get("stagePercent", 0) > during.get("stagePercent", 0)
             or late.get("batchPercent", 0) > during.get("batchPercent", 0))
    )
    report["captureChecks"] = {"ok": captures_ok, "during": during, "late": late}
    shots_ok = bool(shots) and all(v.get("nonBlank") for v in shots.values())
    report["passed"] = (bool(report.get("passed")) and verify_ok and outputs_ok
                        and extraction_ok and captures_ok and shots_ok)
    report_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    if not args.keep_input:
        shutil.rmtree(input_dir, ignore_errors=True)
    print(f"REAL_CONVERSION_UI passed={report['passed']} verify={verify_ok} shots={len(shots)} "
          f"exit={rc} report={report_path}")
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
