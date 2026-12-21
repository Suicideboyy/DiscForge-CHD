# Residual Corrections from P1.1 (P1.2)

Uses existing raw data only; no benchmarks/tests were rerun for these corrections.

## 1. DEV gate phase label
- `BuildTools/Tests/validate_dev.py` report field `"phase"` changed from `"P1.0.1"` to `"P1.2"` and docstring updated; gate logic/check count unchanged (30/30). P1.1 notes had recorded the old label as intentionally left unchanged; P1.2 corrects it.

## 2. Batman extraction mean/interval
Raw `versions/DEV/p11/bench-after.json`:
- `extract_batman_725mib` runs: 28.685 s, 28.987 s, 29.015 s (`n=3`).
- Mean = 86.687 / 3 = **28.8957 s** (rounded 28.896 s ≈ 28.90 s); min 28.685 s, max 29.015 s. The previously reported 28.90 s is the 3-run mean and lies inside 28.685–29.015 s; documentation must always show both mean and raw range, not a narrower interval exclusive of the mean.
- `convert_batman_iso_ps2perf` (ISO→CHD): before mean 27.326 s (26.931/27.077/27.971), after mean 25.292 s (25.195/25.303/25.378); CHD size identical 603,992,120 B ×3; integrity OK.
- `extract_dict32_8mib`: before 0.436 s mean (0.428/0.429/0.452); after 0.448 s mean (0.435/0.435/0.475).

## 3. Processing time / productivity
Raw `versions/DEV/p11/bench-after.json` `strategies`:
- A sequential wall **54.67 s** → B controlled pre-extraction overlap **33.64 s**.
- Time reduction = 1 − 33.64/54.67 = **38.47%**.
- Productivity/throughput ratio = 54.67/33.64 = 1.6251 → **≈62.51%** higher (not a 62.51% time reduction).
- Overlap gain stored as 38.5% rounded; per-run extraction/conversion intact (rc=0).

## 4. LZMA2 limit semantics
- Configurable 64/128/256/512 MiB limit is SharpCompress **LZMA/LZMA2 dictionary-history limit**, not an absolute process RAM cap. Process peak working set is measured separately: extraction of Batman 725 MiB peaked at ~353.5 MB working set, conversion ~172 MB. Never describe the configured limit as total process memory; aggregate extraction budget is one extractor at a time with that dictionary cap.
