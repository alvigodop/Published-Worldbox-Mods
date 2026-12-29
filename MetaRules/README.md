# Meta Rules v0.8.0-dd1 — Divine Dynasties Community Fork

> **Community Fork Notice:** This is a **Divine Dynasties community fork** of **Meta Rules v0.8.0 by Gaok1**, maintained under the original **MIT License** (`Copyright (c) 2026 Gaok1`, preserved verbatim in `LICENSE`). Original upstream documentation is retained alongside this file; this is **not** an official release from Gaok1.

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (`Copyright (c) 2026 Gaok1`, modifications by Divine Dynasties Contributors)  
**Dependencies:** None (Optional: `Bloodline Genetics 0.2.0`, `Civilian Response 0.3.0`, or a compatible external archive mod)

## Modifications Over Upstream v0.8.0
All upstream Meta Rules group-restriction, declaration, and ban features stay intact, plus:
- **Stat Efficiency optimization:** Reduces repeated stat-projection overhead during rule updates.
- **Manage Members → At Death (Historical Members UI):** Paged, searchable, sortable read-only roster of deceased members (Kingdom, City, Clan, Culture, Religion, Language, Family, Subspecies) with rank-at-death badges and `Recorded leaders` filtering.
- **Non-competing standalone MIT fallback archive:** When a compatible external archive is installed, Meta Rules reads it directly with zero duplication. When running standalone, a lightweight bounded per-world MIT fallback (`StandaloneHistoryFallback.cs`, capped at 16,000 rows, cleared on world switch) automatically captures deaths (and optionally enriches leadership rank from `Civilian Response`) plus live-session **Former (session)** city departures with zero external dependencies.

## Installation
1. Back up your saves.
2. Download `MetaRules-0.8.0-dd1.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract `MetaRules/` into `worldbox/Mods/` — **replace** an existing `MetaRules/` install rather than running two copies (`GUID: gaok1.meta_rules`).
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: true`).

## Verification & Scope
- Compiles cleanly against build-719 publicized assembly (16 C# sources, 0 warnings).
- Passes 19/19 deterministic offline tests covering death capture, rank badges, living-ID exclusion, world-epoch clearing, former-city live transfer revalidation, and ring bounds, plus isolated build-719 game verification.
- Standalone fallback history is session-bounded per loaded world and is not a permanent cross-save archive database.
