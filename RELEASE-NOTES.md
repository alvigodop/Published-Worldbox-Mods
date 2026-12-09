# WorldBox mod release notes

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

All three packages target Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1. Verify your download against the [SHA-256 checksums](downloads/SHA256SUMS.txt).
