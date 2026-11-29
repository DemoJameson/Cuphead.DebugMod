using System;
using HarmonyLib;
using UnityEngine;

namespace BepInEx.CupheadDebugMod.Components;

/// <summary>Session-held DicePalace load options and HP/Super retry state.</summary>
internal sealed class DicePalaceLoadOptions {
    public static readonly string[] StartingSpaceLabels = {
        "Start", "1", "2", "3", "Safe #1", "4", "5", "6", "Safe #2",
        "7", "8", "9", "Safe #3", "Start Over", "Fin"
    };

    private static bool hasApplied;
    private static bool lastAppliedBoardStart;
    private static int lastHealth = 3;
    private static float lastSuperMeter;
    private static int lastStartingSpace;
    private static bool hasLoadedStats;
#if v1_3
    private static PlayersStatsBossesHub loadedPlayerOneStats;
    private static PlayersStatsBossesHub loadedPlayerTwoStats;
#else
    private static DicePalaceMainLevelGameInfo.PlayerStats loadedPlayerOneStats;
    private static DicePalaceMainLevelGameInfo.PlayerStats loadedPlayerTwoStats;
#endif

    public static bool IsActiveScene {
        get {
            if (Level.IsDicePalace) {
                return true;
            }
            string sceneName = PluginComponent.CurrentSceneName;
            return !string.IsNullOrEmpty(sceneName) &&
                sceneName.StartsWith("scene_level_dice_palace", StringComparison.Ordinal);
        }
    }

    [HarmonyPatch(typeof(Level), "Start")]
    [HarmonyPostfix]
    private static void CaptureLoadedPlayerStats(Level __instance) {
        if (__instance == null || !IsActiveScene) {
            hasLoadedStats = false;
            return;
        }
        loadedPlayerOneStats = ClonePlayerStats(DicePalaceMainLevelGameInfo.PLAYER_ONE_STATS);
        loadedPlayerTwoStats = ClonePlayerStats(DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS);
        hasLoadedStats = true;
    }

    public static void ClearLoadedStats() {
        hasLoadedStats = false;
        loadedPlayerOneStats = null;
        loadedPlayerTwoStats = null;
    }

    public static void ReapplyLoadedStats() {
        if (!hasLoadedStats) {
            ReapplyLast();
            return;
        }
        DicePalaceMainLevelGameInfo.PLAYER_ONE_STATS = ClonePlayerStats(loadedPlayerOneStats);
        DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS = PlayerManager.Multiplayer
            ? ClonePlayerStats(loadedPlayerTwoStats)
            : null;
    }

    public static void LoadWithRetryTiming(Levels level) {
        float transitionStartTime = SceneLoader.properties.transitionStartTime;
        SceneLoader.properties.transitionStartTime = 0.25f;
        SceneLoader.SetCurrentLevel(level);
        SceneLoader.LoadScene(LevelProperties.GetLevelScene(level), SceneLoader.Transition.Fade,
            SceneLoader.Transition.Iris, SceneLoader.Icon.None);
        SceneLoader.properties.transitionStartTime = transitionStartTime;
    }

    public int Health {
        get { return Mathf.Clamp(HealthValue, 1, 9); }
        set { HealthValue = Mathf.RoundToInt(value); }
    }

    public float SuperMeter {
        get { return Mathf.Clamp(SuperValue, 0f, 50f); }
        set { SuperValue = (float)Math.Round(Mathf.Clamp(value, 0f, 50f), 2); }
    }

    private int HealthValue = 3;
    private float SuperValue;
    private int StartingSpaceValue;

    public int StartingSpace {
        get { return Mathf.Clamp(StartingSpaceValue, 0, StartingSpaceLabels.Length - 1); }
        set { StartingSpaceValue = Mathf.Clamp(value, 0, StartingSpaceLabels.Length - 1); }
    }

    public void Apply(bool applyBoardStart) {
        lastHealth = Health;
        lastSuperMeter = SuperMeter;
        lastStartingSpace = StartingSpace;
        lastAppliedBoardStart = applyBoardStart;
        hasApplied = true;
        WriteHubStats(lastHealth, lastSuperMeter);
        if (applyBoardStart) {
            WriteBoardStart(lastStartingSpace);
        }
    }

    public static void ReapplyLast() {
        if (!hasApplied) {
            return;
        }
        WriteHubStats(lastHealth, lastSuperMeter);
        if (lastAppliedBoardStart) {
            WriteBoardStart(lastStartingSpace);
        }
    }

    public static void ClearLast() {
        hasApplied = false;
        lastAppliedBoardStart = false;
    }

    private static void WriteBoardStart(int startingSpace) {
        DicePalaceMainLevelGameInfo.PLAYER_SPACES_MOVED = startingSpace;
        DicePalaceMainLevelGameInfo.TURN_COUNTER = 0;
    }

#if v1_3
    private static PlayersStatsBossesHub ClonePlayerStats(PlayersStatsBossesHub source) {
        if (source == null) {
            return null;
        }
        return new PlayersStatsBossesHub {
            HP = source.HP,
            BonusHP = source.BonusHP,
            SuperCharge = source.SuperCharge,
            healerHP = source.healerHP,
            healerHPReceived = source.healerHPReceived,
            healerHPCounter = source.healerHPCounter
        };
    }
#else
    private static DicePalaceMainLevelGameInfo.PlayerStats ClonePlayerStats(
        DicePalaceMainLevelGameInfo.PlayerStats source) {
        if (source == null) {
            return null;
        }
        return new DicePalaceMainLevelGameInfo.PlayerStats {
            HP = source.HP,
            BonusHP = source.BonusHP,
            Super = source.Super
        };
    }
#endif

    private static void WriteHubStats(int health, float superMeter) {
        int bonusHealth = Math.Max(0, health - 3);
#if v1_3
        DicePalaceMainLevelGameInfo.PLAYER_ONE_STATS = new PlayersStatsBossesHub {
            HP = health,
            BonusHP = bonusHealth,
            SuperCharge = superMeter
        };
        if (PlayerManager.Multiplayer) {
            DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS = new PlayersStatsBossesHub {
                HP = health,
                BonusHP = bonusHealth,
                SuperCharge = superMeter
            };
        } else {
            DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS = null;
        }
#else
        DicePalaceMainLevelGameInfo.PLAYER_ONE_STATS = new DicePalaceMainLevelGameInfo.PlayerStats {
            HP = health,
            BonusHP = bonusHealth,
            Super = superMeter
        };
        if (PlayerManager.Multiplayer) {
            DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS = new DicePalaceMainLevelGameInfo.PlayerStats {
                HP = health,
                BonusHP = bonusHealth,
                Super = superMeter
            };
        } else {
            DicePalaceMainLevelGameInfo.PLAYER_TWO_STATS = null;
        }
#endif
    }
}
