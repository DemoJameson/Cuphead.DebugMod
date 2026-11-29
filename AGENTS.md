# AGENTS.md

Repository-specific guidance for working on Cuphead.DebugMod.

## Project overview

Cuphead.DebugMod is a BepInEx mod for Cuphead targeting `.NET Framework 3.5`. It supports four game versions through one source tree:

- `1.0` → `v1_0`, Unity 5.6 reference group `1.0~1.1`
- `1.1` → `v1_1`, Unity 5.6 reference group `1.0~1.1`
- `1.2` → `v1_2`, Unity 2017.4 reference group `1.2`
- `1.3+` → `v1_3`, Unity 2017.4 reference group `1.3+`

The `1.0` and `1.1` configurations compile against the same `libs/1.0~1.1/Assembly-CSharp-nstrip.dll`. APIs introduced in 1.1 may therefore need reflection when the same source must compile in both configurations.

DLC stages and types do not exist before 1.3. Wrap DLC catalog entries, selectors, enums, and related code in `#if v1_3`.

## User preferences and hard requirements

- Preserve **100% vanilla accuracy**. Only expose values, sequences, and combinations the unmodified game can produce.
- Default to separate settings per difficulty. Do not merge Regular/Expert settings merely because their data is identical unless the user explicitly asks for a shared setting.
- Do not add numbered suffixes such as `01`, `02`, or `#3` to pattern labels.
- Do not end selection names with `Start`. Prefer names such as `First Attack`, `Starting Location`, or `Pattern`.
- Prefer intuitive game-facing names over internal enum names when the user has established a naming preference.
- Keep Random as the default. A configured value is an explicit pin, not a replacement for the notion of natural randomness.
- New per-event plan steps default to `Random` (`-1`), never to a stale or out-of-range previous value.
- Reuse existing UI components and badges. Avoid one-off visual implementations for new bosses.
- Keep fonts, colors, icons, sizing, and other styling centralized in `MenuTheme.cs` and `UiIcons.cs` so a human can restyle the menu without touching behavior.
- Respect planning-only requests. When the user asks for research or a plan without implementation, do not edit code.
- Avoid unrelated changes and do not overwrite the user's local fixes. Check `git status`/diff before broad refactors.
- If diagnostics are needed, add focused logs, use them to identify the issue, then remove them before finishing.

## RNG menu architecture

### Catalog and definitions

- [`Rng/RngSpots.cs`](Cuphead.DebugMod/Rng/RngSpots.cs)
  - `RngShape`: `StartPool`, `Choice`, `Float`
  - `RngUi`: editor selection (`Derived`, `Radio`, `CompoundStart`, `IndexedPattern`, `SequenceCompound`)
  - `RngBadgeKind`: visual/tooltip classification
  - `RngSpot`: one controllable RNG point
  - `RngOption`: label/value/selectability, optionally multi-column
  - Per-boss spot arrays, stage labels, option enumeration, and `BuildAll()`
- Enumerate labels/counts from `LevelProperties.*.GetMode()` whenever possible. Labels must not drift from the game data.
- Use `OnlyFor` when a setting exists only on some difficulties.
- Use `PerDifficulty` when the game data or user-facing setting differs by difficulty.

### Runtime resolution

- [`Rng/RngState.cs`](Cuphead.DebugMod/Rng/RngState.cs)
  - `Index(...)` resolves integer spots
  - `Float(...)` resolves numeric spots
  - Passes the vanilla result through untouched when unconfigured
  - Handles profile pools, per-event sequences, looping tails, and pattern forms
  - `ResetSession()` clears per-fight counters on level/profile changes
- Never call `Rand.Bool()`, `Random.Range`, etc. merely to replace an unconfigured vanilla roll. That shifts the vanilla RNG stream.
- A configured weighted pick may consume additional randomness, but an unconfigured spot must not.

### Profiles and persistence

- [`Rng/RngProfiles.cs`](Cuphead.DebugMod/Rng/RngProfiles.cs)
  - Built-in `Vanilla` and `Perfect RNG (1.1+ Any%)` profiles
  - Editable `Custom` profile
  - Persistence in `BepInEx/config/Cuphead.DebugMod/rng_profiles.cfg`
  - Pattern forms and weighted form sets
- When migrating a legacy Perfect preset, preserve its intent under the new option semantics. If option values changed meaning, update the preset explicitly.
- Float Random steps use `NaN` internally and serialize as `random`; never use a negative numeric sentinel because some vanilla ranges contain negative values. Version-1 configs migrate legacy `-1` steps to Random.

### UI

- [`Menu/RngPage.cs`](Cuphead.DebugMod/Menu/RngPage.cs)
  - Page rendering and `BuildSpotEditor(...)` dispatch
  - Card implementations for pattern, float, compound, indexed, sequence, and forms editors
  - Globals page mode, including read-only-profile independence and the static Globals title bar
- [`Menu/GlobalSettingsPage.cs`](Cuphead.DebugMod/Menu/GlobalSettingsPage.cs)
  - Static non-collapsible global setting rows
  - Existing `ConfigEntry` persistence, hidden from ConfigurationManager with `Browsable = false`
  - `Random?`/`Default?` checkbox+cycler rows and bounded float sliders
- [`Menu/RngCardUi.cs`](Cuphead.DebugMod/Menu/RngCardUi.cs)
  - Shared card headers, badges, hints, radio lists, column measurement, and expandable block headers
- [`Menu/SequenceUi.cs`](Cuphead.DebugMod/Menu/SequenceUi.cs)
  - Shared cycler/float rows, Random/Repeat/Remove controls, plan steps, pips, and paste editor
- [`Menu/Ui.cs`](Cuphead.DebugMod/Menu/Ui.cs)
  - Low-level uGUI construction and placement helpers
- [`Menu/UiSliderField.cs`](Cuphead.DebugMod/Menu/UiSliderField.cs)
  - Slider and trackless compact numeric ticker controls
- [`Menu/UiTextBuffer.cs`](Cuphead.DebugMod/Menu/UiTextBuffer.cs)
  - Shared caret-aware insertion, deletion, and single-/multiline navigation
- [`Menu/UiCaret.cs`](Cuphead.DebugMod/Menu/UiCaret.cs)
  - Dedicated blinking caret and font-metric positioning for numeric and multiline inputs
- [`Menu/UiTextEdit.cs`](Cuphead.DebugMod/Menu/UiTextEdit.cs) and [`Menu/UiPasteBox.cs`](Cuphead.DebugMod/Menu/UiPasteBox.cs)
  - Numeric and multiline keyboard/mouse editing, validation, commit/cancel, and caret-aware scrolling
- [`Menu/MenuTheme.cs`](Cuphead.DebugMod/Menu/MenuTheme.cs)
  - Fonts, colors, dimensions, badges, outlines, caret styling, and other style values
- [`Menu/UiIcons.cs`](Cuphead.DebugMod/Menu/UiIcons.cs)
  - Shared badge/icon sprites

Layout is intentionally manual rather than based on Unity LayoutGroups so it behaves consistently on Unity 5.6 and 2017.4.

The sidebar uses manual wheel/drag scrolling because Rewired's input module does not reliably deliver `ScrollRect` wheel events. Its fixed Globals button sits above the RNG header; boss tabs remain in the scrolling viewport.

## Choosing the correct RNG control

Classify the actual game consumption before adding a spot.

| Game behavior | Required UI/runtime model |
|---|---|
| Random index into a fixed list that is then walked | `StartPool` radio; use `preIncrement` only if the consumer advances before reading |
| One list is chosen, then a start inside that list | `CompoundStart`: list/order picker + dynamic start radio |
| Independent re-roll every attack/event | `Choice` + `PerEvent`: cycler, Random checkbox, plans, Repeat |
| One independent roll per fight | `Choice` + `PerEvent` + `OncePerFight`: Baroness-style cycler, no plans |
| Numeric range re-rolled per event | `Float` + `PerEvent` |
| Pattern and starting location re-rolled together per round | `SequenceCompound`: one block per round |
| Only part of a fixed list can be the initial value | `StartPool` + `Restricted`; gray out impossible rows |
| Per-pass pattern pick plus once-per-fight walked index | `IndexedPattern` |

### Pattern strings and starting indexes

The `PatternString` class is used by DLC content introduced in v1.3. Earlier bosses usually manage arrays and indexes manually, but the same classification rules apply: inspect whether the game chooses a row, chooses a start index, and whether it advances before reading.

| Actual data/roll | UI model |
|---|---|
| `string[]` with both main and sub randomization | `CompoundStart`: row cycler + dependent start radio |
| `string[]` with main randomization but sub index fixed at `0` | Cycler over rows only; use `OncePerFight` only when the row is picked once per fight |
| Single `string` with randomized sub index | Linear `StartPool` radio |
| Single `string` with sub index fixed at `0` | No meaningful RNG control |
| Independent `MinMax.RandomInt/Float()` | Per-event `Choice`/`Float` |
| Constrained or state-dependent picks | Custom validation/planner; do not force them into a normal radio or weighted pool |

Additional rules:

- Split CSV strings before counting entries or building options.
- `PatternString.Pop*` pre-increments, so StartPool/compound starts normally need `preIncrement: true`.
- Direct reads such as `GetString()` followed by `IncrementString()` need `preIncrement: false`.
- Preserve duplicate rows/entries when their cycle position affects later results.
- Compound start radios may restrict entries with `Selectable = false`; switching rows must clear a pinned start if the same index is not selectable in the new row.

### Pre-increment rules

- `AbstractLevelState.NextPattern` increments before returning, so most Overall Pattern spots use `preIncrement: true`.
- `PatternString.Pop*` methods also increment before reading.
- Direct index reads, such as `spreadFishPinkIndex` or the yellow-dot `mainIndex`, use `preIncrement: false`.
- When replacing a walked cycle with a fixed array, store the entry immediately before the desired first entry.
- For a multi-row `PatternString`, compensating for the first entry of a row must place the cursor on the previous row's last entry; `IncrementString()` wraps to the next row at a row boundary.

## Harmony patching guidance

### Prefer wholesale coroutine replacement

When modifying logic in the middle of a function:

1. Compare the function in all four `Disassembly_*` folders.
2. If identical, replace it wholesale.
3. If only APIs differ, use a shared replacement with `#if v1_0 || v1_1` / `#else` parsing or calls.
4. If behavior differs substantially, provide version-gated replacements.

This is more robust than large IL transformations and easier to audit.

### Outer iterator prefix pitfall

A Harmony prefix on a compiler-generated outer iterator method may not run reliably. This was observed with `PirateLevel.peashot_cr`.

Reliable alternatives:

- Patch the non-iterator starter method when one exists.
- Patch the caller iterator's `MoveNext` and redirect the call to a replacement coroutine.
- Hook the iterator `MoveNext` directly for a small, well-defined roll replacement.

Examples:

- `PiratePatternSelector` redirects `nextPattern_cr`'s call to the controlled peashot coroutine.
- `FlyingMermaidPatternSelector` redirects `check_parts_cr`'s call to the controlled yellow-dot coroutine.

### ILManipulator policy

Use IL manipulation only for small, surgical changes such as:

- Replacing one `Random.Range` result with a `RngState` resolver
- Redirecting one coroutine call
- Replacing a single field store

Avoid large IL rewrites. Always pass the original value into `RngState` so vanilla remains untouched when unconfigured.

### Iterator timing

Initial iterator code may execute synchronously when `StartCoroutine` is called. A postfix on a starter can be too late to affect initial field stores. Hook the initial store or replace the coroutine.

## Disassembly research checklist

For every boss/setting:

1. Read `LevelProperties.<Boss>.GetMode()` for every difficulty.
2. Read the actor/level code that consumes the value.
3. Determine whether the value is:
   - rolled once per fight,
   - rolled once per phase,
   - re-rolled per attack,
   - a start index into a walked list,
   - a list choice plus a start,
   - a `PatternString` main/sub roll,
   - a `MinMax` float/int.
4. Verify enum declaration order. Never assume enum numeric order from the order of names in a pattern list.
5. Check for skipped/restricted entries and duplicate values.
6. Compare all four disassemblies.
7. Check whether the attack exists on each difficulty.

### Common decompiler traps

- `new Pattern[N]` with fewer assignments leaves trailing elements at the enum's default value, usually `0`.
- `AbstractLevelState.patterns` is the **chosen** pattern list, not the original list-of-lists. The constructor consumes the list-choice roll.
- `MinMax.RandomInt()` calls `Random.Range((int)min, (int)max)`, so the upper bound is **exclusive**.
- CSV strings must be split before counting entries. String length includes commas and whitespace.
- `PatternString` constructors randomize main/sub indexes, then `Pop*` pre-increments.
- Some fields/APIs exist in 1.1 runtime but not in the 1.0 reference DLL used by both `1.0` and `1.1` builds; use reflection where necessary.
- The NStrip reference DLL may contain stub method bodies. Use the disassemblies for actual logic.

## Boss-specific conventions and examples

### Captain Brineybeard

- Phases number the fight's states in order and differ by difficulty.
- Regular/Expert phases 2 and 3 choose between two attack orders in the `State` constructor.
- Because the losing order is no longer reachable through the state object, the compound implementation keeps the two orders per difficulty and swaps the readonly `patterns` field.
- The Pirate enum order is `Shark, Squid, DogFish, Peashot, Boat, Uninitialized`; use explicit label mapping.
- Gun patterns are independently rolled per Peashot attack and must preserve duplicate rows.

### Cala Maria

- Overall Pattern labels use explicit enum mapping: `Yell` is displayed as `Ghosts`.
- Fish Type is `Red` (Spreadshot) and `Yellow` (Homer).
- Summon Order has two cyclic orders; First Summon selects the rotation. This covers all six vanilla shuffles.
- Red Fish Attack Pattern is a StartPool radio over `spreadshotFish.shootString`.
- Red-fish speed/count/angle are coupled in each pattern row; do not expose them as independent controls.
- Spreadshot parry strings are CSV; split before building options or counting indexes.
- Pufferfish Pattern + Starting Location use `SequenceCompound`.
- Pufferfish pink spacing uses an exclusive integer range and is re-rolled after every pink pufferfish.
- Yellow-dot/pillar code is wholesale-replaced. v1.0/v1.1 use `float.Parse`; v1.2/v1.3 use `Parser.FloatParse`.

### The Devil

- Pitchfork Attack Type values are **positions in the selected order**, not attack-type IDs. Duplicate types remain separately selectable.
- `SpawnProjectiles` pre-increments `pitchforkPatternIndex`.
- Imp Starting Side is a once-per-fight cycler; imps then alternate.
- Imp Peek Animation is a per-event seven-outcome cycler.

### King Dice / Mr. Chimes

- The sidebar splits DicePalace into ten UI pages: King Dice, then Tipsy Troop, Chips Bettigan, Mr. Wheezy, Pip and Dot, Hopus Pocus, Phear Lap, Pirouletta, Mangosteen, and Mr. Chimes. Persisted spot/form keys still use the parent `DicePalace` stage; use `RngSpots.PageOf` for UI filtering and `StageOfPage` for form lookup. Empty miniboss pages remain available for difficulty selection and direct scene loading.
- DicePalace pages expose session-held starting HP and Super Meter tickers. `DicePalaceLoadOptions` writes the older `DicePalaceMainLevelGameInfo.PlayerStats` fields on v1.0–v1.2 and `PlayersStatsBossesHub` on v1.3 before `SceneLoader.LoadLevel`; Quick Restart reapplies the last direct-load values after `CleanUpRetry`.
- The main King Dice page also has a fifteen-position Spot cycler. It sets `PLAYER_SPACES_MOVED` before `LevelInit` so the marker starts on the selected board space; it does not trigger that space's landing effect. Fin starts on Fin and enters the final battle after the next normal roll overshoots the board.
- Chips' starting attack row is controlled in a wholesale `chipAttack_cr` replacement. v1.0/v1.1 and v1.2/v1.3 differ in animation-speed timing, parsing API, and cycle-delay implementation.
- Mr. Chimes Regular/Simple use an Angle Pattern + Starting Angle compound because the game randomly chooses an angle row and then an index inside it.
- Expert uses StartPool radios for Angle, Bounce Count, and Angle Addition. Bounce Count and Angle Addition use pre-increment compensation because the original loop advances those indexes before their first normal use.
- Bounce Count is meaningful only on Expert; Angle Addition is fixed at `0` on Regular/Simple.
- Shot Delay is a per-event Float control.
- Shot type is always spreadshot (`2`) and bot spawning is disabled (`botsOn = false`) on every difficulty, so neither needs RNG controls.
- `pick_angle_cr` and `open_cr` are wholesale-replaced. v1.0/v1.1 have a dead but stream-consuming `shotDelayRange` roll that must be preserved.

### Glumstone The Giant

- Overall Pattern labels are `Cauldron` (`Spit`), `Geese` (`Duck`), and `Bear` (`Camel`). Bear rows are Restricted because `nextPattern_cr` skips Bear while `firstAttack` is true.
- Puppet position values map to `Bottom` (`0`), `Middle` (`1`), and `Top` (`2`). The phase-2 intro always uses Middle; the configured cycle start first affects the positions before the second throw.
- Puppet position strings are single fixed cycles. `PatternString.PopInt()` pre-increments; it does not remove or specially skip entries.
- Ball Starting Side is a once-per-fight cycler. The original `Rand.Bool()` is preserved and passed through `RngState`; the side then alternates every throw.
- `StartPhase2` and `bounce_ball_cr` are wholesale-replaced. These DLC types exist only in the 1.3 disassembly.
- Platform removal is rolled at level start from phase-1 `CurrentState.platforms.removeOrder`, not from phase-2 data. `LevelInit` redirects `handle_remove_platforms_cr` to a wholesale replacement; preserve the phase's removal thresholds. The menu uses a once-per-fight cycler with the Once badge.
- Platform movement uses one flattened `StartPool` over `moveOrder` rows (35 entries on Regular/Expert, 5 on Simple). `LevelInit` also redirects `handle_platforms_cr` to a wholesale replacement. Resolve the flat start once, then split it into row/index; route `delayRange.RandomFloat()` through a per-event Float spot. Preserve the `isMoving` skip logic and the removed-platform behavior exactly.

### Mortimer Freeze

- Phase-1 pattern labels are `Cones` (`Quad`), `Whale` (`Block`), and `Cards` (`SeriesShot`). Only Cones rows are selectable because `nextPattern_cr` advances until it finds Quad for the first attack.
- Cones Attack Position is a flattened start in `quadShot.attackLocationString`; `PatternString.PopFloat()` pre-increments, so the resolver uses pre-increment compensation. Only the Cones/Quad attack consumes it.
- Yeti pattern strings are CSV data: `S` = Dash, `J` = Jump, `L` = Snowball, `P` = Ice Pillar. Split on commas before enumerating options.
- Phase-3 labels are `Mouth`, `Switch`, `Eye`, and `Shards`; every row is selectable. `SnowCultLevelJackFrost.StartSwitch` skips the first Switch attack, not the first Eye attack.

### Howling Aces

- Attack Side controls both Parachute and Cat attacks because both consume the same `sideString` cycle.
- Terrier Rotation is unavailable on Simple; that difficulty uses EasyYeti and never enters the Terriers state.
- Phase-3 Laser Pattern uses `laser.laserPositionStrings`, not the phase-1 `turrets.positionString` data. Resolve `AirplaneLevelLeader.laserPositionStringsMainIndex` once in `LevelInit`; `laser_main_cr` then advances the row naturally.
- Laser labels map `A` = Top-Left, `B` = Left, `C` = Top-Right, `D` = Right, `E` = Bottom. Each radio option has three columns, one per round. Preserve duplicate rows because their cycle positions matter.

### Sally Stage Play

- Phase-3 Angel Pattern uses a Hilda-style compound control: a cycler chooses the attack row, and a dependent radio chooses its starting entry. Only Meteor entries are selectable because `main_cr` advances to the next Meteor before the first attack.
- Angel labels are `Meteor` (`M`), `Lightning` (`L`), and `Big Wave` (`T`). The control is hidden on Simple because its single row has no distinct effective outcome.
- `SallyStagePlayLevelAngel.intro_cr` redirects `main_cr` to a wholesale replacement; preserve both vanilla rolls and the first-Meteor skip.

### Esther Winchester

- FlyingCowboy uses compounds for multi-row PatternStrings with randomized starts, StartPool radios for single-string cycles, and a row-only cycler for the phase-3 bean-position pattern.
- Single-row `string[]` PatternStrings use a StartPool radio over their entries, not a compound: Sausage Height Timing, Bean Group Delay, Can Bullet Count, and both Can Bean position cycles.
- Can Bean controls affect trigger-zone beans spawned during the Can phase; they are conditional on a player remaining in an upper or lower trigger zone.
- Cart Attack Pattern is a compound with only Snake entries selectable as the start because `main_cr` advances to the first Snake.
- Phase-2 Overall Pattern controls the recurring Ricochet/Vacuum cycle after the forced transition Vacuum.
- Normal Vacuum top/bottom/side row controls are applied on `OnPhase2`, using the phase-2 debris arrays. The transition Vacuum uses separate arrays and remains uncontrolled.
- Vacuum debris parry data is `N`-only on every difficulty, so there is no parry control.
- Coin count and Can-phase bean speed are independent per-event rolls; the remaining approved delay/height/speed values are per-event Floats.
- Sausage-train count, gap, and link-type controls are intentionally omitted. Link selection depends on the previous type and remaining train length, so it requires a state-aware planner.

### Moonshine Mob

- Spider startup uses a prefix on the non-iterator `RumRunnersLevelSpider.OnIntroEnd`; it copies the original startup, starts wholesale replacements for `introExit` and `run_cr`, and returns `false`. Do not add iterator IL redirects or reflection for this path.
- Preserve all five vanilla `PatternString` constructor rolls and walk the controllable cycles locally from their vanilla cursors. Spider position and action-position cycles are consumed once during the intro pass and again on the first re-entry, so configured starts compensate for two pops; spider action compensates for one.
- Spider Position exposes the full flattened position cycle. Its scene array is bottom-to-top: `0` = Bottom, `1` = Middle, `2` = Top. Caterpillar cannot use Top; vanilla rerolls a Top cycle entry to Middle or Bottom.
- Spider Action Position applies only to Mines and Grubs. Caterpillar uses its own fixed position and ignores this setting.
- Mine Placement is a row-only StartPool control. Vanilla discards the initial sub-index at the start of each mine wave, so only the row selection is meaningful. Rows display their ordered mine slots as separate text columns using full names such as `Top Far-Left`, `Middle Center`, and `Bottom Right`.
- Snout action labels are `Q` → Quick, `LQ` → Quick (Long Intro), `F` → Fake-Out, `LF` → Fade-Out (Long Intro), `T` → Tongue, and `LT` → Tongue (Long Intro). Rows are displayed with ` / ` separators. A trailing `T`/`LT` marks the forced final tongue attack and its intro length rather than a separate ordinary attack.

### DLC

- Glumstone, Mortimer, Howling Aces, Moonshine Mob, and Chef Saltbaker code is gated with `#if v1_3`.
- Do not assume later boss controls are runtime-tested merely because they compile. Verify in game.

## Adding or migrating a boss

1. Research all relevant rolls and data across `Disassembly_1.0` through `Disassembly_1.3`.
2. Draft the per-spot UI classification and per-difficulty split.
3. Add constants and spot definitions to `RngSpots.cs`.
4. Add live option/range helpers.
5. Add or rewrite the boss selector in `Components/RNG/`.
6. Route every roll through `RngState.Index` or `RngState.Float`.
7. Add `OnlyFor`, `PerEvent`, `OncePerFight`, `Restricted`, or compound metadata as appropriate.
8. Port any legacy Perfect preset values.
9. Remove migrated legacy BepInEx config entries/enums and override tracking if present. New RNG controls belong in the in-game profile system, not new BepInEx config entries.
10. Update stage labels and README's migrated-stage list.
11. Build all configurations.
12. Test in game on each affected difficulty/version when possible.

## Build and validation

Build in this order, with `1.3+` last because it is the user's current test build:

```powershell
dotnet build "Cuphead.DebugMod\Cuphead.DebugMod.csproj" -c "1.0" --nologo -v q -p:EnableSourceControlManagerQueries=false
dotnet build "Cuphead.DebugMod\Cuphead.DebugMod.csproj" -c "1.2" --nologo -v q -p:EnableSourceControlManagerQueries=false
dotnet build "Cuphead.DebugMod\Cuphead.DebugMod.csproj" -c "1.1" --nologo -v q -p:EnableSourceControlManagerQueries=false
dotnet build "Cuphead.DebugMod\Cuphead.DebugMod.csproj" -c "1.3+" --nologo -v q -p:EnableSourceControlManagerQueries=false
```

`NU1900` package-vulnerability warnings are currently sandbox noise; compile errors are the relevant signal.

There is no comprehensive automated RNG test suite. Compilation validates API/version compatibility, but Harmony target correctness, iterator timing, RNG-stream preservation, and UI behavior require in-game testing.

## Legacy code

- [`Config/Settings.cs`](Cuphead.DebugMod/Config/Settings.cs) and [`Config/SettingsEnums.cs`](Cuphead.DebugMod/Config/SettingsEnums.cs) still contain non-RNG and some legacy functionality.
- Do not reintroduce per-boss BepInEx RNG entries after migration.
- [`Components/RNG/RngOverrideComponent.cs`](Cuphead.DebugMod/Components/RNG/RngOverrideComponent.cs) and the old `Utility.cs` were removed; Perfect overrides now live in `RngProfiles.cs`.
