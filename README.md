# Cuphead.DebugMod
![screenshot](Screenshots/preview1.png)
![screenshot](Screenshots/preview2.png)
Cuphead.DebugMod is a [BepInEx](https://github.com/BepInEx/BepInEx) plugin for practicing [Cuphead](https://store.steampowered.com/app/268910/Cuphead/), ported from the [Cuphead Speedruning discord](https://discord.gg/2BcMwEd)'s DebugMod and fixed some minor bugs, thanks to the original authors.

The original DebugMod is implemented by modifying Assembly-CSharp.dll,
which does not work with different versions and is not easy to maintain.
Porting to BepInEx avoids modifying the game files,
and benefits from the built-in config manager it is easy to change hotkeys and settings via the GUI

## Features
* Level Selector
* Quick Retry
* Info HUD
* Show Hitboxes
* Mute in Background
* Run in Background
* Tweak Game Speed
* Camera Zoom in/out
* etc...

## In-game RNG, stage loader, Equipment, and Globals menu
Press `F7` to open the in-game RNG menu built on uGUI.

* The sidebar groups stages into collapsible **Isle 1**, **Isle 2**, **Isle 3**, **Hell**, **DLC**, and **Others** sections. Every page supports **Load Stage**, including load-only pages for **Treetop Trouble**, **Funhouse Frazzle**, **Rugged Ridge**, **Perilous Piers**, **Mausoleum I/II/III**, **Demon and Angel**, the Chess bosses, Tutorials, shops, overworld maps, **Elder Kettle's House**, **Die House**, and **King of Games' Castle**. Pages without RNG controls show an empty-state note until controls are added.
* **Others** contains dedicated fixed-bar controls for **Scoreboard** and **Die House**. Scoreboard supports Boss/Run & Gun variants, integer Time/HP/Parries/Super/Coin values, selectable difficulty, and New Best; its goal time is fixed at 120 seconds. Die House supports Isle 1/Isle 2 and Blocked/Open passage, defaulting to Isle 1 and Open. These options are F7-load-only and are not part of Pattern Forms.
* King Dice has ten pages: **King Dice**, then **Tipsy Troop**, **Chips Bettigan**, **Mr. Wheezy**, **Pip and Dot**, **Hopus Pocus**, **Phear Lap**, **Pirouletta**, **Mangosteen**, and **Mr. Chimes**. DicePalace pages provide compact starting **HP** (`1–9`) and **Super Meter** (`0–50`, two decimals) tickers immediately left of Load Stage; each page keeps its own HP/Super selections, and Quick Restart reloads the current King Dice/miniboss scene with that state. Normal in-game retry still returns minibosses to the board. The main King Dice page also has a **Spot** cycler for the fifteen board positions.
* Run 'n gun stages, the three Mausoleum variants, Demon and Angel, the Chess bosses, Tutorials, Die House, Elder Kettle's House, King of Games' Castle, shops, and overworld maps have fixed or irrelevant difficulty. Their difficulty tabs stay in place but are uniformly dimmed and non-interactive. The last difficulty selected on a flexible stage is preserved when returning from one of these pages. Mausoleum I/II/III temporarily select the corresponding Isle during loading, then restore the player's actual current map; normal map-based Mausoleum loading is unchanged.
* **Globals** and **Equipment** are the buttons above Stages in the sidebar. Globals contains the mod's non-hotkey settings: general behavior, gameplay toggles, Fast Forward, Info HUD fields, Level Select options, DLC relic selection, and Pattern Forms. **Pause Game While Menu Is Open** freezes `Time.timeScale` while F7 is open and restores the previous speed afterward. All mod hotkeys are suppressed while the menu is open except F7/Escape for closing it. **Loop Last Scene** reloads the current scene whenever normal gameplay attempts to transition elsewhere, preserving the original transition and delay; F7 and legacy debug stage loads bypass it. These settings save automatically to the existing BepInEx config. Keyboard shortcuts remain in the BepInEx ConfigurationManager window (`F1`).
* **Equipment** edits Weapon 1, Weapon 2, Super, and Charm independently for **Player 1** or **Player 2** using the game's valid equipment icons. Each slot includes **None**, and changes save to the current save file. This page always uses the valid equipment catalog; **Show Unused Levels / Items** only affects the legacy level-select menu.
* Pattern spots are shown as expandable cards: **random by default, or one forced value** — the UI only offers values the vanilla game can roll, so configured fights stay 100% faithful to what can happen unmodified. Sally Stage Play's phase-2 **Overall Pattern** is a per-difficulty StartPool over the exact starting positions in her Umbrella/Jump/Teleport cycle; the window attackers remain independent.
* **Randomness kinds, told apart by a colored badge** in each card's top right corner (hover it for a tooltip): skip-to-start badges mark lists whose *start position* is rolled once (forcing one value picks where the fixed cycle begins), refresh-arrow badges mark *cycle starts re-rolled on every round* of the attack (each round plays the cycle from the new position), die badges mark spots the game *re-rolls independently on every attack*, gem badges mark one-off decisions, the stacked-list badge marks compound spots where the game picks **one attack order per fight and then walks it** — the pitchfork card pins that order and, once one is selected, which attack comes first inside it (switching to an order without the pinned attack resets it to random), the padlock badge marks lists the game can only start from part of (the rest is grayed out), and the die-over-list badge marks per-pass pattern picks that are paired with a once-per-fight walked index (the candy corn's turns).
* **Per-attack spots** use a dedicated editor instead of the radio list: a cycler with flanking arrows plus a separate **Random** checkbox (random is never part of the cycle), option pips under every value, and plan steps below — the `+` button appends further steps played in order on each occurrence, every step can itself be marked random again, and the **Repeat?** checkbox on the last entry makes that value repeat forever (the classic constant pin) instead of handing back to natural randomness. Ordered cyclic lists (start positions) do not get plans.
* **Numeric delays** (clap/spider/ring delays, ...) are expandable cards too: the first value and every sequence step carry the same Random checkbox, the **Repeat?** flag marks the last entry, and the spot only counts as active while at least one value in the list is not random. Numeric boxes and the Missing Platforms paste field show a caret and support arrow keys, Home/End, Delete, and click-to-position editing.
* **Pattern forms** (opt-in): enable **"Pattern forms"** under **Globals → RNG Menu** in the menu (or the `Enable Pattern Forms` config entry) to switch to forms-only editing — every spot is then edited inside named bundles covering the whole fight (phases are subdivisions inside a form), weighed per fight and difficulty with the slider system, and can be enabled/disabled per form without deleting. Each fight draws one form (weighted) and that form is authoritative: its pins apply throughout and its unpinned spots are naturally random — simple-mode pins never leak into a drawn form's fight. With the toggle off, forms are hidden, do not apply, and every pattern spot is simply random-or-pinned.
* Options and labels are read live from the game's own `LevelProperties` data (or the scene, for Forest Follies and Funfair Fever spawner strings), so they can never drift from the version you are playing.
* Funfair Fever's balloon controls select the starting entry of each spawner's fixed delay, height, and color cycles. v1.0/v1.1 expose separate **Trampoline Tent Balloons** and **Fairground Balloons** groups; v1.2/v1.3 expose only **Trampoline Tent Balloons**.
* Profiles: **Vanilla**, **Perfect RNG (1.1+ Any%)** and an editable **Custom** profile, stored in `BepInEx/config/Cuphead.DebugMod/rng_profiles.cfg` (a missing line always means vanilla).
* RNG controls are available for the migrated boss pages; Glumstone The Giant, Esther Winchester, Mortimer Freeze, The Howling Aces, The Moonshine Mob and Chef Saltbaker are wired for the 1.3+ build only (DLC stages).

## How to use
1. [Download](https://github.com/DemoJameson/Cuphead.DebugMod/releases) the zip then unzip all files into the game folder (the folder where Cuphead.exe/Cuphead.app is located).
2. (Windows) Run `Cuphead.exe` start the game with plugin. Run `Cuphead_Vanilla.bat` start the game without plugin.
3. (macOS) Launch `Terminal`, run `chmod +x run_bepinex.sh` (only once), then run `./run_bepinex.sh` start the game with plugin.
4. Press `F1` to edit keyboard shortcuts; press `F7` for RNG controls, Equipment, and Globals.
5. (Windows) If the game seemingly launches without the plugin active, try downloading [this](https://github.com/DemoJameson/Cuphead.DebugMod/blob/master/Misc/steam_appid.txt) text file, place it in the same directory where Cuphead.exe is located, then try starting the game again.

## Credits
* [BepInEx](https://github.com/BepInEx/BepInEx)
* [BepInEx.ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager)
* [BepInEx.ScriptEngine](https://github.com/BepInEx/BepInEx.Debug#scriptengine)
* [BepInEx.NStrip](https://github.com/BepInEx/NStrip)
* [UnityExplorer](https://github.com/sinai-dev/UnityExplorer)
