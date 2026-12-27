# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Universal Lookup is a SMAPI mod for Stardew Valley 1.6 (C#, `net6.0`). It shows when crops and machines finish, and finds which container an item is in.

## Commands

```sh
dotnet build                                                  # build, zip, and install into the game's Mods folder
dotnet build -c Release                                       # same, for a release zip in bin/Release/net6.0/
dotnet build -p:EnableModDeploy=false -p:EnableModZip=false   # only compile
```

`Pathoschild.Stardew.ModBuildConfig` finds the installed game, references its assemblies and does the deploy, so the game and SMAPI must be installed to build. There are no tests or linter; behavior can only be checked in-game. SMAPI's log is `~/.config/StardewValley/ErrorLogs/SMAPI-latest.txt` on macOS and Linux.

The version number is in both `manifest.json` and `UniversalLookup.csproj`; keep them the same.

## Architecture

**Scan, then display.** The static scanners in `Framework/` walk the world with `Utility.ForEachLocation` and return plain records. Nothing is tracked incrementally: to pick up a change, scan again.

- `CropScanner` and `MachineScanner` return groups of identical things in one location. `ModEntry.RefreshReminders` and `LookupMenu` both use them.
- `InteriorScanner` turns the ready groups, plus animal products, into one list of items per building for `BuildingBubbles`.
- `ItemScanner` lists every stored stack once per menu, when first needed, then filters that list on each keystroke.

**`ModEntry`** owns the events, the Generic Mod Config Menu options and the reminders (HUD icons and building bubbles). `RefreshReminders` runs on day start, time change, warp, menu close and config save. HUD state is in `PerScreen<>` for split-screen.

**`LookupMenu`** draws all three tabs from one `Row` record. Which optional fields a row has (`Target`, `IgnoreId`, `Query`) decides its buttons and click behavior. Layout is computed by hand, so drawing and hit-testing must share the same bounds helpers (like `GetButtonBounds`).

**`ViewTarget`** (location + tiles) connects a result to its place in the world. `LocationSnapshot` renders it for the location picture by temporarily swapping the game's globals (current location, viewport, render target, UI mode) and repeating the draw order of `Game1.DrawWorld`. Anything swapped there must be restored in the `finally` block.

**Player data** (`IgnoreList`, `SearchHistory`) is kept in `Game1.player.modData`, not in config, so it's per save and per multiplayer player, and only persists when the game saves.

## Gotchas

- Compare locations by `NameOrUniqueName`; `Name` is shared by buildings of the same type.
- Show location names through `LocationNames.Get`. The game has no display name for some locations and returns the internal one (like `FarmCave`), which is where to add a translated name.
- A multiplayer farmhand only has current contents for nearby locations. `IgnoreList.Prune` must not treat things missing elsewhere as gone.
- While the search box has focus, the toggle key and the menu key (E) are typed text. Check `LookupMenu.IsTyping` before handling keys as commands.
- `HudIconSlots` reaches into UI Info Suite 2 by reflection to share its icon row, since that mod has no API. It has to be created in `GameLaunched`, after all mods load.
- `IGenericModConfigMenuApi` is a partial copy of that mod's interface; add methods to it with their exact original signatures.

## Translations

User-facing text goes in `i18n/`. Add each new key to `default.json` and all 11 other language files, in the same position.
