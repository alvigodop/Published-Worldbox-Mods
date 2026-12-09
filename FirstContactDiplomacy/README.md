# First Contact Diplomacy 0.1.5

Kingdoms must meet before ordinary foreign diplomacy. Contact occurs when living, uncarried citizens of two kingdoms meet on the same dry tile or within two connected orthogonal steps. Crossing a border or sailing past a kingdom isn't enough. Discovery is mutual and persists in the save.

**Supported:** Windows WorldBox 0.51.2 (build 719), with [NeoModLoader 1.2.1.1](https://github.com/WorldBoxOpenMods/ModLoader). The mod checks the game's original Assembly-CSharp.dll module version ID (MVID): 3aa7d3da-1573-446f-8db1-3cd80acc5c24. A different native assembly is rejected even if the version label matches. Do not replace or modify game DLLs to bypass the check. Other game builds, platforms and loader versions are unverified.

**Dependencies:** No other mod is required. [Diplomacy Overhaul](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul) is optional; its recognized independence action is not treated as foreign contact. Compatibility with other mod combinations has not been established.

## Install

1. Close WorldBox and install NeoModLoader. If your loader setup requires it, enable Experimental Mode.
2. Extract FirstContactDiplomacy-0.1.5.zip into the game's Mods folder. Verify Mods/FirstContactDiplomacy/mod.json exists, not a nested copy. Remove older copies of the same mod.
3. Start normally. For a first try, use a new world or a copy of a save. To uninstall, close the game and remove the mod folder.

## Verification and limitations

- Earlier controlled gameplay checks verified blocked ordinary war and alliance actions before contact, discovery after an encounter, persistence through save/reload, and a permitted alliance afterward.
- The standalone source compiled against the original game assembly and loaded with NeoModLoader and Startup Console Hide, without any other gameplay mods. The standalone run did not independently reproduce the transition from contact to unlocked diplomacy.
- Organic overseas discovery has not been verified. This mod does not create voyages, change AI sailing, or rewrite existing diplomacy. Direct low-level calls from other mods and automatic coalition participation are outside verification. A blocked legacy war plot may lose progress under the base game's normal handling.

**Credits:** Divine Dynasties contributors; distributed by AlvigodOP. Original source is [MIT licensed](LICENSE). WorldBox, NeoModLoader and Diplomacy Overhaul files are not included.
