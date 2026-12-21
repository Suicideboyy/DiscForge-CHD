# Requirements Quality Checklist: P0.5 CHD v4 Compatibility, Redistribution, Tests and CI

**Purpose**: Reviewer-owned requirements-quality checklist (not implementation verification)
**Created**: 2026-12-19
**Feature**: [spec.md](../spec.md)
**Domain**: wrapper compatibility, benchmarking, redistribution/provenance, permanent tests, security/resilience, CI, quality gates

## Requirement Completeness

- [ ] CHK001 Are both wrapper candidate names, flags (O3/LTO/static/arch), toolchain, source file and MAME commit fallback rule specified? [Completeness, Spec §FR-001-002]
- [ ] CHK002 Is the benchmark scope explicitly defined (runs, medians, wall/CPU/peak RAM/exe/CHD sizes, CD/DVD/multi-track, metadata, hashes, verify)? [Completeness, Spec §FR-003, SC-002]
- [ ] CHK003 Is the generic wrapper integration mandatory and AMD integration conditional on relevant benefit with centralized selection reuse? [Completeness, Spec §FR-004]
- [ ] CHK004 Are all required provenance/redistribution files listed (THIRD-PARTY EN/PT, notice, COMPONENTS, SBOM, READMEs, local source bundle)? [Completeness, Spec §FR-006-007]
- [ ] CHK005 Are all 10 test categories and centralized runner capabilities (filters, timeout, JSON, exit codes, cleanup, isolation) specified? [Completeness, Spec §FR-008]
- [ ] CHK006 Are the required resilience/security cases all enumerated (abrupt termination, abandoned processes, write/disk-full, temp recovery, atomic prefs, staging ACL, concurrency, symlink/junction, HTTP redirects, original preservation)? [Completeness, Spec §FR-009-012]
- [ ] CHK007 Are CI workflow validation items defined (syntax, locked restore, audit, build, tests, CHD/package/hash/license checks, reports)? [Completeness, Spec §FR-013-014]
- [ ] CHK008 Are mandatory release quality gates listed with measurable criteria? [Completeness, Spec §FR-015; docs/QUALITY-GATES]

## Requirement Clarity

- [ ] CHK009 Is "relevant benchmark benefit" bounded enough to support an integration decision and documented evidence? [Clarity, Spec §FR-004]
- [ ] CHK010 Is "private/exclusive staging workspace" defined by root policy, ACL, unique naming and lock/recovery behavior? [Clarity, Spec §FR-010; data-model.md StagingWorkspaceRecord]
- [ ] CHK011 Are failure behaviors required to preserve originals and avoid partial outputs explicit? [Clarity, Spec §FR-009, FR-012]
- [ ] CHK012 Is the compliance blocker prevented from being declared resolved without evidence? [Clarity, Spec §FR-006]

## Requirement Consistency & Coverage

- [ ] CHK013 Do wrapper integration, docs/SBOM hashes and embedded integrity criteria stay consistent? [Consistency, Spec §FR-004-006]
- [ ] CHK014 Are simulated tests clearly separated from real-host/wrapper execution tests? [Consistency, Spec §Assumptions, SC-001-002]
- [ ] CHK015 Is interactive UI smoke separated from executable CI categories? [Coverage, Spec §FR-013, SC-005]
- [ ] CHK016 Are all 107 prior tests explicitly required to be consolidated and versioned? [Coverage, Spec §FR-008, SC-003]

## Acceptance Criteria Quality

- [ ] CHK017 Can test counts per category and PASS/FAIL/BLOCKED/NOT RUN totals be objectively verified from JSON? [Measurability, Spec §SC-003]
- [ ] CHK018 Are security/resilience outcomes measurable without reliance on global Windows changes? [Measurability, Spec §SC-004]
- [ ] CHK019 Are provenance artifacts verifiable by hash/commit/checksum consistency? [Measurability, Spec §SC-006]
- [ ] CHK020 Are DEV/production isolation and no-Git-history-change criteria explicit? [Measurability, Spec §SC-007]

## Assumptions & Dependencies

- [ ] CHK021 Is the availability of isolated P0.4.1 toolchain/MAME source trees and no-global-install rule documented? [Dependencies, Spec §Assumptions]
- [ ] CHK022 Is remote CI explicitly recorded as pending until push authorization, with local validation as this phase's gate? [Dependencies, Spec §FR-014]
