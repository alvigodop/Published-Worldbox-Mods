# Divine Dynasties Performance Core v0.3.0 — Terrain Math & Autosave Freeze Fix

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (original Divine Dynasties code)  
**Dependencies:** None (Optional: Living World 1.1.0 for terrain math acceleration)

## Overview
Upgrade over v0.2.0 adding validated autosave metadata caching alongside the existing Living World 1.1.0 terrain optimization:
- **Autosave catalogue freeze fix (works standalone):** Caches validated autosave map names and timestamps bound to exact SHA-256 file digests (via Windows CNG streaming SHA-256 with managed fallback), preventing repeated full metadata deserialization during autosave listing and retention (`1046 ms` → `53 ms` warm in isolated catalogue tests). No saves, history, or retention rules are altered.
- **Guarded Living World 1.1.0 terrain math (optional):** Accelerates four terrain math paths when exact Living World 1.1.0 is installed; leaves native/other versions untouched. Set `WORLDBOX_PERFORMANCE_TERRAIN=0` to disable terrain patches per launch.

## Installation
1. Download `DivineDynastiesPerformanceCore-0.3.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
2. Extract the `DivineDynastiesPerformanceCore/` folder directly into `worldbox/Mods/` (replace any earlier v0.2.0 install).
3. Launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Compiles cleanly against original build-719 `Assembly-CSharp.dll` (`UsePublicizedAssembly: false`, 0 warnings).
- Verified in isolated build-719 game sessions; no universal whole-game FPS guarantee is claimed.
