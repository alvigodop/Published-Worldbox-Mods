# Maritime Society v2.4.1 — Captains, Crew Councils, Shipbuilding & Piracy

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (Divine Dynasties / DriftAI)  
**Dependencies:**
- [OceanBox 1.0.0-dd719.40-c13r1](../OceanBox/README.md) (`Aymaan.OceanBox`, exact build included in this repository)
- [Diplomacy Overhaul 0.14.0-dd1](../DiplomacyOverhaul/README.md) (`lapis0x0_diplomacy_overhaul`; recommended bundled community fork of [upstream v0.14.0](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0); install only one version)
- [Civilian Employment v0.2.1](../CivilianEmployment/README.md) (`driftai.worldbox.civilian-employment`)
- [Civic Payroll & Banking v0.2.1](../CivicPayroll/README.md) (`driftai.worldbox.civic-payroll`)

## Overview
Adds an autonomous maritime society on top of OceanBox and native WorldBox fleets:
- **Captains, crews & performance:** Fishing boats require a captain; transport, trade, and warships carry a captain plus 2, 4, or 6 sailors. Understaffed larger ships operate at reduced speed until crewed, and unstaffed hulls suffer neglect outside safe harbors.
- **Crew councils & ranked leadership votes:** Departure, route stops (up to 5 persistent stops), speed, and mutiny are decided by weighted ship/captain/sailor/passenger ballots (kings and village leaders share passenger voting weight).
- **Resource-funded shipbuilding & harbor capacity:** Demand-led commissioning across docks and coastal yards using timber and metal stockpiles, bounded harbor hiring capacity, alternate-port search, and builder experience acceleration.
- **Maritime payroll & Parliament policies:** Registers captain, crew, and shipbuilder wage schedules, fleet commissioning policy, and pirate treatment policy in Diplomacy Overhaul's Parliament, settled through Civic Payroll's treasury-safe ledger.
- **Organic piracy & royal petitions:** Disaffected large vessels can mutiny into non-civilization pirate crews (respecting hostile port bans) and later petition a friendly kingdom's Parliament to rejoin civilization.
- **Native inspector & boat markers:** Adds a Maritime Management roster/itinerary tab to the unit inspector and fills missing staffed boat map markers.

## Installation
1. Install all four required dependencies listed above (including `OceanBox 1.0.0-dd719.40-c13r1` from this repository).
2. Download `MaritimeSociety-2.4.1.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
3. Extract the `MaritimeSociety/` folder directly into `worldbox/Mods/`.
4. Launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Precompiled against build-719 `Assembly-CSharp.dll` (`UsePublicizedAssembly: false`, 0 warnings), verified in isolated build-719 game sessions alongside `OceanBox 1.0.0-dd719.40-c13r1`, `Diplomacy Overhaul 0.14.0`, `Civilian Employment 0.2.1`, and `Civic Payroll 0.2.1`.
- Complete C# source is included in this repository directory (`MaritimeSociety/*.cs`); the installable release ZIP ships the verified precompiled `MaritimeSociety.dll` matching this source.
- Controlled tests verify core mechanics, payroll conservation, staffing, neglect, and council rules; multi-century emergent fleet balance remains ongoing player observation.
