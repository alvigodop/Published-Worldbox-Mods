# WorldForge v1.0.0-dd719.9 — Build-719 Compatibility Fork

> **Community Fork Notice:** This is a **Divine Dynasties community fork** of **WorldForge v1.0.0 by Aymaan**, rebuilt cleanly from the pristine MIT upstream source (`Copyright (c) 2026 Aymaan`, preserved verbatim in `LICENSE`). This is **not** an official release from Aymaan.

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (`Copyright (c) 2026 Aymaan`, modifications by Divine Dynasties Contributors)  
**Dependencies:** None (Required by [OceanBox 1.0.0-dd719.40-c13r1](../OceanBox/README.md) and the Maritime Society stack)

## Modifications Over Upstream v1.0.0
All upstream procedural generation features (tectonic plates, biomes, rivers, mountain chains, 6 presets, share codes, real-time preview, history generation) remain intact, plus these verified build-719 fixes:
- **OceanBox c13r1 shared native contract:** Implements `WorldBoxMods.Shared.NativeAccess` (`CityKingdom`, `CityZones`, `SetCurrentTile`, `GetHit`, `IsOceanAround`, `ValidateOceanBindings`) and world-bound `OceanFieldData` (`CurrentWorld`, `Owner`, `HasCurrentData`) required by `OceanBox 1.0.0-dd719.40-c13r1`.
- **Flooded land decoration retirement:** Cleanly removes flooded non-liquid vegetation during `WorldGenerator.ApplyToWorld` before paused saves occur.
- **Cross-world history isolation & save safety:** Binds `WorldHistoryRuntime.CurrentTimeline` to the active `MapStats` world epoch, adds save-digest binding in `SidecarStore`, and guards save postfixes when native save returns null.
- **Unity `OnGUI` style crash fix:** Moves `HistorySiteRenderer` `GUIStyle` creation out of `Awake()` into lazy `EnsureStyles()` inside `OnGUI()`.

## Installation
1. Download `WorldForge-1.0.0-dd719.9.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
2. Extract `WorldForge/` into `worldbox/Mods/` — **replace** any existing `WorldForge/` install rather than running two copies (`GUID: Aymaan.WorldForge`).
3. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: true`).

## Verification & Scope
- Reconstructed reproducibly from pristine MIT upstream source + clean patches, compiled with 0 errors and 0 warnings (46 C# sources), with complete source included in this repository directory and verified `WorldForge.dll` shipped in the release ZIP.
- Verified in isolated build-719 game sessions paired with `OceanBox 1.0.0-dd719.40-c13r1`, `OceanBox Transition Guard 0.1.7-c13r1`, and `Maritime Society 2.4.1`.
