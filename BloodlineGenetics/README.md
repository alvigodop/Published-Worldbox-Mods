# Bloodline Genetics (Genetics Plus 0.2.0 fork) — private review candidate

Choose trait inheritance chances for individual units. The fork adds founder bloodlines, inherited membership, conditional Birth Rules and newborn trait or group declarations. Bloodline membership tracks ancestry separately from any declared clan, culture, religion, language or subspecies.

## Compatibility and installation

Target: Windows WorldBox 0.51.2 build 719 and NeoModLoader 1.2.1.1. It needs NeoModLoader to generate its normal publicized assembly for source compilation; do not copy or replace game DLLs. Core Genetics Plus trait editing/presets and inherited membership for existing bloodlines do not need Meta Rules. Creating a founder or editing Birth Rules through the in-game editor requires [Meta Rules 0.8.0](https://github.com/Gaok1/worldbox-meta-rules) (stock 0.8.0 used in the isolated run). Trait/group predicates and trait/group declarations also require Meta Rules. Other Meta Rules versions are unverified. Optional Living Lineage can enrich founder portraits and backfill ancestry through deceased intermediate relatives; those enhancements are not part of the minimum setup. Do not use this alongside upstream Genetics Plus or Xudros Advanced Genetics. The folder and loader identity are unchanged: the loader lists it as Genetics Plus by sq_yan, with Bloodline Genetics in the description.

With WorldBox closed, back up your saves and any old Genetics Plus presets. Put the GeneticsPlus folder from this ZIP inside the game's Mods folder, replacing rather than duplicating any existing Genetics Plus folder. Check that Mods/GeneticsPlus/mod.json exists. Start with a new world or copied save, select a live actor, and use the Genetics Plus button or F7.

## What was tested

In an isolated Windows build-719 session with NeoModLoader 1.2.1.1 and stock Meta Rules 0.8.0, a matching newborn gained the declared Genius trait and the inherited rule. The unmatched control gained neither. A grandchild born after the founder died retained the named bloodline badge and rule after saving and reloading. The unrelated control did not display a bloodline.

Group declarations, natural birth rates and archived founder portraits were not verified in that run. Although existing bloodline inheritance does not call Meta Rules, loading and using this fork without Meta Rules was not independently tested. Other game builds, loader versions and platforms are unverified.

## Credits and license

Based on [Genetics Plus v0.2.0 by sq_yan](https://github.com/sq-yan/worldbox-genetics-plus/tree/100f793f489b59a8024798a2e63a429d5af22cf9). The upstream MIT notice is included unmodified in LICENSE. Original Bloodline Genetics additions are MIT-licensed; see LICENSE-BLOODLINE. Meta Rules, WorldBox and NeoModLoader are separate projects and are not bundled. No user presets are included; the three presets are the exact upstream examples.
