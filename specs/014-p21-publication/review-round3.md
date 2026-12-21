# Review Round 3 — P2.1 independent devil's-advocate

## Findings and resolutions

| ID | Severity | Finding | Resolution |
| --- | --- | --- | --- |
| R3-1 | P2 | `validate_p21.py` required `dev`, `master`, `origin/master`, `origin/dev` and tag to match, while `Publish.ps1 -Stable` only pushes `master` and the tag. | Post-publication sync is documented in `PUBLISHING.md`/PT, `quickstart.md` and `tasks.md`: return to `dev`, `git merge --ff-only master`, push `dev` non-force so all refs include the release commit, then run `validate_p21.py`. |
| R3-2 | P3 | `fontes/build.ps1` rollback could delete preexisting derived assets that had not yet been moved into `.assets-previous` if a failure occurred during the backup phase. | `$preexistingDerived` is captured before promotion; rollback only removes/restores names moved into `.assets-previous` and removes newly installed derived names that did not previously exist. Unmoved preexisting assets are never deleted. |

## Follow-up

Round 4 confirms the fixes and final pre-publication tree convergence.
