# Diplomacy Overhaul v0.14.0-dd1 — Divine Dynasties Community Fork

> **Community Fork Notice:** This is a **Divine Dynasties community fork** of [Diplomacy Overhaul v0.14.0 by Lapis0x0](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0), maintained under the original **MIT License** (`Copyright (c) 2026 Lapis0x0`, preserved verbatim in `LICENSE`). This is **not** an official release from Lapis0x0.

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (`Copyright (c) 2026 Lapis0x0`, modifications by Divine Dynasties Contributors)  
**Dependencies:** None (Required by `Maritime Society 2.4.1` and `Fortification Interoperability 0.1.0`; optional integration with `First Contact Diplomacy 0.3.0`, `Civilian Employment 0.2.1`, `Civilian Response 0.3.0`, and `Civic Payroll 0.2.1`)

## Modifications Over Upstream v0.14.0
All upstream Diplomacy Overhaul systems (Parliament, blocs, treaties, vassals, treasury, armory) remain intact, plus these verified Divine Dynasties additions in one drop-in package:
- **Construction Credit (Parliamentary loans):** Adds `Construction finance → Local construction loans` in Parliament so a kingdom treasury can advance principal-only gold loans to noncapital cities for real Works builds while protecting guard reserves, repaid from newly mined gold with ownership-change suspension.
- **Fiscal Ledger & Treasury Window enhancements:** Structured fiscal ledger tracking treasury flows, loans, repayments, and payroll settlements.
- **Construction Policy (6 Parliament priorities):** Incorporates the six Parliament construction priority policies (also available separately as a standalone patch).
- **Army Counter Toggle fix:** Incorporates the build-719 native army-count toggle fix without altering flags or military AI.
- **Civic Food Relief & Parliamentary Payroll policy hooks:** Exposes optional Parliament policy hooks automatically consumed by `Civilian Employment`, `Civilian Response`, and `Civic Payroll`.

## Installation
1. Back up your saves.
2. Download `DiplomacyOverhaul-0.14.0-dd1.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract `DiplomacyOverhaul/` into `worldbox/Mods/` — **replace** an existing `DiplomacyOverhaul/` install rather than running two copies (`GUID: lapis0x0_diplomacy_overhaul`).
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled (`UsePublicizedAssembly: true`).

## Verification & Scope
- Compiles cleanly against build-719 publicized assembly (113 C# sources, 0 errors).
- Verified in isolated build-719 game sessions alongside the full Divine Dynasties MIT gameplay stack.
