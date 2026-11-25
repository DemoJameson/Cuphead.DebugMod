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
internal class SaltbakerPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // The table's sugarcube intro is decided once when the fight starts.
    [HarmonyPatch(typeof(SaltbakerLevelSaltbaker), "intro_cr")]
    [HarmonyPostfix]
    public static void PhaseOneTableManipulator(SaltbakerLevelSaltbaker __instance) {
        bool vanilla = __instance.animator.GetBool("IntroCubes");
        int pick = RngState.Index(RngSpots.SaltTablePattern, Mode, vanilla ? 0 : 1, 2, false);
        __instance.animator.SetBool("IntroCubes", pick == 0);
    }

    // Phase 1 walks one fixed attack cycle from a rolled start; the game never consumes a
    // Strawberry entry, which is why the catalog grays those rows out.
    [HarmonyPatch(typeof(SaltbakerLevel), nameof(SaltbakerLevel.Start))]
    [HarmonyPostfix]
    public static void PhaseOnePatternManipulator(SaltbakerLevel __instance) {
        LevelProperties.Saltbaker.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.SaltMainPattern, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // The sugarcubes' parryable-shot walk starts at one flattened entry of the game's
    // fixed sequence.
    [HarmonyPatch(typeof(SaltbakerLevelSaltbaker), nameof(SaltbakerLevelSaltbaker.LevelInit))]
    [HarmonyPostfix]
    public static void PhaseOneSugarParryManipulator(SaltbakerLevelSaltbaker __instance) {
        PatternString parry = __instance.sugarcubesParryString;
        if (parry == null) {
            return;
        }
        int pick = RngState.Index(RngSpots.SaltSugarParry, Mode, -1, parry.subPatternString.Length, true);
        if (pick >= 0) {
            parry.SetSubStringIndex(pick);
        }
    }

    // The cutter saws enter from one side per phase, decided once.
    [HarmonyPatch(typeof(SaltbakerLevel), nameof(SaltbakerLevel.SpawnCutters))]
    [HarmonyILManipulator]
    public static void PhaseThreeCutterManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("Rand::Bool") == true)) {
            cursor.EmitDelegate<Func<bool, bool>>(isRight => RngState.Index(
                RngSpots.SaltSawSide, Mode, isRight ? 0 : 1, 2, false) == 0);
        }
    }
}
#endif
