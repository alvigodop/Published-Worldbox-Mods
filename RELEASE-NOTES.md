# WorldBox mod release notes

## Maritime Society v2.4.1 — Captains, Crew Councils, Shipbuilding & Piracy

Adds autonomous captains, crew complements, weighted council votes, resource-funded shipbuilding, maritime payroll through Civic Payroll and Diplomacy Overhaul Parliament, organic pirate mutinies, royal petitions, harbor hiring capacity, and boat inspector/map markers. Requires `OceanBox 1.0.0-dd719.40-c13r1`, `Diplomacy Overhaul 0.14.0`, `Civilian Employment 0.2.1`, and `Civic Payroll 0.2.1`.

[Install and compatibility](MaritimeSociety/README.md) · [MaritimeSociety-2.4.1.zip](downloads/MaritimeSociety-2.4.1.zip)

## OceanBox v1.0.0-dd719.40-c13r1 — Build-719 Compatibility Fork

MIT compatibility fork of Aymaan's OceanBox for WorldBox build 719 with marine movement/steering fixes, sprite pixel readback stability, and safe world ownership binding. Required for `Maritime Society 2.4.1` and `OceanBox Transition Guard 0.1.7-c13r1`. Install upstream `Aymaan.WorldForge` separately.

[Install and compatibility](OceanBox/README.md) · [OceanBox-1.0.0-dd719.40-c13r1.zip](downloads/OceanBox-1.0.0-dd719.40-c13r1.zip)

## OceanBox Transition Guard v0.1.7-c13r1 — Safe Map-Transition & Pause Guard

Clean runtime-only guard for `OceanBox 1.0.0-dd719.40-c13r1` adding map-transition deferral, modal pause gating, failed-route retry, and minimap markers without modifying `OceanBox.dll`.

[Install and compatibility](OceanBoxTransitionGuard/README.md) · [OceanBoxTransitionGuard-0.1.7-c13r1.zip](downloads/OceanBoxTransitionGuard-0.1.7-c13r1.zip)

## First Contact Diplomacy v0.3.0 — Discovery, Geopolitics & Peace Treaties

Major update adding balance-of-power coalitions, war exhaustion (with optional Diplomacy Overhaul PeaceTalks integration), reputation, conquest unrest, and multi-clause peace treaties (exact conservation gold reparations, truces, truce-breaking penalties, and annual tributes).

[Install and compatibility](FirstContactDiplomacy/README.md) · [FirstContactDiplomacy-0.3.0.zip](downloads/FirstContactDiplomacy-0.3.0.zip)

## Divine Dynasties: Civilian Employment v0.2.1

Standalone MIT release (zero hard third-party dependencies): aptitude-based hiring, useful idle employment, emergency food relief, colonist ordering, evacuation, and overseas migration coordination.

[Install and compatibility](CivilianEmployment/README.md) · [WorldBoxCivilianEmployment-0.2.1.zip](downloads/WorldBoxCivilianEmployment-0.2.1.zip)

## Divine Dynasties: Civilian Response v0.3.0

Standalone MIT release (zero hard third-party dependencies): career education, merit-aware royal/captain leadership, peacetime drills, army morale/campaign supply & foraging (exact food conservation), herd migration, and predator pack flanking.

[Install and compatibility](CivilianResponse/README.md) · [WorldBoxCivilianResponse-0.3.0.zip](downloads/WorldBoxCivilianResponse-0.3.0.zip)

## Divine Dynasties: Civic Payroll & Banking v0.2.1

Standalone MIT release (zero hard third-party dependencies): conserved career wages, demand-sensitive food and equipment markets, personal banking, old-age direct-child inheritance, municipal relief, and corruption safeguards.

[Install and compatibility](CivicPayroll/README.md) · [WorldBoxCivicPayroll-0.2.1.zip](downloads/WorldBoxCivicPayroll-0.2.1.zip)

## Divine Dynasties: Custom Traits v0.1.0

JSON-authored custom actor traits (`custom_traits.json` / `custom_traits.user.json`) with native `AssetManager.traits` registration, configurable natural birth emergence, and 1-/2-parent `BabyMaker.makeBaby` inheritance.

[Install and compatibility](WorldBoxCustomTraits/README.md) · [WorldBoxCustomTraits-0.1.0.zip](downloads/WorldBoxCustomTraits-0.1.0.zip)

## Fortification Interoperability v0.1.0

Clean 4-mod public-stack verified coordinator linking `Frontiers 2.0.1`, `Walls & Sieges 1.4.0`, and `Diplomacy Overhaul 0.14.0` through Parliament wall doctrines while preserving upstream structure ownership.

[Install and compatibility](FortificationInterop/README.md) · [WorldBoxFortificationInterop-0.1.0.zip](downloads/WorldBoxFortificationInterop-0.1.0.zip)

## First Contact Diplomacy v0.1.5 — Kingdoms Must Meet

Discover foreign kingdoms through encounters between citizens. Crossing a border or sailing past a coast doesn't establish contact. Ordinary foreign war and alliance actions respect mutual discovery, and knowledge persists in your save. Earlier controlled tests verified contact and save/reload; the standalone package compiled and loaded, but the diplomacy transition was not independently reproduced in that run. Organic overseas discovery is unverified.

[Install and compatibility](FirstContactDiplomacy/README.md) · [FirstContactDiplomacy-0.1.5.zip](downloads/FirstContactDiplomacy-0.1.5.zip)

## Startup Console Hide v0.1.1 — Quiet Startup, Logs Intact

Keep the native console out of the way at startup without disabling logs or the normal backtick shortcut. Earlier startup tests exercised active hiding. The standalone package compiled and loaded; its console started already hidden, reopened normally and showed fresh logs.

[Install and compatibility](StartupConsoleHide/README.md) · [StartupConsoleHide-0.1.1.zip](downloads/StartupConsoleHide-0.1.1.zip)

## Bloodline Genetics v0.2.0

An enhanced fork of Genetics Plus by sq_yan. Designate founders, track named bloodlines across generations, and use conditional Birth Rules to pass traits to newborns.

**Install:** Back up your saves. Extract the ZIP's `GeneticsPlus/` folder into `Mods/`; replace an existing Genetics Plus install rather than running both. Use Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1. Let the loader generate its publicized assembly; do not copy or replace game DLLs. Install stock Meta Rules 0.8.0 for founder setup and Birth Rules. See the [installation guide](https://github.com/alvigodop/Published-Worldbox-Mods/blob/main/BloodlineGenetics/README.md).

**Verified:** In an isolated run with Meta Rules 0.8.0, a matching newborn gained the declared trait and rule; an unmatched control gained neither. A grandchild born after the founder died retained the bloodline badge and rule after save/reload. Group declarations, natural birth rates, archived portraits, and operation without Meta Rules were not independently verified. No game files or dependencies are bundled.

[Download BloodlineGenetics-0.2.0.zip](downloads/BloodlineGenetics-0.2.0.zip)

## WorldBox 120 FPS Profile v1.0.0

Set a 120 FPS cap for individual launches, with no Companion dependency. Ordinary launches without the opt-in variable retain stock pacing. Some worlds run below the cap, and simulation timing can change. See install instructions for the per-launch PowerShell example.

[Installation and verification](WorldBoxFrameRateProfile/README.md) | [Download ZIP](downloads/WorldBox120FPSProfile-1.0.0.zip)

## Divine Dynasties Performance Core v0.2.0

Optimizes four terrain calculations with the exact qualified Living World 1.1.0. Install the [author's archived dependency](https://gamebanana.com/dl/1853957) separately. The dependency and private experiments are not bundled. Missing or different dependencies leave the original path in place. No FPS gain is guaranteed.

[Installation and verification](DivineDynastiesPerformanceCore/README.md) | [Download ZIP](downloads/DivineDynastiesPerformanceCore-0.2.0.zip)

## TradeBox 0.1.0-dev10.7-dd2 — Build-719 Compatibility

A compatibility fork of [TradeBox by Lous12](https://github.com/Lous12/TradeBox/releases/tag/v0.1.0-dev10.7). Resets existing state at map changes and replaces broad city discovery with the native city collection. In the earlier matched test, both methods returned the same 149 eligible cities in the same order. This is not a whole-game FPS claim. Replace the original TradeBox installation; do not run both.

[Installation and verification](TradeBox/README.md) | [Download ZIP](downloads/TradeBox-0.1.0-dev10.7-dd2.zip)

## Diplomacy Overhaul Army Counter Patch v1.0.0

This is a **patch**, not a standalone mod or the full fork. Obtain [Lapis0x0's Diplomacy Overhaul v0.14.0](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0) separately and use Git to apply this patch. The native toggle hides and restores the count text for selected and ordered armies without changing flags or military AI. Earlier scoped native verification preserved selection, orders and order colors.

[Installation and verification](DiplomacyOverhaulArmyCounter/README.md) | [Download ZIP](downloads/DiplomacyOverhaul-v0.14.0-army-counter-patch.zip)

## Diplomacy Overhaul v0.14.0 - Construction Policy Patch

Adds six Parliament construction priorities: Local Autonomy, Civilian Development, Castle Doctrine, Ring Doctrine, Coastal Defense, and Military Development. The existing public-works system still checks eligibility and pays costs. Fortification Interop is not required.

This is a patch, not a standalone mod. It targets Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1. In an earlier controlled native comparison using the same restored world, Civilian Development selected a windmill and Castle Doctrine selected a watchtower. Each run debited 5 gold and its matching material cost once. The published patch was applied offline to the exact upstream inputs and the three outputs matched the qualified hashes. Autonomous votes, succession, and rewind were not qualified. No new native run was performed for packaging.

[Installation and verification](DiplomacyOverhaulConstructionPolicy/README.md) | [Download ZIP](downloads/DiplomacyOverhaul-v0.14.0-construction-policy-patch.zip)

The packages target Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1. Verify your download against the [SHA-256 checksums](downloads/SHA256SUMS.txt).
