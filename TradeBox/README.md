# TradeBox build-719 compatibility fork

Based on TradeBox 0.1.0-dev10.7 by Lous12. See the [upstream release](https://github.com/Lous12/TradeBox/releases/tag/v0.1.0-dev10.7) and its unchanged MIT LICENSE.

This fork refreshes city and transaction state when WorldBox replaces the map statistics during world changes or loads. It reads the native city list instead of scanning unrelated world collections. It does not add personal shopping, change trade settlement rules, or guarantee a higher frame rate.

Target: Windows WorldBox 0.51.2 build 719 with NeoModLoader 1.2.1.1. No other mods are declared dependencies. With the game closed, back up your saves and extract `TradeBox/` to the game's `Mods/` directory. Replace an existing TradeBox folder rather than installing a second copy. Test first on a copied save.

Earlier controlled testing returned the same 149 eligible cities in the same order using the native city list. This package retains the installed source; no fresh standalone launch was performed. Other builds and mod combinations are unverified.

The original compatibility additions are MIT-licensed; see LICENSE-ADDITIONS. The upstream MIT notice in LICENSE is unchanged.
