# Diplomacy Overhaul v0.14.0 - Construction Policy Patch

> **Compatibility:** This patch is for stock upstream 0.14.0 only. It is already included in the [Divine Dynasties community fork 0.14.0-dd1](../DiplomacyOverhaul/README.md); do not apply it on top of that fork.

Adds six Parliament construction priorities: Local Autonomy, Civilian Development, Castle Doctrine, Ring Doctrine, Coastal Defense, and Military Development. The existing public-works system still checks eligibility and pays costs. Fortification Interop is not required.

## Install

This is a patch, not a standalone mod. It targets Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1.

1. Back up your saves and close WorldBox. Install Git if needed.
2. Obtain [Lapis0x0's exact Diplomacy Overhaul v0.14.0 release](https://github.com/Lapis0x0/worldbox-diplomacy-overhaul/releases/tag/v0.14.0) (ZIP SHA-256: 440b459bc0242bd0ef7bdcce4dd4bc457b787e58b44d5a6d2d23a6892d574ba7). Extract both downloads separately.
3. Open a terminal in the extracted base mod folder containing the manifest, Code, and Locales. Replace the example path below with the actual path to the extracted patch. If the first command fails, stop; don't force the patch.

```sh
git apply --check "/path/to/construction-policy.patch"
git apply "/path/to/construction-policy.patch"
```

4. Install the patched base mod folder in WorldBox's Mods directory in place of the unpatched copy. Don't install the patch ZIP itself or replace game or loader assemblies. No base mod, game files, or dependency assets are bundled.

## Exact file hashes

| File | Upstream SHA-256 | Patched SHA-256 |
| --- | --- | --- |
| Code/Government/Policies.cs | 9b3e9a0f819e571c6072383662a3e3392588a9029c50ed73de3201bd0cbdab8a | 4c7d11b6ad4582f0ed55d6c0da156ade38f2391c004bdce60e814c5f0462fdaa |
| Code/Economy/Works.cs | 6fce2d0766967910522b6210bfc10327963f1a0bd5f2b879e685ed263529ff91 | 7ca2ea63360d0a3258a10b725bab01a1876b15603572c6e7e3c334b2f55f5684 |
| Locales/en.json | 8a5a2110b2277678fdf8fbb85801f194e33b3f122c835f4550db326f0d0bacfe | 9622635faefe9444cd617a819344ed4bc962a974b1c6f5350c7b939ec546c946 |

## Verification and limitations

In an earlier controlled native comparison using the same restored world, Civilian Development selected a windmill and Castle Doctrine selected a watchtower. Each run debited 5 gold and its matching material cost once. The published patch was applied offline to the exact upstream inputs and the three outputs matched the qualified hashes. Autonomous votes, succession, and rewind were not qualified. No new native run was performed for packaging.

## License and credits

Diplomacy Overhaul by Lapis0x0. The original MIT notice is in LICENSE. The Divine Dynasties contributors' original additions are MIT licensed under LICENSE-ADDITIONS.
