# Adversarial Review — Round 1

Scope: P1.5/P1.6 implementation, integration and tests.

## Findings and resolutions

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| R1-01 | P1 | `ApplyChdmanSelectionAsync` constructed `EncoderSettings` inside `Task.Run` while reading `chdmanPath.Text` (WinUI UI element) from a background thread. In the isolated P15 UI test this produced an empty-message tool-preparation failure and left the previous `BundledTools.Selection` visible while the preference said Generic x64. | Capture `chdmanPath.Text.Trim()` on the UI thread before `Task.Run`; serialize async re-staging with `SemaphoreSlim` so overlapping selection events cannot race; log exception type if message is empty; guard post-await UI updates when closed. |
| R1-02 | P1 | New archive path hardening rejected directory entries ending in `/` (`Empty/` in official `Tar.tar`), breaking prior TAR extraction regression. | Trim trailing directory separators before segment validation; still reject empty/`.`, `..`, reserved device names, trailing dots/spaces and invalid characters. Verified official TAR and reserved-device rejection tests. |
| R1-03 | P2 | P15 evidence generator reused the same isolated data root for the P15 UI test (which leaves custom profile/preferences) and the UI smoke test (which expects fresh install and no restored queue). | Use separate isolated data roots for P15 UI and UI smoke; both isolated on the dedicated test desktop. |
| R1-04 | P2 | Cover-viewer ESC closing was only tested via direct `Close()` helper, not proof that the ESC keyboard accelerator was wired; image decode with synchronous `SetSource` was also not verified. | Expose/verify `KeyboardAccelerator` wiring and `EscapeWiredForTest`, require `ImagePixelWidthForTest == naturalWidth`, and verify fit/original sizes in the isolated UI report. |
| R1-05 | P2 | Existing-sidecar no-overwrite test used a PNG cover against a pre-created JPG sidecar, so it did not exercise same-extension accidental overwrite. | Changed test to provide JPEG against existing `.jpg`; sentinel preservation and warning log verified. |
| R1-06 | P2 | Historical representative benchmark tests/gate required the current source fingerprint and reran a quick benchmark, conflicting with P1.5's no-new-benchmark rule and changed source. | Keep benchmark artifact as historical evidence; validate structure/integrity/resource limits/generator hash and recorded historical fingerprint without rerun; proof of phase rule exception documented in benchmark-analysis. |
| R1-07 | P3 | Documentation compliance test checked lowercase `pt-br` against mixed-case path (`docs/pt-BR/...`), skipping EN markers for PT docs. | Case-insensitive language detection; added PT markers. |
| R1-08 | P3 | Custom profile names had invalid-character/duplicate checks but not Windows reserved device-name rejection. | Reject reserved device names in name validation and cover with self-test. |
| R1-09 | P3 | Cover provider looked up only by `GameInfo.Serial`/`OriginalSerial`; a title-search metadata serial could differ from local identity and miss the saved session cover. | Store loaded cover under requested, current, original and applied-metadata canonical serial keys in the bounded memory store. |
| R1-10 | P3 | During a run, codec/hunk controls could remain enabled because `UpdateManualApplicability` was only called when re-enabling settings. | Always refresh applicability from `SetSettingsEnabled` using the running flag, disabling all compression controls and verifying existing UI smoke. |

Totals Round 1: P0=0, P1=2, P2=4, P3=4. All fixed; verification in final suite/gate and review-round2.
