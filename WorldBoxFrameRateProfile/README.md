# WorldBox 120 FPS Profile v1.0.0

An opt-in frame cap for Windows WorldBox 0.51.2 (build 719) with NeoModLoader 1.2.1.1. It is a cap, not a promise of 120 FPS. Raising it can also speed the in-game clock at the same selected speed. Large worlds may remain simulation-limited.

Close WorldBox, place the ZIP's `WorldBoxFrameRateProfile` folder in the game's `Mods` folder, and replace rather than duplicate an existing copy. Normal launches are unchanged unless the game inherits WORLDBOX_COMPANION_FPS=120. To opt in, open PowerShell in the folder containing `worldbox.exe` and run:

```powershell
$previous = $env:WORLDBOX_COMPANION_FPS
try {
    $env:WORLDBOX_COMPANION_FPS = '120'
    Start-Process -FilePath (Resolve-Path -LiteralPath '.\worldbox.exe').Path -WorkingDirectory (Get-Location).Path
} finally {
    $env:WORLDBOX_COMPANION_FPS = $previous
}
```

The setting is inherited only by the launched process; open the game normally next time to return to stock pacing. The variable name is historical; WorldBox Companion is not required. No helper, game files or third-party DLLs are bundled.

Normal and opt-in sessions passed earlier large-world save/reload checks with these mod files. This package was checked offline against those files; a fresh standalone game launch was not performed.

Developed by the Divine Dynasties contributors and licensed under MIT. See LICENSE.
