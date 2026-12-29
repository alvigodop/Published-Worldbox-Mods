# Fortification Interoperability v0.1.0 — Frontiers + Walls & Sieges Coordinator

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (original Divine Dynasties code)  
**Dependencies:**
- Frontiers v2.0.1 (`MIDNIGHT_FRONTIERS`)
- Walls & Sieges v1.4.0 (`ROUGH_SHERIFF42_WALLS___SIEGES`)
- [Diplomacy Overhaul 0.14.0-dd1](../DiplomacyOverhaul/README.md) (recommended: Construction Policy is included), or [upstream v0.14.0](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0) with the separate [Construction Policy Patch](../DiplomacyOverhaulConstructionPolicy/README.md). Do not install the patch over dd1.

## Overview
Coordinates **Frontiers** (Castle) and **Walls & Sieges** (Ring) through Parliament wall doctrines while preserving original structure ownership, gate reservations, and save safety without redistributing either upstream mod.

## Installation
1. Install Frontiers 2.0.1, Walls & Sieges 1.4.0, and one of the Diplomacy Overhaul options above separately.
2. Download `WorldBoxFortificationInterop-0.1.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract the `WorldBoxFortificationInterop/` folder directly into `worldbox/Mods/`.
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Verified in a clean 4-mod public-stack build-719 game session (`Frontiers`, `Walls & Sieges`, `Diplomacy Overhaul`, and `WorldBoxFortificationInterop` only: 14/14 scenario checks passed, all three upstream owners bound cleanly with zero runtime errors).
- Controlled tests verify interoperability and ownership invariants; multi-century siege behavior remains ongoing player observation.
