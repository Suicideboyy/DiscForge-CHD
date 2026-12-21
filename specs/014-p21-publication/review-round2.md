# Review Round 2 — P2.1 independent devil's-advocate

## Scope

Re-review of fixes from Round 1 plus docs/bootstrap flow, active READMEs, validator existence, build promotion rollback and spec evidence under the working tree.

## Findings and resolutions

| ID | Severity | Finding | Resolution |
| --- | --- | --- | --- |
| R2-1 | P1 | Stable bootstrap instructions could execute the old 2.7.0 `master` script/layout, which lacked `Directory.Build.props` and the new compliance tooling. | Bootstrap exception documented in `AGENTS.md`, `PUBLISHING.md`, `docs/pt-BR/PUBLISHING.md` and `specs/014-p21-publication/quickstart.md`: on a clean `master`, merge `origin/dev` non-force first so the current `Publish.ps1`/props/compliance set is present, then run `Publish.ps1 -Stable` (its own merge is then a no-op). |
| R2-2 | P1 | `BuildTools/ChdMan/README.md` still described compliance as `OPEN-BLOCKED pending legal/source-offer review`; that file flows into the corresponding-source archive. | README updated to verified 2.8.0 corresponding-source wording; `verify_compliance.py` now rejects `open-blocked` in `BuildTools/ChdMan/README.md`, `BuildTools/ChdV4/README.md` and corresponding-source READMEs/notices. |
| R2-3 | P2 | Documented `validate_p21.py` did not exist. | `BuildTools/Tests/validate_p21.py` added and syntax-checked; it validates Git/tag/release assets, objective compliance, suite evidence, live Pages/headless renders, production installation/shortcut/2.7.0/user data and DEV checkpoint/shortcut/data. |
| R2-4 | P3 | `fontes/build.ps1` promotion rollback did not restore derived assets if promotion failed partway. | Build keeps all new outputs in `.build-<guid>`; promotion moves all old derived assets into `.assets-previous` and restores both application and every moved derived asset on failure (subsequent Round 3 finding tightened preexisting tracking). |
| R2-5 | P3 | P2.1 Spec Kit artifacts/evidence incomplete at review time. | `analysis.md`, `convergence.md`, `quickstart.md`, `review-round1.md`, `review-round2.md`, updated `tasks.md`/`context.txt` and P2.1 entries in `docs/QUALITY-GATES.md`/PT and `TESTS.txt` added. |

## Follow-up

Round 3 re-reviews the two residual issues (dev fast-forward/sync documentation and rollback edge); Rounds 3–4 are recorded in `review-round3.md`/`review-round4.md`.
