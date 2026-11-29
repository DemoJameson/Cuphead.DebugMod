using System;
using System.Collections.Generic;
using BepInEx.CupheadDebugMod.Rng;

namespace BepInEx.CupheadDebugMod.Menu;

internal enum StageOptionsKind {
    None,
    DiceGate,
    Scoreboard
}

internal sealed class StageDefinition {
    public readonly string Id;
    public readonly string Label;
    public readonly Levels? GameLevel;
    public readonly Scenes? Scene;
    public readonly Level.Mode? FixedMode;
    public readonly bool DicePalace;
    public readonly StageOptionsKind OptionsKind;

    public StageDefinition(string id, string label, Levels gameLevel,
        Level.Mode? fixedMode = null, bool dicePalace = false,
        StageOptionsKind optionsKind = StageOptionsKind.None) {
        Id = id;
        Label = label;
        GameLevel = gameLevel;
        FixedMode = fixedMode;
        DicePalace = dicePalace;
        OptionsKind = optionsKind;
    }

    public StageDefinition(string id, string label, Scenes scene,
        StageOptionsKind optionsKind = StageOptionsKind.None, Level.Mode? fixedMode = null) {
        Id = id;
        Label = label;
        Scene = scene;
        FixedMode = fixedMode;
        OptionsKind = optionsKind;
    }
}

internal sealed class StageGroup {
    public readonly string Label;
    public readonly StageDefinition[] Stages;

    public StageGroup(string label, params StageDefinition[] stages) {
        Label = label;
        Stages = stages;
    }
}

internal static class StageCatalog {
    public static readonly StageGroup[] Groups = BuildGroups();
    private static readonly Dictionary<string, StageDefinition> ById = BuildIndex();

    public static bool TryGet(string stageId, out StageDefinition stage) {
        return ById.TryGetValue(stageId, out stage);
    }

    public static string Label(string stageId) {
        StageDefinition stage;
        return TryGet(stageId, out stage) ? stage.Label : stageId;
    }

    public static bool TryGetFixedMode(string stageId, out Level.Mode mode) {
        StageDefinition stage;
        if (TryGet(stageId, out stage) && stage.FixedMode.HasValue) {
            mode = stage.FixedMode.Value;
            return true;
        }
        mode = Level.Mode.Normal;
        return false;
    }

    private static Dictionary<string, StageDefinition> BuildIndex() {
        Dictionary<string, StageDefinition> index = new Dictionary<string, StageDefinition>(StringComparer.Ordinal);
        foreach (StageGroup group in Groups) {
            foreach (StageDefinition stage in group.Stages) {
                index.Add(stage.Id, stage);
            }
        }
        return index;
    }

    private static StageGroup[] BuildGroups() {
        List<StageGroup> groups = new List<StageGroup> {
            new StageGroup("Isle 1",
                new StageDefinition("Veggies", "The Root Pack", Levels.Veggies),
                new StageDefinition("Frogs", "Ribby & Croaks", Levels.Frogs),
                new StageDefinition("Slime", "Goopy Le Grande", Levels.Slime),
                new StageDefinition("FlyingBlimp", "Hilda Berg", Levels.FlyingBlimp),
                new StageDefinition("Flower", "Cagney Carnation", Levels.Flower),
                new StageDefinition("ForestFollies", "Forest Follies", Levels.Platforming_Level_1_1, Level.Mode.Normal),
                new StageDefinition("TreetopTrouble", "Treetop Trouble", Levels.Platforming_Level_1_2, Level.Mode.Normal),
                new StageDefinition("MausoleumI", "Mausoleum I", Levels.Mausoleum, Level.Mode.Easy)),
            new StageGroup("Isle 2",
                new StageDefinition("Baroness", "Baroness Von Bon Bon", Levels.Baroness),
                new StageDefinition("FlyingBird", "Wally Warbles", Levels.FlyingBird),
                new StageDefinition("FlyingGenie", "Djimmi The Great", Levels.FlyingGenie),
                new StageDefinition("Clown", "Beppi The Clown", Levels.Clown),
                new StageDefinition("Dragon", "Grim Matchstick", Levels.Dragon),
                new StageDefinition("FunfairFever", "Funfair Fever", Levels.Platforming_Level_2_1, Level.Mode.Normal),
                new StageDefinition("FunhouseFrazzle", "Funhouse Frazzle", Levels.Platforming_Level_2_2, Level.Mode.Normal),
                new StageDefinition("MausoleumII", "Mausoleum II", Levels.Mausoleum, Level.Mode.Normal)),
            new StageGroup("Isle 3",
                new StageDefinition("Bee", "Rumor Honeybottoms", Levels.Bee),
                new StageDefinition("Robot", "Dr. Kahl's Robot", Levels.Robot),
                new StageDefinition("SallyStagePlay", "Sally Stage Play", Levels.SallyStagePlay),
                new StageDefinition("Mouse", "Werner Werman", Levels.Mouse),
                new StageDefinition("Pirate", "Captain Brineybeard", Levels.Pirate),
                new StageDefinition("FlyingMermaid", "Cala Maria", Levels.FlyingMermaid),
                new StageDefinition("Train", "Phantom Express", Levels.Train),
                new StageDefinition("RuggedRidge", "Rugged Ridge", Levels.Platforming_Level_3_2, Level.Mode.Normal),
                new StageDefinition("PerilousPiers", "Perilous Piers", Levels.Platforming_Level_3_1, Level.Mode.Normal),
                new StageDefinition("MausoleumIII", "Mausoleum III", Levels.Mausoleum, Level.Mode.Hard)),
            new StageGroup("Hell",
                new StageDefinition(RngSpots.DiceMainPage, "King Dice", Levels.DicePalaceMain, dicePalace: true),
                new StageDefinition(RngSpots.DiceBoozePage, "Tipsy Troop", Levels.DicePalaceBooze, dicePalace: true),
                new StageDefinition(RngSpots.DiceChipsPage, "Chips Bettigan", Levels.DicePalaceChips, dicePalace: true),
                new StageDefinition(RngSpots.DiceCigarPage, "Mr. Wheezy", Levels.DicePalaceCigar, dicePalace: true),
                new StageDefinition(RngSpots.DiceDominoPage, "Pip and Dot", Levels.DicePalaceDomino, dicePalace: true),
                new StageDefinition(RngSpots.DiceRabbitPage, "Hopus Pocus", Levels.DicePalaceRabbit, dicePalace: true),
                new StageDefinition(RngSpots.DiceHorsePage, "Phear Lap", Levels.DicePalaceFlyingHorse, dicePalace: true),
                new StageDefinition(RngSpots.DiceRoulettePage, "Pirouletta", Levels.DicePalaceRoulette, dicePalace: true),
                new StageDefinition(RngSpots.DiceEightBallPage, "Mangosteen", Levels.DicePalaceEightBall, dicePalace: true),
                new StageDefinition(RngSpots.DiceMemoryPage, "Mr. Chimes", Levels.DicePalaceFlyingMemory, dicePalace: true),
                new StageDefinition("Devil", "The Devil", Levels.Devil))
        };
#if v1_3
        groups.Add(new StageGroup("DLC",
            new StageDefinition("OldMan", "Glumstone The Giant", Levels.OldMan),
            new StageDefinition("SnowCult", "Mortimer Freeze", Levels.SnowCult),
            new StageDefinition("Airplane", "The Howling Aces", Levels.Airplane),
            new StageDefinition("FlyingCowboy", "Esther Winchester", Levels.FlyingCowboy),
            new StageDefinition("RumRunners", "The Moonshine Mob", Levels.RumRunners),
            new StageDefinition("Saltbaker", "Chef Saltbaker", Levels.Saltbaker),
            new StageDefinition("Graveyard", "Demon and Angel", Levels.Graveyard, Level.Mode.Normal),
            new StageDefinition("ChessPawn", "Pawns", Levels.ChessPawn, Level.Mode.Normal),
            new StageDefinition("ChessKnight", "Knight", Levels.ChessKnight, Level.Mode.Normal),
            new StageDefinition("ChessBishop", "Bishop", Levels.ChessBishop, Level.Mode.Normal),
            new StageDefinition("ChessRook", "Rook", Levels.ChessRook, Level.Mode.Normal),
            new StageDefinition("ChessQueen", "Queen", Levels.ChessQueen, Level.Mode.Normal)));
#endif
        groups.Add(new StageGroup("Others",
            new StageDefinition("Tutorial", "Tutorial", Levels.Tutorial, Level.Mode.Normal),
#if v1_3
            new StageDefinition("ChaliceTutorial", "Chalice Tutorial", Levels.ChaliceTutorial, Level.Mode.Normal),
#endif
            new StageDefinition("ShmupTutorial", "Plane Tutorial", Levels.ShmupTutorial, Level.Mode.Normal),
            new StageDefinition("Win", "Scoreboard", Scenes.scene_win, StageOptionsKind.Scoreboard),
            new StageDefinition("Shop", "Shop", Scenes.scene_shop, fixedMode: Level.Mode.Normal),
#if v1_3
            new StageDefinition("DLCShop", "DLC Shop", Scenes.scene_shop_DLC, fixedMode: Level.Mode.Normal),
#endif
            new StageDefinition("House", "Elder Kettle's House", Levels.House, Level.Mode.Normal),
            new StageDefinition("DiceGate", "Die House", Levels.DiceGate, Level.Mode.Normal,
                optionsKind: StageOptionsKind.DiceGate),
#if v1_3
            new StageDefinition("ChessCastle", "King of Games' Castle", Levels.ChessCastle, Level.Mode.Normal),
#endif
            new StageDefinition("MapIsle1", "Isle 1", Scenes.scene_map_world_1, fixedMode: Level.Mode.Normal),
            new StageDefinition("MapIsle2", "Isle 2", Scenes.scene_map_world_2, fixedMode: Level.Mode.Normal),
            new StageDefinition("MapIsle3", "Isle 3", Scenes.scene_map_world_3, fixedMode: Level.Mode.Normal),
            new StageDefinition("MapHell", "Hell", Scenes.scene_map_world_4, fixedMode: Level.Mode.Normal)
#if v1_3
            , new StageDefinition("MapDLC", "DLC", Scenes.scene_map_world_DLC, fixedMode: Level.Mode.Normal)
#endif
        ));
        return groups.ToArray();
    }
}
