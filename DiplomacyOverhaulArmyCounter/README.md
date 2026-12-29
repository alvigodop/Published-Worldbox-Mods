# Diplomacy Overhaul army counter compatibility patch

> **Compatibility:** This patch is for stock upstream 0.14.0 only. It is already included in the [Divine Dynasties community fork 0.14.0-dd1](../DiplomacyOverhaul/README.md); do not apply it on top of that fork.

For Lapis0x0's exact Diplomacy Overhaul v0.14.0 on Windows WorldBox 0.51.2 build 719. The upstream package is not included. Obtain the author's release at https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0 and extract it separately. Its ZIP SHA-256 is 440b459bc0242bd0ef7bdcce4dd4bc457b787e58b44d5a6d2d23a6892d574ba7.

Git is required. In the extracted folder with the game closed, run `git apply --check /path/to/army-counter.patch`, then `git apply /path/to/army-counter.patch` if the check succeeds. Install the patched Diplomacy Overhaul folder normally. This patch alone is not a mod.

The native Show Amount Near Army setting hides the count for selected and ordered armies without hiding their flags. Existing scoped Rig evidence showed both counts disappear and return, while an active order and selection survived. No other diplomacy, economy, parliament, or succession behavior is included or claimed. No other build or version is qualified.

Diplomacy Overhaul is by Lapis0x0 under MIT; the original notice is included. The original compatibility additions are MIT-licensed; see LICENSE-ADDITIONS. The upstream MIT notice in LICENSE is unchanged.

## Verify Visuals.cs with SHA-256

- Original: d4e9c0108c2dc9201ceb37ed302f246819e0a8fca3cb9107ea2f4cc34af2e9f4
- Patched: c486a8e720b2cb9e212dd14a6b3c5ad0d4d73f706be04cfb783cea9d754852cd
