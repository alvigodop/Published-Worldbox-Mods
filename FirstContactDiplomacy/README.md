# First Contact Diplomacy v0.3.0 — Discovery, Geopolitics & Peace Treaties

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (original Divine Dynasties code)  
**Dependencies:** None (Optional: Diplomacy Overhaul v0.14.0)

## Overview
Major upgrade over v0.1.5 adding full geopolitical depth on top of physical kingdom discovery:
- **Physical first contact:** Kingdoms must physically encounter one another before ordinary war and alliance actions unlock, persisted across saves.
- **Balance of power & coalitions:** Shared-threat alignment, strategic alliances, and diplomatic reputation tracking.
- **War exhaustion & stalemate:** Tracks accumulated war exhaustion (with optional Diplomacy Overhaul PeaceTalks integration) and conquest unrest.
- **Multi-clause peace treaties:** Gold war reparations with strict conservation (zero gold created or destroyed), enforceable truces, truce-breaking reputation penalties, and annual tribute clauses.

## Installation
1. Download `FirstContactDiplomacy-0.3.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
2. Extract the `FirstContactDiplomacy/` folder directly into `worldbox/Mods/` (replace any earlier v0.1.5 install).
3. Launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Compiles cleanly against build-719 `Assembly-CSharp.dll` (0 warnings), passes 24/24 deterministic geopolitics and treaty assertions, and verified in isolated build-719 game sessions confirming exact gold conservation and treaty settlement.
- Controlled tests verify mechanics and conservation invariants; long-term emergent outcomes over multi-century natural play remain ongoing player observation.
