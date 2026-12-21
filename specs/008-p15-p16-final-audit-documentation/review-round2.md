# Adversarial Review — Round 2

Scope: verification of Round 1 fixes, residual/new issues, isolation and conformance.

## Findings and resolutions

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| R2-01 | P2 | Viewer image decode with synchronous `BitmapImage.SetSource` was not asserted; a retained/disposed stream could leave a blank image. | Added `ImagePixelWidthForTest`; isolated UI report confirms decoded pixel width equals natural width (320) alongside 100%/fit checks. |
| R2-02 | P2 | ESC closing required proof of keyboard-accelerator wiring, not only direct helper call. | Added `EscapeWiredForTest`/accelerator count assertions in isolated UI report; both accelerator and key handler close only the viewer. |
| R2-03 | P2 | A loaded cover obtained after a title-search metadata serial could miss conversion lookup if local identity serial differed. | `GamePanel` stores the validated cover for requested/current/original/applied-metadata canonical serials; bounded memory store remains keyed by platform+canonical serial. |
| R2-04 | P2 | Settings lock could leave codec/hunk controls enabled during an active run because applicability was only refreshed on re-enable. | `SetSettingsEnabled` always refreshes applicability from the running flag; existing UI smoke verifies lock/re-enable and responsive screenshots. |
| R2-05 | P2 | Saved incompatible CHDman AMD preference was corrected in memory/log but not persisted, causing repeat warnings each startup. | Persist corrected safe `auto` preference after load when the compatibility revalidation rejects the saved choice; existing tests confirm valid preferences preserved. |
| R2-06 | P3 | Custom profiles had no upper bound; malformed/very large preference lists could grow unbounded through UI. | Cap UI creation at 50 profiles with localized validation; sanitize still filters invalid/duplicate entries on load. |
| R2-07 | P3 | Reserved Windows device names were rejected for archive paths but not for custom profile display names. | Reject reserved names in custom profile validation with PT-BR message and self-test. |
| R2-08 | P3 | Evidence generation reuse of one isolated data root between P15 UI and smoke could make smoke non-fresh. | Separate isolated data roots were already fixed in Round 1; Round 2 verifies evidence UI/smoke reports generated independently (fresh smoke remains FreshInstall=OK). |
| R2-09 | P3 | P15 evidence manifest could include transient `.log`/isolated work files. | Exclude `.log`/isolated work from manifest; manifest hashes all remaining evidence files and validates current source/app hash. |
| R2-10 | P3 | Legal/compliance wording risked overstating resolution of G8/MAME or cover licenses. | THIRD-PARTY EN/PT, COMPONENTS, SBOM, MAME notice and evidence explicitly retain `open-blocked`, no legal clearance, open source-offer distribution channel and cover-source license blockers. |

Totals Round 2: P0=0, P1=0, P2=5, P3=5. All fixed; no open findings.
