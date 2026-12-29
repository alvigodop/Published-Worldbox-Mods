# Divine Dynasties: World Checkpoints v0.1.0

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (100% original Divine Dynasties code; inspired by ReplayBox, zero third-party code or assets redistributed)  
**Dependencies:** None

## Overview
Opt-in whole-world rewind checkpoints with strict save safety for WorldBox build 719:
- **Opt-in recording & manual checkpoints:** Recording starts off by default. Captures verified native world saves (`map.wbox` + `map.meta`) alongside active sidecars (`WorldForge`, `OceanBox`, `Living World`, `Chronicle`) into an isolated per-profile store (`DivineDynastiesCheckpoints719/`).
- **SHA-256 integrity & atomic eviction:** Every checkpoint manifest pins SHA-256 digests for all captured files; failed captures never evict earlier checkpoints, and your live return checkpoint is protected during preview.
- **Read-only preview & isolated timeline branching:** Previewing a checkpoint pauses the world and blocks accidental autosaves or slot overwrites; branching assigns a fresh timeline track ID so divergent histories never collide.

## Controls
- `Shift + R` — Toggle timed checkpoint recording (default every 60s, configurable 30–300s; retains 3–20 checkpoints)
- `Shift + S` — Capture a manual checkpoint immediately
- `Shift + Left / Right` — Seek earlier or later checkpoints on the current world track
- `Shift + End` — Return to the live checkpoint and restore original save slot
- `Shift + Enter` — Branch from the viewed checkpoint into a new independent timeline

## Installation
1. Back up your saves.
2. Download `WorldBoxCheckpoints-0.1.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract `WorldBoxCheckpoints/` into `worldbox/Mods/`.
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: true`).

## Verification & Scope
- Compiles cleanly against build-719 publicized assembly (3 C# sources, 0 warnings).
- Passes deterministic offline storage/tamper/eviction tests plus isolated build-719 game verification.
- Designed for whole-world timeline checkpoints, not selective unit resurrection.
