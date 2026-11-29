using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BepInEx.CupheadDebugMod.Components;

public class WinScreenLoadOverride : PluginComponent {
    private const float GoalTime = 120f;
    private static WinScreenLoadOptions pending;
    private static Level.Mode pendingMode;

    private void Awake() {
        HookHelper.ActiveSceneChanged((previous, next) => {
            if (next.name != "scene_win" && next.name != "scene_load_helper") {
                Clear();
            }
        });
    }

    internal static void Request(WinScreenLoadOptions options, Level.Mode mode) {
        Clear();
        pending = options;
        pendingMode = mode;
    }

    public static void Clear() {
        pending = null;
    }

    [HarmonyPatch(typeof(WinScreen), "Awake")]
    [HarmonyPrefix]
    private static void AwakePrefix() {
        if (pending == null) {
            return;
        }
        WinScreenLoadOptions options = pending;
        Level.Mode mode = pendingMode;
        pending = null;
        Cuphead.Init(false);

        LevelScoringData data = new LevelScoringData {
            time = options.Time,
            goalTime = GoalTime,
            numTimesHit = Mathf.Clamp(3 - options.Health, 0, 3),
            numParries = options.Parries,
            superMeterUsed = options.SuperMeter,
            coinsCollected = options.GoldCoin,
            difficulty = mode,
            pacifistRun = false,
            useCoinsInsteadOfSuperMeter = options.Variant == WinScreenVariant.RunNGun
        };
#if v1_3
        data.finalHP = options.Health;
        data.usedDjimmi = false;
        data.player1IsChalice = false;
        data.player2IsChalice = false;
#endif
        LevelScoringData.Grade grade = data.CalculateGrade();
        bool bossVariant = options.Variant == WinScreenVariant.Boss;

        Level.SetCurrentMode(mode);
        SetLevelProperty("ScoringData", data);
        SetLevelProperty("Grade", grade);
        SetLevelProperty("Difficulty", mode);
        SetLevelProperty("PreviousDifficulty", mode);
        SetLevelProperty("PreviousLevel", bossVariant ? Levels.Veggies : Levels.Platforming_Level_1_1);
        SetLevelProperty("PreviousLevelType", bossVariant ? Level.Type.Battle : Level.Type.Platforming);
        SetLevelProperty("PreviouslyWon", !options.NewBest);
        SetLevelProperty("PreviousGrade", options.NewBest ? LevelScoringData.Grade.DMinus : grade);
        SetLevelProperty("Won", true);
        SetLevelProperty("IsDicePalace", false);
        SetLevelProperty("IsDicePalaceMain", false);
        SetLevelProperty("IsTowerOfPower", false);
        SetLevelProperty("IsChessBoss", false);
        SetLevelProperty("IsGraveyard", false);
        SetLevelProperty("OverrideDifficulty", false);
    }

    private static void SetLevelProperty(string name, object value) {
        PropertyInfo property = AccessTools.Property(typeof(Level), name);
        if (property != null && property.CanWrite) {
            property.SetValue(null, value, null);
        }
    }
}
