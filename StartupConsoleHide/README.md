# Startup Console Hide 0.1.1

Closes WorldBox's native startup console once the game is ready. Logging continues, and you can reopen the console normally. The hider stops after it confirms the console is closed or its startup time limit expires.

**Requires:** Windows WorldBox 0.51.2 (build 719) and [NeoModLoader](https://github.com/WorldBoxOpenMods/ModLoader). The development baseline uses NeoModLoader 1.2.1.1. No other mod is required. Other versions and platforms are unverified.

## Install

1. With WorldBox closed, install NeoModLoader and enable Experimental Mode if required by your game setup.
2. Extract the release ZIP into the game's Mods folder. Check that Mods/StartupConsoleHide/mod.json exists just one level down. Remove any older copy of Startup Console Hide, including one in a folder named StartupConsole.
3. Start WorldBox normally. The mod doesn't add a console hotkey; use the native console control to reopen it. To uninstall, close the game and remove the mod folder.

## Known limits

The mod hides the native console panel, not NeoModLoader panels or other mods' windows. It does not permanently suppress console visibility. Missing panels, competing console mods and unusually long startups are not verified. Controlled starts previously confirmed hiding, normal reopening and continued logging. This standalone package is awaiting its clean-install runtime check.

**Credits:** Divine Dynasties, distributed by AlvigodOP. WorldBox and NeoModLoader are separate projects; none of their files are bundled.
