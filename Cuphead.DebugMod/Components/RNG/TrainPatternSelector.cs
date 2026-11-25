using System;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace BepInEx.CupheadDebugMod.Components.RNG;

// All values come from RngState, which passes vanilla results through untouched and only
// resolves configured spots (see Rng/RngSpots.cs for the catalog).
[HarmonyPatch]
public class TrainPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // The first pumpkin's side is rolled once per fight and then strictly alternates, so
    // the roll is replaced in place (pass-through: no extra Rand.Bool() is consumed,
    // unlike the legacy hook which re-rolled and shifted the vanilla RNG stream).
    [HarmonyPatch(typeof(TrainLevel), "pumpkins_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void PumpkinManipulator(ILContext il) {
        ILCursor ilCursor = new(il);
        while (ilCursor.TryGotoNext(MoveType.Before, i => i.OpCode == OpCodes.Stfld && i.Operand.ToString().Contains("<dir>__0"))) {
            ilCursor.EmitDelegate<Func<int, int>>(dir => RngState.Index(
                RngSpots.TrainPumpkinSide, Mode, dir > 0 ? 0 : 1, 2, false) == 0 ? 1 : -1);
            break;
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
