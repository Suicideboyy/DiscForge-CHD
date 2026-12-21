# Adversarial Review — Round 3

Scope: independent focused read-only review of P1.5/P1.6 implementation after Round 2.

## Findings and resolutions

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| R3-01 | P1 | Invalid persisted `ChdmanPath` threw from `BundledTools.ValidateSelectedTools` before the `Stage` try/catch, leaving `Selection`/`PreparationError` null; `UpdateChdmanStatusText` could dereference a null `PreparationError` and crash startup. | Initialize `PreparationError = ""`; move validation inside the `Stage` lock/try; on any failure clear `Selection = null` and set a non-empty error (exception type fallback); null-safe UI status/About; P15 self-test covers invalid custom path rejection, null-selection state and recovery. |
| R3-02 | P2 | For a custom profile, `BuildSettingsFromUi` and the custom rename path used the stored profile name rather than the edited name field, so Start/effective log could use the old name. | `BuildSettingsFromUi` prefers the trimmed edited name; `TextChanged` marks custom dirty; Start auto-saves validated edited name; isolated UI test covers rename dirty/update/rename-back. |
| R3-03 | P2 | `EncoderProfiles.ApplyPreset(Manual)` forced `ThreadsAuto = false`, violating Performance-only thread ownership. | Removed the mutation; P15 self-test asserts Manual preset preserves global thread settings. |
| R3-04 | P2 | A failed re-staging could leave old `Selection`/`PreparationError` active, misreporting the old binary. | `BundledTools.Stage` atomically clears/sets `Selection`/`PreparationError` on failure; UI status shows Unavailable + reason; subsequent valid staging restores state (self-test). |
| R3-05 | P2 | Cover sidecar log messages were English-only and translated only the `Warning:` prefix in PT-BR (mixed-language lines). | Added complete localized prefix mappings BEFORE generic Warning handling and PT-BR resource keys for saved/unavailable/invalid/exists/failed cover lines; self-test asserts complete PT-BR cover lines and no English carryover. Raw engine protocol remains stable English for tests. |
| R3-06 | P3 | Custom-profile name edits did not set `customDirty`, missing dirty notice/discard/Start-save behavior. | Guarded `TextChanged` handler marks dirty only for active custom profile, updates notice/summary/compatibility/start; programmatic loads/selections guarded; UI test verifies. |

Totals Round 3: P0=0, P1=1, P2=4, P3=1. All fixed; updated `convergence.md` final totals P0=P1=P2=P3=0. Round 4 re-verification runs full suite/gate again after fixes.
