# Startup Console Hide 0.1.1

Keeps WorldBox's native startup console out of the way without disabling logging. If it starts open, the mod attempts to close it once the game is ready. Once visibility is confirmed or the startup deadline expires, the hider stops and the native console still works.

**Supported:** Windows WorldBox 0.51.2 (build 719), with [NeoModLoader 1.2.1.1](https://github.com/WorldBoxOpenMods/ModLoader). The mod checks the game's original Assembly-CSharp.dll module version ID (MVID): 3aa7d3da-1573-446f-8db1-3cd80acc5c24. A different native assembly is rejected even if the version label matches. Do not replace or modify game DLLs to bypass the check. Other game builds, platforms and loader versions are unverified.

**Dependencies:** No other mod is required.

## Install

1. Close WorldBox and install NeoModLoader. If your loader setup requires it, enable Experimental Mode.
2. Extract StartupConsoleHide-0.1.1.zip into the game's Mods folder. Verify Mods/StartupConsoleHide/mod.json exists. Remove older copies, including any in a folder named StartupConsole.
3. Start normally. Press the native backtick key to reopen the console. To uninstall, close the game and remove the mod folder.

## Verification and limitations

- Earlier isolated startup trials observed active hiding, reopening through the native console, and continued logging.
- The standalone source compiled against the original game assembly and loaded with NeoModLoader and First Contact Diplomacy. The console was already hidden at startup. The native backtick reopened it and showed fresh logs. Active hiding was not exercised in that run.
- This mod only handles the native startup console, not NeoModLoader panels or other mods' windows. Competing console mods and unusually long startups have not been verified.

**Credits:** Divine Dynasties contributors; distributed by AlvigodOP. Original source is [MIT licensed](LICENSE). WorldBox and NeoModLoader files are not included.
