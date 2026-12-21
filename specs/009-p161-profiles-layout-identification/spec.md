# Feature Specification: P1.6.1 — Profile UI Simplification, Pre-Conversion Identification and Compression Layout Fix

**Branch**: `dev` (no branch created) | **Created**: 2026-12-20 | **Status**: Implementation in progress

**Baseline**: 213/213 tests PASS, DEV gate 37/37, production 2.7.0 intact, G8/MAME + cover-source licensing open-blocked.

## User Scenarios & Testing

### US1 — Integrated, compact custom-profile workflow
The scrollable profile menu keeps the six predefined profiles, existing/new custom profiles and Manual together. The separate "Custom profiles" section is removed; only one "Save profile" button sits beside the selector. Saving opens a compact dialog requesting the profile name; existing custom profiles can be updated after explicit confirmation, presets are never overwritten, existing custom profiles are preserved, and all effective parameters remain visible/editable for the selected profile.
**Independent test**: isolated UI test with a pre-seeded custom profile, save/create/update-confirm/rename/delete and preset-immutability assertions; self-tests keep existing profile validation/persistence.

### US2 — Identification and online lookup on selection before conversion
Folder selection/restore performs quick listing (no full extraction, no hundreds of online requests). Selecting any game immediately performs local identification and online metadata/cover lookup while the app is idle, without encoding. Archives are inspected by internal names/serials and bounded partial header reads where technically possible; without a quick serial, normalized title + platform/region lookup is used and approximate matches remain unconfirmed. Rapid selection changes cancel stale work and prioritize the newest item; session caches are reused; conversion later confirms identity from media content.
**Independent test**: isolated UI with synthetic ZIP archives and a scripted mock transport (online metadata/cover, cancellation, offline mode), idle queue with many archives asserting zero initial requests, rapid switching, no encoding/temp extraction; C# self-tests for quick/partial archive probing/name serials/region/title hints/bounded bytes.

### US3 — Compression panel layout and expand/collapse control
The compression panel no longer overlaps or is clipped by processing/log: all parameters stay accessible via internal scrolling when needed, spacing/redundancy is reduced, processing/log remain visible and resizable, and a "Show compression options"/"Hide compression options" toggle persists expanded/collapsed state. When hidden, the profile selector, Save profile button, compact effective summary and delete-originals option remain visible.
**Independent test**: isolated UI at multiple resolutions/DPI, screenshots expanded/collapsed, bounds/no-overlap assertions with processing/log, toggle state persistence and startup restore.

### Requirements
- **FR-001**: Single profile dropdown with presets/custom/Manual; remove separate Custom profiles section; one "Save profile" button next to selector; compact name dialog; update custom only via confirmation; never overwrite presets; preserve existing custom profiles; effective params visible/editable.
- **FR-002**: Quick folder analysis fills queue; selecting/restoring item triggers local identification and online metadata/cover lookup immediately without encode; selection switch cancels stale lookup/probe and prioritizes newest; reuse session caches.
- **FR-003**: For ZIP/7Z/RAR consult internal names for serials and bounded partial header reads when possible; never full extraction for covers; fallback title/platform/region lookup without serial; approximate flagged unconfirmed; no online queries proportional to queue size.
- **FR-004**: Conversion later confirms identity by media content.
- **FR-005**: Layout fix: no clipping/overlap with processing/log; internal scroll; accessible controls; preserve processing/log; resize behavior; show/hide compression options with persisted state; collapsed keeps selector, Save profile, compact effective summary, delete originals.
- **FR-006**: Regression tests (profiles save/select, identification/cover without encode, compressed archive lookup, rapid switch, offline, expand/collapse, no overlap), non-intrusive isolated/background only.
- **FR-007**: Adversarial/independent review to P0=P1=P2=P3=0; full suite + DEV gates; Release app/Launcher/HostPatcher; promote versions/DEV/application preserving data; validate single shortcut; changelog 2.7.0 DEV exactly 10 topics; evidence versions/DEV/p161; context <=500 chars; preserve production/version/compliance blockers; no commit/push/merge/tag/release.

## Success Criteria
- Existing 213 tests + new P1.6.1 regressions PASS; no P0–P3 findings.
- UI isolated idle tests show immediate identification/cover, rapid-switch cancellation, offline operation, no encode/temp extraction, no queue-proportional requests, and layout no-overlap/expand-collapse persistence.
- DEV gate PASS preserving production 571 files, DEV data, single shortcut; no Git/release actions; numeric version 2.7.0.
