Gear Finder 1.0.0  -  a mod for Melvor Idle 2
=============================================

The equipment and toolbelt slot pickers only list items that are in your bank.
This mod adds a "Not owned" section under that list: every other item that fits the slot,
drawn like the game's own rows but grayed, with its best source on the right.

- Hover an item: the game's own item tooltip.
- Click an item: every place it comes from, with the chance and the cost (what you cannot
  cover is red).
  - Shop purchases have a Buy button: it buys one through the game's own shop, so the
    game's price and requirement checks apply.
  - Chests (and other items you open) that can hold it have an Open button when you have
    one; otherwise they say where the chest comes from, with a Go button to the best place.
  - Recipes, trees, rocks, fishing spots, thieving targets, monsters and dungeons have a Go button:
    it stops what you are doing, starts that, and switches to its screen.

The game's own list, filters and equip buttons are unchanged.

Requires Melvor Mod Loader. Tested with game version 0.11.8-alpha.1 and Melvor Mod Loader 0.3.1.

INSTALL
-------
Extract the zip into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local
files), so the file ends up as mods\GearFinder\GearFinder.dll. Start the game.
MelvorModLoader.log in the game folder has a line "Mod loaded: GearFinder".

Formerly named Unowned Gear. If you had it, delete mods\UnownedGear.

CREDITS
-------
Where items come from is read with the item index from Item Sources by Springs-Tea (MIT).
Starting an action follows the approach of Action Queue by falorfrozen.

Source: https://github.com/robertrussell-dev/melvor2-gear-finder

UNINSTALL
---------
Delete the folder "mods\GearFinder". Your save is never changed.
