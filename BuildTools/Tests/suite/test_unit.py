"""Unit-level checks for resilience helpers and deterministic suite support."""
from __future__ import annotations

import json
from suite import common


def _resilience(ctx, name: str):
    work = ctx.test_dir(f"unit_{name}")
    out = work / "result.json"
    cp = ctx.run_app(["--resilience-test", name, out], timeout=60)
    if not out.is_file():
        raise AssertionError(f"{name}: no report (rc={cp.returncode}) {cp.stdout[-300:]} {cp.stderr[-300:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{name}: {data.get('detail')}")
    return data.get("detail", name)


@common.test("unit_preferences_atomic", "unit", "Atomic preference save/replace keeps valid JSON", 60)
def preferences_atomic(ctx):
    return _resilience(ctx, "preferences_atomic")


@common.test("unit_preferences_concurrent", "unit", "Concurrent preference writers leave valid non-truncated JSON", 60)
def preferences_concurrent(ctx):
    return _resilience(ctx, "preferences_concurrent")


@common.test("unit_http_redirect_https_allowed", "unit", "HTTPS-to-HTTPS redirect validation allows valid targets", 60)
def http_https(ctx):
    return _resilience(ctx, "http_redirect_https_allowed")


@common.test("unit_fixture_builder_deterministic", "unit", "Synthetic PS1/PS2 ISO fixture builder is deterministic", 30)
def fixture_deterministic(ctx):
    a = common.build_iso_bytes("PS1", "SLUS-00001")
    b = common.build_iso_bytes("PS1", "SLUS-00001")
    c = common.build_iso_bytes("PS2", "SLUS-20001")
    if a != b or len(a) != 65536 or len(c) != 65536:
        raise AssertionError("fixture builder output mismatch")
    if b"CD001" not in a or b"SYSTEM.CNF;1" not in a or b"BOOT = cdrom" not in a or b"BOOT2 = cdrom0" not in c:
        raise AssertionError("fixture builder missing ISO/System CNF markers")
    return "deterministic 65536-byte PS1/PS2 ISO fixtures"
