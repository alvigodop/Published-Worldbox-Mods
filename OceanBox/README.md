# OceanBox 1.0.0-dd719.40-c13r1 — Build-719 Compatibility Fork

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (`Copyright (c) 2026 Aymaan`; upstream `LICENSE` preserved verbatim)  
**Dependencies:** [WorldForge 1.0.0-dd719.9](../WorldForge/README.md) (`Aymaan.WorldForge`; the build-719 community fork is required, not stock upstream v1.0.0)\
**Recommended Companion Mods:** [OceanBox Transition Guard v0.1.7-c13r1](../OceanBoxTransitionGuard/README.md), [Maritime Society v2.4.1](../MaritimeSociety/README.md)

## Overview
A maintained MIT build-719 compatibility fork of **OceanBox by Aymaan**, preserving naval warships, maritime trade routes, fishing boats, sea creatures (sharks, whales, kraken), pirate raids, NPZD ocean ecology overlays, and ocean god powers while resolving WorldBox 0.51.2 build-719 runtime issues:
- **Movement & steering stability:** Fixes stuck/stalled marine steering, small-roam navigation, and ship path progression.
- **Sea creature & sprite integrity:** Fixes readable sprite pixel readback and shark/whale/kraken lifecycle stability.
- **Persistence & world isolation:** Safely binds world ownership across map reloads and new-world generation.
- **Maritime Society compatibility:** Exact `c13r1` assembly build (`ModuleVersionId: 5bf94b53-b011-463f-bb01-a383751baa81`) required by [Maritime Society v2.4.1](../MaritimeSociety/README.md) and [OceanBox Transition Guard v0.1.7-c13r1](../OceanBoxTransitionGuard/README.md).

## Installation
1. Install [WorldForge 1.0.0-dd719.9](../WorldForge/README.md) (`Aymaan.WorldForge`) separately from this repository; it provides the exact native ocean bindings required by OceanBox c13r1. Replace any existing WorldForge installation rather than loading both.
2. Download `OceanBox-1.0.0-dd719.40-c13r1.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract the `OceanBox/` folder directly into `worldbox/Mods/` (replace any existing `OceanBox/` folder rather than running two copies).
4. Optional: install `OceanBoxTransitionGuard` (recommended for safe modal pause, failed-route retry, and map-transition deferral) and `MaritimeSociety`.

## Verification & Scope
- Verified in isolated build-719 game sessions (startup, world generation, save/reload, trade/fishing/creature readback, and pairing with `OceanBoxTransitionGuard` and `MaritimeSociety`).
- Upstream MIT attribution and license are retained in `LICENSE`; game files and `WorldForge` are not bundled.
