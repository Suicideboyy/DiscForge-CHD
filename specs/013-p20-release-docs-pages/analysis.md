# Analysis: P2.0

- The P1.8 hardcoded DEV stage would have left the DEV suffix in the stable candidate. Solved with build-time `DiscForgeStage` and neutral changelog storage with stage-aware display.
- The original build script could retain stale files in `application/` and copied internal test/dev docs into the end-user package. Solved by clearing the portable tree and copying only end-user docs/license assets.
- Existing tests require specific historical evidence and candidate artifacts; those are preserved while large real-game staging (`p11`) is removed as proven unused.
- Private local collection paths and a hardcoded user path fallback were found in scripts/specs/TESTS/QUALITY-GATES; sanitized before commit.
- GitHub Pages did not exist; a static `docs/` site fits branch-based hosting without adding a write-enabled workflow.
- Compliance cannot be declared complete: corresponding source is prepared, publication is mechanically blocked while status is open-blocked, and external legal/cover permissions remain open.
