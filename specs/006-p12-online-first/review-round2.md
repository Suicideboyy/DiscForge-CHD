# Adversarial Review — Round 2 (P1.2)

Independent read-only verification of Round-1 fixes plus full P1.2 scope.

**Totals found: P0=0, P1=0, P2=4, P3=3.** Round-1 fixes verified correct. All Round-2 findings addressed:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R2-P2-1 | P2 | Disabling “Load covers online” left in-flight cover running/applied | `GamePanel.UpdateAsync` same-key `!policy.Covers` cancels/discards cover request, clears `coverLoading`/`appliedCover`/`cover`/provider/URL; async completion checks `activePolicy.Covers` before applying |
| R2-P2-2 | P2 | Retry after manual title search reused original serial/title | `lastLookupTitleOverride` stored per lookup, kept on failures/approximate, updated on title edit, cleared on key change/reset/normal serial lookup; Retry reuses exact override |
| R2-P2-3 | P2 | Primary cover Offline/Timeout/RateLimited skipped xlenore fallback | Cover fallback now attempted for all primary failures (independent host); combined failure prioritizes offline/timeout transport state; mocked timeout/429/503 fallback tests added |
| R2-P2-4 | P2 | Single cover host allowlist allowed cross-host redirects; final URI schema/userinfo not rechecked | Per-request predicates `PsxHost`/`RawHost` (HTTPS + no userinfo + exact host) passed to transport and enforced on FinalUri; metadata final URI uses full `HostAllowed`; cross-host primary redirect test added |
| R2-P3-1 | P3 | Validator edge cases (JPEG no SOS/scan, SOF component count, PNG illegal depth/color and indexed PLTE) | PNG validates legal depth/color matrix and requires PLTE before IDAT for indexed; JPEG validates SOF length/components/precision, requires SOS + scan bytes + exact EOI; negative/positive fixtures added |
| R2-P3-2 | P3 | Title-index candidates not validated against index region | `ParsePage` accepts expected region; `ResolveTitleCandidateAsync` passes normalized index region and rejects mismatch; P12 test added |
| R2-P3-3 | P3 | Queue track-group used 1-sector RAW probe vs conversion 300-sector | Shared `MediaFiles.RawProbeSectors=300` default used by queue, classifier, conversion and reconstruction; delayed-header fixture test added |

G8/MAME remains an external open-blocked compliance item unchanged.
