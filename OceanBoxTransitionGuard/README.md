# OceanBox Transition Guard v0.1.7-c13r1 — Safe Map-Transition & Pause Guard

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (original Divine Dynasties code)  
**Dependencies:** [OceanBox 1.0.0-dd719.40-c13r1](../OceanBox/README.md) (`Aymaan.OceanBox`)

## Overview
Runtime guard for `OceanBox 1.0.0-dd719.40-c13r1` that hardens map transitions, pause gating, navigation recovery, and minimap rendering without modifying `OceanBox.dll`:
- Defers OceanBox's scheduler while worlds are loading or transitioning, preventing stale-world exceptions.
- Respects native modal-window pause states cleanly.
- Adds bounded failed-route retry, marine movement calibration guards, and minimap pixel markers for marine actors.

## Installation
1. Install [OceanBox 1.0.0-dd719.40-c13r1](../OceanBox/README.md) first.
2. Download `OceanBoxTransitionGuard-0.1.7-c13r1.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract the `OceanBoxTransitionGuard/` folder directly into `worldbox/Mods/`.
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Clean runtime-only build (all test/smoke harnesses stripped), compiled cleanly against build-719 `Assembly-CSharp.dll` with 0 warnings, and verified alongside `OceanBox 1.0.0-dd719.40-c13r1`.
