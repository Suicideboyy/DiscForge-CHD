"""P1.1 tests: LZMA2 dictionary-limit policy/boundaries, extraction hardening,
large queues, retry/resume, pause/cancel distinction and real-time log rendering."""
from __future__ import annotations

import json
import shutil
import zipfile
from pathlib import Path

from suite import common

REPO = Path(__file__).resolve().parents[3]
FIXTURES = REPO / "BuildTools" / "Tests" / "fixtures" / "p11"


def _self(ctx, case: str, fixture_dir: Path | None = None, timeout: int = 180) -> dict:
    work = ctx.test_dir("p11_" + case)
    out = work / f"{case}.json"
    args = ["--p11-test", case, str(out)]
    if fixture_dir is not None:
        args.append(str(fixture_dir))
    cp = ctx.run_app(args, timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-500:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


@common.test("p11_extraction_policy", "unit",
             "RAM-proportional LZMA2/LZMA limit tiers, manual validation and persistence", timeout=120)
def _policy(ctx):
    data = _self(ctx, "policy")
    return data["detail"]


@common.test("p11_lzma2_limits", "integration",
             "67MiB boundary matrix: dict128 fails clear at 64MiB, succeeds byte-identical at 128MiB", timeout=300)
def _limits(ctx):
    work = ctx.test_dir("p11_limits_fix")
    dest = work / "fixtures"
    dest.mkdir(parents=True, exist_ok=True)
    for name in ("lzma2-dict128.7z", "lzma2-dict32.7z", "lzma2-dict64-small.7z"):
        src = FIXTURES / name
        if not src.is_file():
            raise AssertionError(f"missing synthetic fixture {src}; regenerate with gen_p11_fixtures.py")
        shutil.copyfile(src, dest / name)
    data = _self(ctx, "limits", fixture_dir=dest, timeout=300)
    return data["detail"]


@common.test("p11_log_rendering", "unit",
             "EN/PT composite log lines and migration INFO classification", timeout=120)
def _log(ctx):
    data = _self(ctx, "log")
    return data["detail"]


@common.test("p11_retry_selection", "unit",
             "Manual retry selects only failed entries, ordered and deduped", timeout=120)
def _retry(ctx):
    data = _self(ctx, "retry")
    return data["detail"]


@common.test("p11_large_queues", "integration",
             "Synthetic queues 100/642/1000/5000: deterministic order and dedupe", timeout=600)
def _queues(ctx):
    data = _self(ctx, "queues", timeout=600)
    return data["detail"]


@common.test("p11_archive_matrix", "integration",
             "Unicode/space names extract; truncated and traversal archives are rejected", timeout=180)
def _matrix(ctx):
    work = ctx.test_dir("p11_matrix")
    work.mkdir(parents=True, exist_ok=True)
    good = work / "unicode name (Edição) .zip"
    with zipfile.ZipFile(good, "w", compression=zipfile.ZIP_DEFLATED) as z:
        z.writestr("disc (versão final).iso", b"pattern" * 4096)
        z.writestr("extra file.bin", b"x" * 1024)
    out_dir = work / "out-good"
    cp = ctx.run_app(["--archive-test", str(good), str(out_dir)], timeout=120)
    if cp.returncode != 0:
        raise AssertionError(f"unicode archive rc={cp.returncode} {(cp.stdout + cp.stderr)[-300:]}")
    if not (out_dir / "disc (versão final).iso").is_file():
        raise AssertionError("unicode entry was not extracted")
    bad = work / "truncated.zip"
    bad.write_bytes(good.read_bytes()[:64])
    cp = ctx.run_app(["--archive-test", str(bad), str(work / "out-bad")], timeout=120)
    if cp.returncode == 0:
        raise AssertionError("truncated archive unexpectedly accepted")
    evil = work / "traversal.zip"
    with zipfile.ZipFile(evil, "w") as z:
        z.writestr("../outside.txt", b"must be rejected")
    cp = ctx.run_app(["--archive-test", str(evil), str(work / "out-evil")], timeout=120)
    if cp.returncode == 0 or (work / "outside.txt").exists():
        raise AssertionError("path traversal was not rejected")
    return "unicode ok; truncated/traversal rejected"


@common.test("p11_failure_interleaved", "conversion",
             "Corrupt entry between valid entries: run completes others and counts Successes/Errors", timeout=600)
def _interleaved(ctx):
    work = ctx.test_dir("p11_interleaved")
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    common.write_iso(inp / "SLUS-00011.iso", "PS1", "SLUS-00011")
    (inp / "SLUS-00012.iso").write_bytes(b"\xAB" * 2048)
    common.write_iso(inp / "SLUS-00013.iso", "PS1", "SLUS-00013")
    cp = ctx.run_app(["--run-test", str(inp), str(out), "PS1"], timeout=300)
    if cp.returncode != 1:
        raise AssertionError(f"interleaved run rc={cp.returncode}, expected 1 (completed with errors)")
    chds = sorted(out.rglob("*.chd"))
    if len(chds) != 2:
        raise AssertionError(f"expected 2 CHDs from valid entries, got {len(chds)}")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace")
    if "Successes: 2" not in log or "Errors: 1" not in log:
        raise AssertionError("counters do not report Successes: 2 | Errors: 1")
    return "valid-corrupt-valid: 2 CHDs, Successes: 2, Errors: 1, failures independent"


@common.test("p11_archive_pause", "conversion",
             "Pause-after-current on archives: prefetch cancelled, one CHD, no temp leftovers", timeout=600)
def _archive_pause(ctx):
    work = ctx.test_dir("p11_archive_pause")
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    for serial in ("SLUS-00021", "SLUS-00022"):
        iso = work / f"{serial}.iso"
        common.write_iso(iso, "PS1", serial)
        with zipfile.ZipFile(inp / f"{serial}.zip", "w", compression=zipfile.ZIP_DEFLATED) as z:
            z.write(iso, f"{serial}.iso")
    before = {p.name: common.sha256(p) for p in inp.glob("*.zip")}
    cp = ctx.run_app(["--stop-test", str(inp), str(out), "PS1"], timeout=300)
    if cp.returncode != 2:
        raise AssertionError(f"archive pause rc={cp.returncode}, expected 2")
    chds = sorted(out.rglob("*.chd"))
    if len(chds) != 1:
        raise AssertionError(f"archive pause produced {len(chds)} CHDs, expected 1")
    if {p.name: common.sha256(p) for p in inp.glob("*.zip")} != before:
        raise AssertionError("archive pause modified a source archive")
    leftovers = list((inp / "temp").glob("native-*")) if (inp / "temp").is_dir() else []
    if leftovers:
        raise AssertionError(f"archive pause left temporary workdirs: {leftovers}")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace")
    if "Successes: 1" not in log or "Errors: 0" not in log:
        raise AssertionError("archive pause counters do not report Successes: 1 | Errors: 0")
    return "archive pause=2 with 1 CHD; sources unchanged; no temp leftovers; counters exact"


@common.test("p11_pause_resume", "conversion",
             "Pause-after-current stops cleanly; resume skips validated output and finishes the rest", timeout=600)
def _pause_resume(ctx):
    work = ctx.test_dir("p11_pause")
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    first = inp / "SLUS-00001.iso"
    second = inp / "SLUS-00002.iso"
    common.write_iso(first, "PS1", "SLUS-00001")
    common.write_iso(second, "PS1", "SLUS-00002")
    before = {p.name: common.sha256(p) for p in (first, second)}
    cp = ctx.run_app(["--stop-test", str(inp), str(out), "PS1"], timeout=300)
    if cp.returncode != 2:
        raise AssertionError(f"stop-after-current rc={cp.returncode}, expected 2")
    chds = sorted(out.rglob("*.chd"))
    if len(chds) != 1:
        raise AssertionError(f"pause produced {len(chds)} CHDs, expected exactly 1")
    if {p.name: common.sha256(p) for p in (first, second)} != before:
        raise AssertionError("pause modified a source file")
    cp = ctx.run_app(["--run-test", str(inp), str(out), "PS1"], timeout=300)
    if cp.returncode != 0:
        raise AssertionError(f"resume rc={cp.returncode}")
    chds = sorted(out.rglob("*.chd"))
    if len(chds) != 2:
        raise AssertionError(f"resume produced {len(chds)} CHDs, expected 2")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace")
    if "Already exists" not in log and "Já existente" not in log and "ALREADY EXISTS" not in log.upper():
        raise AssertionError("resume did not report the validated existing output as skipped")
    if "Existing: 1" not in log:
        raise AssertionError("resume counters do not report Existing: 1 in the engine log protocol")
    leftovers = list((inp / "temp").glob("native-*")) if (inp / "temp").is_dir() else []
    if leftovers:
        raise AssertionError(f"pause/resume left temporary workdirs: {leftovers}")
    return "pause=2 with 1 CHD; resume completes queue with validated skip; sources unchanged; no temp leftovers"
