#if v1_3
using System;
using System.Collections;
using System.Reflection;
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

    // The parachute troopers start their side and parryable-shot cycles at one flattened
    // entry each.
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

    // The turret starts on one laser position row and then walks the rows in order.
    [HarmonyPatch(typeof(AirplaneLevelLeader), "laser_main_cr")]
    [HarmonyPostfix]
    public static void AirplaneTurretPatternManipulator(AirplaneLevelLeader __instance) {
        string[] rows = TurretRows();
        if (rows.Length == 0) {
            return;
        }
        __instance.laserPositionStringsMainIndex = RngState.Index(
            RngSpots.AirTurretPattern, Mode, __instance.laserPositionStringsMainIndex, rows.Length, false);
    }

    private static string[] TurretRows() {
        object properties = typeof(LevelProperties.Airplane)
            .GetMethod("GetMode", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { Mode });
        if (properties == null) {
            return new string[0];
        }
        object[] states = (object[])RngSpots.FindField(typeof(LevelProperties.Airplane), "states").GetValue(properties);
        if (states == null || states.Length < 3) {
            return new string[0];
        }
        return ((LevelProperties.Airplane.State)states[2]).turrets.positionString;
    }
}
#endif
