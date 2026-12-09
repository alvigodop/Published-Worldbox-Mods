# Divine Dynasties Performance Core 0.2.0

This Windows WorldBox 0.51.2 build-719 add-on optimizes four terrain calculations in the exact qualified Living World 1.1.0 binary. It does not optimize unmodded WorldBox or promise a frame rate increase. It leaves the original path in place if the target does not match or another mod owns the affected patches.

Requirements: NeoModLoader 1.2.1.1 and [Living World by beranitakut](https://gamebanana.com/mods/728834), specifically the author's [archived 1.1.0 package](https://gamebanana.com/dl/1853957), not the current 1.1.1 download. The expected SHA-256 of `LivingWorld.dll` is `7d0b5ee1c38a86d0445f710eafd4fdaaaee46cb5cf16f384ac52ddf9f8421afe`. The dependency is not bundled.

With WorldBox closed, install the original Living World package separately. Extract `DivineDynastiesPerformanceCore/` into the game's `Mods/` folder and start WorldBox normally. A startup line reporting four verified patches indicates the module attached. To use Living World's stock path, launch with `WORLDBOX_PERFORMANCE_TERRAIN=0`, or close the game and remove this add-on's folder. Test with a copied save first.

Prior qualification covered the guarded terrain module on the pinned binary. This distribution build keeps the qualified terrain code unchanged and omits a private, normally disabled lab experiment. The revised package was compiled offline without a new game launch. Other Living World builds, hardware and mod combinations are not qualified.

Developed by the Divine Dynasties contributors and licensed under MIT. See LICENSE.
