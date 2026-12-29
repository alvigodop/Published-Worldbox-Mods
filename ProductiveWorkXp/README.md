# Divine Dynasties: Productive Work XP v0.1.0

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (100% original Divine Dynasties code; zero third-party code redistributed)  
**Dependencies:** None

## Overview
Standalone MIT mod that awards experience only when a citizen genuinely completes productive work, without replacing vanilla job scheduling or rewarding cancelled jobs or storage withdrawals:
- **Verified resource extraction XP:** Observes `BehExtractResourcesFromBuilding.execute` and confirms the citizen's inventory actually increased for one of the building's expected output resources before awarding `JobXpAmount` XP (default `5`, configurable `0–20`).
- **Optional builder completion XP:** Opt-in switch (`BuilderCompletionXpEnabled`, default `false`) that observes `BehBuildTarget.execute` and rewards a builder only when an under-construction building transitions cleanly to usable in the same world and city.

## Installation
1. Download `WorldBoxProductiveWorkXp-0.1.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
2. Extract `WorldBoxProductiveWorkXp/` into `worldbox/Mods/`.
3. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: true`).

## Verification & Scope
- Compiles cleanly against build-719 publicized assembly (3 C# sources, 0 warnings).
- Verified in isolated build-719 game sessions; operates independently without requiring Civ Mind Overhaul.
