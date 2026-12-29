# Divine Dynasties: Custom Traits v0.1.0 — JSON-Authored Inheritable Traits

**Target:** Windows WorldBox 0.51.2 (build 719) · NeoModLoader 1.2.1.1  
**License:** MIT (original Divine Dynasties code)  
**Dependencies:** None (Standalone; integrates natively with Bloodline Genetics & Meta Rules)

## Overview
Define custom WorldBox actor traits in `custom_traits.json` (plus optional `custom_traits.user.json` overrides) without writing C#:
- Native registration into `AssetManager.traits` with stat modifiers, opposite-trait wiring, and custom descriptions.
- Configurable fractional natural birth emergence chances.
- Configurable 1-parent and 2-parent inheritance chances wired directly into `BabyMaker.makeBaby`.

## Installation
1. Download `WorldBoxCustomTraits-0.1.0.zip` from [GitHub Releases](https://github.com/alvigodop/Published-Worldbox-Mods/releases).
2. Extract the `WorldBoxCustomTraits/` folder directly into `worldbox/Mods/`.
3. Optionally customize traits in `custom_traits.user.json`, then launch WorldBox with NeoModLoader 1.2.1.1 enabled.

## Verification & Scope
- Compiles cleanly against build-719 `Assembly-CSharp.dll` (0 warnings), passes 15/15 deterministic rule assertions, and verified in isolated build-719 game sessions confirming native trait registration, stats, opposites, and `BabyMaker.makeBaby` inheritance.
- Controlled tests verify registration and inheritance mechanics; multi-century natural distribution remains ongoing player observation.
