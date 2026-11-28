#if v1_3
using System;
using System.Collections;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace BepInEx.CupheadDebugMod.Components.RNG;

// All values come from RngState, which passes vanilla results through untouched and only
// resolves configured spots (see Rng/RngSpots.cs for the catalog).
[HarmonyPatch]
internal class AirplanePatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // The bulldog plane re-rolls its attack delay per round and starts its attack type
    // cycle at one flattened entry of the game's fixed cycle.
    [HarmonyPatch(typeof(AirplaneLevelBulldogPlane), "mainattack_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void MainAttackManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Main::attackDelayRange") == true,
                i => i.OpCode == OpCodes.Callvirt && i.Operand?.ToString().Contains("MinMax::RandomFloat") == true)) {
            cursor.EmitDelegate<Func<float, float>>(randomDelay => RngState.Float(
                RngSpots.AirAttackDelay, Mode, randomDelay));
        }

        cursor.Index = 0;
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(attackType => {
                int pick = RngState.Index(RngSpots.AirAttackType, Mode, -1, SubLength(attackType), true);
                if (pick >= 0) {
                    attackType.SetSubStringIndex(pick);
                }
                return attackType;
            });
        }
    }

    private static int SubLength(PatternString pattern) {
        return pattern.subPatternString.Length;
    }

    // The terrier plane's spin direction is decided once when phase 2 starts.
    [HarmonyPatch(typeof(AirplaneLevel), "handle_terriers_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void TerrierRotationManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("Rand::Bool") == true)) {
            cursor.EmitDelegate<Func<bool, bool>>(isClockwise => RngState.Index(
                RngSpots.AirTerrierRotation, Mode, isClockwise ? 0 : 1, 2, false) == 0);
        }
    }

    // Parachute and Cat attacks share the side cycle; parachute boomerangs have their own
    // regular/parryable cycle.
    [HarmonyPatch(typeof(AirplaneLevelBulldogPlane), nameof(AirplaneLevelBulldogPlane.LevelInit))]
    [HarmonyPostfix]
    private static void ParachuteSideManipulator(AirplaneLevelBulldogPlane __instance) {
        int pick = RngState.Index(RngSpots.AirParachuteSide, Mode, -1, __instance.sideString.subPatternString.Length, true);
        if (pick >= 0) {
            __instance.sideString.SetSubStringIndex(pick);
        }
    }

    [HarmonyPatch(typeof(AirplaneLevelBulldogParachute), "Awake")]
    [HarmonyPostfix]
    private static void ParachutePinkManipulator(AirplaneLevelBulldogParachute __instance) {
        int pick = RngState.Index(RngSpots.AirParachutePink, Mode, -1, __instance.pinkString.subPatternString.Length, true);
        if (pick >= 0) {
            __instance.pinkString.SetSubStringIndex(pick);
        }
    }

    // The dogcopter rolls its laser row once at level start, then advances to the next
    // row after each phase-3 laser attack.
    [HarmonyPatch(typeof(AirplaneLevelLeader), nameof(AirplaneLevelLeader.LevelInit))]
    [HarmonyPostfix]
    public static void AirplaneLaserPatternManipulator(AirplaneLevelLeader __instance, LevelProperties.Airplane properties) {
        string[] rows = properties.CurrentState.laser.laserPositionStrings;
        if (rows == null || rows.Length == 0) {
            return;
        }
        __instance.laserPositionStringsMainIndex = RngState.Index(
            RngSpots.AirLaserPattern, Mode, __instance.laserPositionStringsMainIndex, rows.Length, false);
    }
}
#endif
