using System;
using System.Collections;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using UnityEngine;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace BepInEx.CupheadDebugMod.Components.RNG;

// All values come from RngState, which passes vanilla results through untouched and only
// resolves configured spots (see Rng/RngSpots.cs for the catalog).
[HarmonyPatch]
public class TrainPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;
    private static TrainLevel currentLevel;

    [HarmonyPatch(typeof(TrainLevel), nameof(TrainLevel.PartialInit))]
    [HarmonyPostfix]
    public static void RememberLevel(TrainLevel __instance) {
        currentLevel = __instance;
    }

    // pumpkins_cr is identical in all four versions. Redirect its call from OnLevelStart
    // and run a wholesale replacement, avoiding the unreliable outer-iterator prefix.
    [HarmonyPatch(typeof(TrainLevel), nameof(TrainLevel.OnLevelStart))]
    [HarmonyILManipulator]
    public static void PumpkinCallManipulator(ILContext il) {
        ILCursor cursor = new(il);
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("pumpkins_cr") == true)) {
            cursor.EmitDelegate<Func<IEnumerator, IEnumerator>>(original =>
                currentLevel == null ? original : new_pumpkins_cr(currentLevel));
            cursor.Index++;
        }
    }

    private static IEnumerator new_pumpkins_cr(TrainLevel __instance) {
        int vanillaDir = Rand.Bool() ? 1 : -1;
        int dir = vanillaDir;
        if (Mode != Level.Mode.Easy) {
            int selected = RngState.Index(RngSpots.TrainPumpkinSide, Mode,
                vanillaDir > 0 ? 0 : 1, 2, false);
            dir = selected == 0 ? 1 : -1;
        }

        Transform target = __instance.rightValve;
        LevelProperties.Train.Pumpkins p = __instance.properties.CurrentState.pumpkins;
        for (;;) {
            yield return CupheadTime.WaitForSeconds(__instance, p.delay);
            if (__instance.pumpkinsEnabled) {
                __instance.pumpkinPrefab.Create(new Vector2(840 * -dir, 280f), dir,
                    p.speed, p.health, p.fallTime, target);
                dir *= -1;
                if (__instance.train.state != TrainLevelTrain.State.BlindSpecter) {
                    target = dir < 0 ? __instance.rightValve : __instance.leftValve;
                }
            }
        }
    }

    // The starting lollipop ghoul is rolled once per fight; the game's counter then
    // alternates, and a counter of 0 makes the right ghoul attack first.
    [HarmonyPatch(typeof(TrainLevelLollipopGhoulsManager), "ghouls_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void GhoulManipulator(ILContext il) {
        ILCursor ilCursor = new(il);
        while (ilCursor.TryGotoNext(MoveType.Before, i => i.OpCode == OpCodes.Stfld && i.Operand.ToString().Contains("current"))) {
            ilCursor.EmitDelegate<Func<int, int>>(current => RngState.Index(
                RngSpots.TrainStartingGhoul, Mode, current == 1 ? 0 : 1, 2, false) == 0 ? 1 : 0);
            break;
        }
    }
}
