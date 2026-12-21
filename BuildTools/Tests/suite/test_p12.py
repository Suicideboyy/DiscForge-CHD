"""P1.2 tests: online-first metadata/covers, local identification, session cache,
request limits, cancellation, preferences and conversion independence."""
from __future__ import annotations

import json
from pathlib import Path

from suite import common

REPO = Path(__file__).resolve().parents[3]


def _self(ctx, case: str, timeout: int = 180) -> dict:
    work = ctx.test_dir("p12_" + case)
    out = work / f"{case}.json"
    cp = ctx.run_app(["--p12-test", case, str(out)], timeout=timeout)
    if not out.is_file():
        raise AssertionError(f"{case}: no report rc={cp.returncode} {(cp.stdout + cp.stderr)[-400:]}")
    data = json.loads(out.read_text(encoding="utf-8"))
    if cp.returncode != 0 or data.get("passed") is not True:
        raise AssertionError(f"{case}: rc={cp.returncode} {data.get('detail')}")
    return data


@common.test("p12_serial_normalization", "unit",
             "Serial variants/prefixes normalize canonically; invalid and multi-serial inputs are not guessed",
             120)
def serials(ctx):
    return _self(ctx, "serials")["detail"]


@common.test("p12_local_identification_cd_dvd", "integration",
             "Local PS1 BOOT, PS2 BOOT2, CD/DVD capacity, missing/ambiguous serials and unsafe CUE",
             180)
def identification(ctx):
    return _self(ctx, "identification")["detail"]


@common.test("p12_online_lookup_success_metadata", "unit",
             "Online serial lookup returns validated metadata, region, disc, attribution and cover URL (mock)",
             120)
def lookup_success(ctx):
    return _self(ctx, "lookup_success")["detail"]


@common.test("p12_title_search_ambiguity_approx", "unit",
             "Exact title+platform confirmation, ambiguous result and approximate match are distinguished (mock)",
             120)
def title_search(ctx):
    return _self(ctx, "title_search")["detail"]


@common.test("p12_online_failures_limits_retry_after", "security",
             "404, offline, timeout, 429/503 Retry-After, 5xx retries, invalid responses and cancellation (mock)",
             180)
def failures(ctx):
    return _self(ctx, "failures")["detail"]


@common.test("p12_session_cache_lru_ttl_dedupe", "unit",
             "Session cache deduplicates requests, expires TTL/negative entries, enforces LRU/byte limits",
             120)
def cache(ctx):
    return _self(ctx, "coalesce_cache")["detail"]


@common.test("p12_covers_validation_fallback", "security",
             "Covers validate PNG/JPEG dimensions/size, reject invalid/truncated images, fallback by serial, no disk",
             180)
def covers(ctx):
    return _self(ctx, "covers")["detail"]


@common.test("p12_cancellation_stale_results", "unit",
             "Rapid selection changes cancel obsolete lookups and invalidate stale generations",
             120)
def session(ctx):
    return _self(ctx, "lookup_session")["detail"]


@common.test("p12_large_queues_no_proportional_requests", "integration",
             "Synthetic queues 100/642/1000/5000 trigger zero requests; one selected game triggers one (mock)",
             600)
def queues(ctx):
    return _self(ctx, "on_demand_queue", timeout=600)["detail"]


@common.test("p12_offline_boundary", "unit",
             "Conversion engine/pipeline has no local game database or online service dependency",
             120)
def offline_boundary(ctx):
    return _self(ctx, "offline_boundary")["detail"]


@common.test("p12_preferences_options", "unit",
             "Automatic identification, online lookup and online covers preferences persist and migrate safely",
             120)
def prefs(ctx):
    return _self(ctx, "preferences_options")["detail"]


@common.test("p12_offline_conversion_preserved", "conversion",
             "Offline conversion still identifies locally, verifies CHD and preserves source without network",
             240)
def offline_conversion(ctx):
    work = ctx.test_dir("p12_offline_conversion")
    inp = work / "input"
    out = work / "output"
    inp.mkdir(parents=True)
    out.mkdir(parents=True)
    iso = inp / "SLUS-00001.iso"
    common.write_iso(iso, "PS1", "SLUS-00001")
    before = common.sha256(iso)
    cp = ctx.run_app(["--run-test", str(inp), str(out), "PS1"], timeout=220)
    chds = sorted(out.glob("*.chd"))
    if cp.returncode != 0 or len(chds) != 1:
        raise AssertionError(f"offline conversion rc={cp.returncode} chds={len(chds)}")
    if common.sha256(iso) != before:
        raise AssertionError("offline conversion modified the source")
    log = (inp / "app-test.log").read_text(encoding="utf-8", errors="replace")
    if "Successes: 1" not in log or "Errors: 0" not in log:
        raise AssertionError("offline conversion counters missing")
    if "No internet" in log or "Service temporarily unavailable" in log:
        raise AssertionError("conversion depends on online service state")
    return "offline conversion completed locally and verified one CHD; source unchanged"
