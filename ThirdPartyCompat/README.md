# Divine Dynasties: Third-Party Compatibility Guards v0.1.0

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (100% independently written Divine Dynasties code; **zero** third-party code or assets included)  
**Dependencies:** None — automatically activates individual guards only for whichever supported upstream third-party mod(s) you install separately:
- **Topic of Love 1.3.0** (`topicoflove`, obtain separately from Steam Workshop)
- **InsightLoreBox 0.3.5** (`you.insightlore`, obtain separately from GameBanana)
- **Chronicle 1.3.0** (`MICROWAVE805_CHRONICLE`, obtain separately from GameBanana)

## Overview
Provides build-719 runtime Harmony compatibility guards without redistributing modified copies of third-party mods. Each guard can be toggled independently in `default_config.json`:
- **Topic of Love build-719 guard (`GuardTopicOfLove`):** Preserves native births for non-genealogy species, falls back to native pregnancy when `otherParent` is missing or dead, preserves native `BabyMaker.makeBaby` unless an adoption parent is explicitly assigned, skips preference generation for non-genealogy creatures, and enforces native sapient city housing limits (`BabyHelper.isMetaLimitsReached`).
- **InsightLoreBox hotkey guard (`GuardInsightLoreBoxHotkeys`):** Remaps `F7` / `F8` hotkeys to `Alt+7` / `Alt+8` via surgical IL transpilers so they do not collide with other WorldBox/mod function keys (automatically no-ops if a future release changes those keys).
- **Chronicle save & world-epoch guard (`GuardChronicleSaves`):** Detects `MapStats` world switches to reset stale in-memory history immediately, skips sidecar writes when native `saveWorldToDirectory` returns null or while loading, and binds `chronicle.dat` to `map.wbox` via a companion `chronicle.dat.map-sha256` digest so unrelated same-sized worlds never load stale history.

## Installation
1. Obtain any of the original upstream third-party mods directly from their authors if you wish to use them.
2. Download `WorldBoxThirdPartyCompat-0.1.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract `WorldBoxThirdPartyCompat/` into `worldbox/Mods/`.
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: false`).

## Verification & Scope
- Compiles cleanly against original build-719 `Assembly-CSharp.dll` (`UsePublicizedAssembly: false`, 0 warnings, `verify-public` clean).
- Verified offline (`ThirdPartyCompatTests.cs`) and in an isolated build-719 game session loaded directly alongside pristine upstream `Topic of Love 1.3.0`, `InsightLoreBox 0.3.5`, and `Chronicle 1.3.0`.
