# Adversarial Review — Round 3/4 Final (P1.2)

Rounds 3–4 were performed by independent read-only subagents after Round 2 fixes. An initial attempt aborted without tools; the final pass verified the code and reported **P0=0 P1=0 P2=0 P3=2**, with both P3 items fixed:

| ID | Sev | Finding | Fix |
|---|---|---|---|
| R4-P3-1 | P3 | `GamePanel.LoadCoverForCurrentAsync` could apply/clear state from stale cover request A after covers off→on quickly re-enabled request B (same lookup generation) | All success/catch paths require `ReferenceEquals(coverCancel, source)`, `!source.IsCancellationRequested`, matching generation, `activePolicy.Covers` and `activePolicy.Online`; `finally` clears ownership only when `ReferenceEquals`, and disposes only its own CTS |
| R4-P3-2 | P3 | `research.md` stated fallback only for 404/invalid/unavailable, contradicting implemented fallback on all primary failures | Updated research provider conditions to fallback on any primary failure with combined offline/timeout status prioritization |

Final confirmation by the same independent reviewer after both fixes: **P0=0 P1=0 P2=0 P3=0**.

G8/MAME remains an external open-blocked compliance item unchanged.
