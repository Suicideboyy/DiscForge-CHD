# Analysis: P1.8 Root Causes

- Details window used a stacked vertical metadata column and a 100% cover with Fit-to-window scaling; replaced with 200% proportional left image, prominent title and adaptive multi-column metadata grid; obsolete fit logic removed.
- Icons mixed `SymbolIcon` with hardcoded 15 px clipping boxes, causing clipping/proportion/DPI inconsistencies; replaced by centralized vector `FontIcon` metrics and fallback font resolution with text-aligned rows.
- Progress was tied to whichever raw `Etapa:` percent arrived, reset per stage, lacked entry outcomes/queue integration and exposed fictitious speed/ETA during interruption/cleanup; replaced by structured engine events and weighted monotonic tracker with indeterminate stages and strict ETA/speed gating.
- Auto-scroll did not preserve reading offset when off; log lacked textual stage tags and used success colour visually close to accent; added persisted offset preservation, latest jump on re-enable, accessible severity/stage tokens and stronger semantic colours.
- Version strings were duplicated across AssemblyInfo/AppInfo/scripts; centralized in Directory.Build.props with SDK-generated metadata and disabled source-revision suffix so ProductVersion stays 2.8.0.
- Changelog provisional 2.7.0 DEV entry replaced with DiscForge CHD 2.8.0 DEV and exactly 10 consolidated EN/PT topics.

## Compliance
- G8/MAME and cover-source licensing remain external open-blocked; no legal clearance is claimed.
- Production `versions/2.7.0`, DEV data and historical references remain untouched; no commit/push/tag/release; no new benchmarks.
