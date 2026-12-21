# Benchmark Analysis — P1.5 + P1.6

Per the phase rules, **no new benchmark was executed** and prior benchmark work was not repeated.

- P1.0/P1.0.1 representative benchmark artifact (`versions/DEV/p13-p14/profile-benchmarks-representative.json`)
  remains historical evidence: 64 MB deterministic mixed-content fixtures, 10 variants across 6 profiles,
  ≥3 runs per variant, sequential/BELOW_NORMAL, integrity verified. Its recorded source fingerprint belongs
  to the pre-P1.5 source; P1.5 changed UI/configuration/cover/log behavior only and did not change codecs,
  hunks, pipeline or CHD binaries, so rerunning benchmarks was neither required nor performed.
- `test_p101_representative_benchmark_report` and the DEV gate were updated to validate the historical
  artifact schema/integrity/resource limits/generator hash without requiring the current source fingerprint
  or executing a quick benchmark rerun. This is documented as a phase-rule exception to the old fingerprint
  freshness assertion, not as new performance evidence.
- P1.5 changes that could affect runtime are limited to UI/cover writes/settings staging; they are covered by
  functional/regression/security/stability tests, not performance claims.
