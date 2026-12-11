# Gear Finder

A [Melvor Idle 2](https://store.steampowered.com/app/3218350/) mod for the
[Melvor Mod Loader](https://www.nexusmods.com/melvoridle2/mods/2).

The equipment and toolbelt slot pickers only list items that are in your bank. Gear Finder adds a
**Not owned** section under that list: every other item that fits the slot, drawn like the game's own rows but
grayed, with its best source on the right.

- **Hover** an item for the game's own item tooltip.
- **Click** an item to see every place it comes from, with the chance and the cost. What you can't cover is red.
  - **Shop purchases** have a Buy button. It buys one through the game's own shop, so the game's price and
    requirement checks apply.
  - **Chests** (and other items you open) that can hold it have an Open button when you have one. Otherwise
    they say where the chest comes from, with a Go button to the best place.
  - **Recipes, trees, rocks, fishing spots, thieving targets, monsters and dungeons** have a Go button. It stops
    what you're doing, starts that, and switches to its screen.

The game's own list, filters and equip buttons are unchanged, and the mod never writes to your save.

Formerly named Unowned Gear.

## Install

1. Install the [Melvor Mod Loader](https://www.nexusmods.com/melvoridle2/mods/2).
2. Download the zip from the [Releases](https://github.com/robertrussell-dev/melvor2-gear-finder/releases) page
   or from [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/109).
3. Extract it into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local files), so the file
   ends up as `mods\GearFinder\GearFinder.dll`.
4. Start the game. `MelvorModLoader.log` in the game folder has a line `Mod loaded: GearFinder`.

To uninstall, delete `mods\GearFinder`. If you had Unowned Gear, delete `mods\UnownedGear`.

Tested with game version 0.11.8-alpha.1 and Melvor Mod Loader 0.3.1.

## Build

Needs the .NET 10 SDK and the game installed (the project compiles against the game's own DLLs).

```
dotnet build -c Release -p:GameDir="E:\SteamLibrary\steamapps\common\Melvor Idle 2"
```

Leave out `-p:GameDir` if the game is at that path. The mod builds into `out\GearFinder\`; copy that folder into the
game's `mods` folder with the game closed (the game locks loaded mod DLLs and only loads mods at start).

| File | What it does |
|---|---|
| `GearFinder.cs` | Finds the slot pickers, adds the Not owned section, draws the rows and the source panel |
| `Sources.cs` | Turns the item index into readable sources with Buy, Open and Go actions |
| `ItemIndex.cs` | Index of where every item comes from, copied from Item Sources |

## Credits

- Where items come from is read with the item index from
  [Item Sources](https://github.com/Springs-Tea/melvor-idle-2-qol-mods) by Springs-Tea (MIT). See
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- Starting an action follows the approach of [Action Queue](https://www.nexusmods.com/melvoridle2/mods/5) by
  falorfrozen.

## License

[MIT](LICENSE)
