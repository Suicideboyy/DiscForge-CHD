# Requirements Quality Checklist: CHDman Variant Selection, Fallback and Unicode Staging

**Purpose**: Reviewer-owned "unit tests for requirements" (requirements quality, not implementation verification)
**Created**: 2026-12-19
**Feature**: [spec.md](../spec.md)
**Domain**: CPU selection, fallback, binary integrity, Unicode paths, wrapper guard, provenance

## Requirement Completeness

- [ ] CHK001 Are the exact approved binary names, SHA-256 hashes and source commit specified for both integrated chdman variants? [Completeness, Spec §FR-001]
- [ ] CHK002 Are all CPU identity fields required for selection (vendor, architecture, family, model) defined, and is doubt/default behavior explicit? [Completeness, Spec §FR-003-005]
- [ ] CHK003 Is the complete GCC `-march=znver3` capability baseline documented, including any documented exception rationale? [Completeness, Spec §FR-004; research.md §R1]
- [ ] CHK004 Are OS-level state requirements defined in addition to CPU instruction bits? [Completeness, Spec §FR-004]
- [ ] CHK005 Are pre-conversion startup validation, fallback behavior and mid-conversion no-retry behavior all specified? [Completeness, Spec §FR-006]
- [ ] CHK006 Are log and About-screen diagnostics requirements defined for variant, reason, MAME version and commit? [Completeness, Spec §FR-007]
- [ ] CHK007 Are Unicode character classes, spaces, long paths, Unicode CUE references and no-8.3 environments all covered? [Completeness, Spec §FR-008-009]
- [ ] CHK008 Is CHD v4 wrapper compatibility defined independently from chdman generic selection, including the future generic build requirement? [Completeness, Spec §FR-010]

## Requirement Clarity

- [ ] CHK009 Is "verified Zen 3 model" unambiguous through an explicit family/model whitelist? [Clarity, Spec §FR-004; research.md §R2]
- [ ] CHK010 Is "long path" quantified or bounded for staging decisions? [Clarity, research.md §R5]
- [ ] CHK011 Are "original files preserved" and output integrity defined with observable criteria (SHA-256, atomic/temp commit)? [Clarity, Spec §FR-008-009]
- [ ] CHK012 Is the compatibility blocker status explicitly prevented from being declared resolved by documentation updates? [Clarity, Spec §FR-011]

## Requirement Consistency

- [ ] CHK013 Do selection rules, startup fallback and wrapper rules consistently default to safe behavior? [Consistency, Spec §FR-004-006, FR-010]
- [ ] CHK014 Does the requirement to remove the old binary align with removing redundant distribution copies? [Consistency, Spec §FR-001]
- [ ] CHK015 Are simulated tests and real-hardware tests clearly distinguished throughout? [Consistency, Spec §Assumptions, SC-001]

## Acceptance Criteria Quality

- [ ] CHK016 Are CPU simulation outcomes measurable (expected variant, compatibility, fallback, v4 result)? [Acceptance Criteria, Spec §SC-001, SC-005]
- [ ] CHK017 Is embedded/cached integrity measurable by pinned hashes and absence of old executable? [Acceptance Criteria, Spec §SC-002]
- [ ] CHK018 Are Unicode round-trip and original-preservation criteria objectively verifiable? [Acceptance Criteria, Spec §SC-004]
- [ ] CHK019 Are prior regression count and DEV/production isolation success criteria explicit? [Acceptance Criteria, Spec §SC-003, SC-007]

## Scenario Coverage & Edge Cases

- [ ] CHK020 Are Intel, unknown vendor, non-x64, incompatible AMD, missing instruction and disabled OS-state scenarios all addressed? [Coverage, Spec §Edge Cases]
- [ ] CHK021 Is optimized startup failure and generic startup failure both covered? [Coverage, Spec §Edge Cases, FR-006]
- [ ] CHK022 Are accents, Asian characters, emojis, spaces and long paths explicitly listed? [Coverage, Spec §FR-008-009]
- [ ] CHK023 Are temporary cleanup and partial-output prevention on failure defined? [Coverage, Spec §FR-008]
- [ ] CHK024 Is preservation of existing custom `ChdmanPath` and absence of new manual variant UI documented? [Coverage, Spec §Assumptions]

## Non-Functional Requirements

- [ ] CHK025 Is performance impact bounded by no staging copy for normal ASCII/short paths and short pre-conversion probe? [Non-Functional, research.md §R3, R5]
- [ ] CHK026 Are security constraints (no symlink/junction traversal, no global Windows setting changes, no 8.3 dependency) specified? [Non-Functional, Spec §FR-008; research.md §R5]
- [ ] CHK027 Are licensing/redistribution obligations and open blocker preserved as non-functional gate? [Non-Functional, Spec §FR-011, SC-006]

## Dependencies & Assumptions

- [ ] CHK028 Are toolchain, source archive hash, no-source-modification rule and approved-candidate no-rebuild rule documented? [Dependencies, Spec §Assumptions; research.md §R4]
- [ ] CHK029 Are wrapper source/hash, Zen 3 requirements and future generic compilation dependency documented? [Dependencies, Spec §Assumptions, FR-010]
