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
internal class OldManPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // Phase 1 walks one fixed attack cycle from a rolled start, per difficulty.
    [HarmonyPatch(typeof(OldManLevel), nameof(OldManLevel.PartialInit))]
    [HarmonyPostfix]
    public static void PhaseOnePatternManipulator(OldManLevel __instance) {
        LevelProperties.OldMan.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.OldManMainPattern, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // The platform removal order is one of the game's rows, picked once per phase.
    [HarmonyPatch(typeof(OldManLevelPlatformManager), "handle_remove_platforms_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void PlatformRemoveOrderManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Platforms::removeOrder") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("UnityEngine.Random::Range") == true)) {
            cursor.EmitDelegate<Func<int, int>>(randomIndex => {
                string[] rows = RemoveOrderRows();
                return RngState.Index(RngSpots.OldManPlatformRemoval, Mode, randomIndex, rows.Length, false);
            });
        }
    }

    private static string[] RemoveOrderRows() {
        object properties = typeof(LevelProperties.OldMan)
            .GetMethod("GetMode", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { Mode });
        if (properties == null) {
            return new string[0];
        }
        object[] states = (object[])RngSpots.FindField(typeof(LevelProperties.OldMan), "states").GetValue(properties);
        if (states == null || states.Length < 2) {
            return new string[0];
        }
        return ((LevelProperties.OldMan.State)states[1]).platforms.removeOrder;
    }

    // The sock puppet pop positions are flattened starts into the game's main/sub
    // PatternString cycles, decided once when the ball attack runs.
    [HarmonyPatch(typeof(OldManLevelSockPuppetHandler), "bounce_ball_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void PuppetPositionManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (TryGotoAfterPuppetPatternCtor(cursor, "Hands::leftHandPosString")) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(positions =>
                PinFlattened(positions, RngSpots.OldManPuppetLeft));
        }

        cursor.Index = 0;
        if (TryGotoAfterPuppetPatternCtor(cursor, "Hands::rightHandPosString")) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(positions =>
                PinFlattened(positions, RngSpots.OldManPuppetRight));
        }
    }

    private static bool TryGotoAfterPuppetPatternCtor(ILCursor cursor, string handPositionField) {
        return cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Ldfld && i.Operand.ToString().Contains(handPositionField)) &&
               cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"));
    }

    private static PatternString PinFlattened(PatternString positions, string spotId) {
        int flat = RngState.Index(spotId, Mode, -1, FlattenedLength(positions), true);
        if (flat >= 0) {
            ApplyFlattened(positions, flat);
        }
        return positions;
    }

    private static int FlattenedLength(PatternString positions) {
        int total = 0;
        foreach (string row in positions.mainPatternString) {
            total += row.Split(new[] { ',' }).Length;
        }
        return total;
    }

    private static void ApplyFlattened(PatternString positions, int flat) {
        int running = 0;
        for (int main = 0; main < positions.mainPatternString.Length; main++) {
            int count = positions.mainPatternString[main].Split(new[] { ',' }).Length;
            if (flat < running + count) {
                positions.mainIndex = main;
                positions.subIndex = flat - running;
                positions.subPatternString = positions.mainPatternString[main].Split(new[] { ',' });
                return;
            }
            running += count;
        }
    }
}
#endif
