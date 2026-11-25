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
internal class RumRunnersPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // The spider's first pass action is rolled once when the phase's run coroutine starts
    // (N = does nothing, M = drops a mine).
    [HarmonyPatch(typeof(RumRunnersLevelSpider), "run_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void SpiderActionManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("Rand::Bool") == true)) {
            cursor.EmitDelegate<Func<bool, bool>>(randomAction => RngState.Index(
                RngSpots.RumSpiderFirstAction, Mode, randomAction ? 0 : 1, 2, false) == 0);
        }

        // The position, action and action position cycles are flattened starts: the pin
        // lands on the entry just before the chosen one because PatternString pops
        // advance before reading.
        if (TryGotoAfterPatternStringCtor(cursor, "<spiderPositionString>")) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(positions =>
                PinFlattened(positions, RngSpots.RumSpiderPosition));
        }

        if (TryGotoAfterPatternStringCtor(cursor, "<spiderActionString>")) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(actions =>
                PinFlattened(actions, RngSpots.RumSpiderAction));
        }

        if (TryGotoAfterPatternStringCtor(cursor, "<spiderActionPositionString>")) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(actionPositions =>
                PinFlattened(actionPositions, RngSpots.RumSpiderActionPosition));
        }
    }

    private static bool TryGotoAfterPatternStringCtor(ILCursor cursor, string targetField) {
        cursor.Index = 0;
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            if (cursor.Next.OpCode == OpCodes.Stfld && cursor.Next.Operand.ToString().Contains(targetField)) {
                return true;
            }
        }
        return false;
    }

    private static PatternString PinFlattened(PatternString pattern, string spotId) {
        int flat = RngState.Index(spotId, Mode, -1, FlattenedLength(pattern), true);
        if (flat >= 0) {
            ApplyFlattened(pattern, flat);
        }
        return pattern;
    }

    private static int FlattenedLength(PatternString pattern) {
        int total = 0;
        foreach (string row in pattern.mainPatternString) {
            total += row.Split(new[] { ',' }).Length;
        }
        return total;
    }

    private static void ApplyFlattened(PatternString pattern, int flat) {
        int running = 0;
        for (int main = 0; main < pattern.mainPatternString.Length; main++) {
            int count = pattern.mainPatternString[main].Split(new[] { ',' }).Length;
            if (flat < running + count) {
                pattern.mainIndex = main;
                pattern.subIndex = flat - running;
                pattern.subPatternString = pattern.mainPatternString[main].Split(new[] { ',' });
                return;
            }
            running += count;
        }
    }

    // The mine placement walks a flattened cycle from a rolled start, decided when the
    // spider initializes.
    [HarmonyPatch(typeof(RumRunnersLevelSpider), nameof(RumRunnersLevelSpider.LevelInit))]
    [HarmonyPostfix]
    private static void MinePlacementManipulator(RumRunnersLevelSpider __instance) {
        string[] rows = __instance.properties.CurrentState.mine.minePlacementString;
        int flat = RngState.Index(RngSpots.RumMinePlacement, Mode, -1, FlattenedStringLength(rows), false);
        if (flat >= 0) {
            int running = 0;
            for (int main = 0; main < rows.Length; main++) {
                int count = rows[main].Split(new[] { ',' }).Length;
                if (flat < running + count) {
                    __instance.mineMainIndex = main;
                    __instance.mineIndex = flat - running;
                    return;
                }
                running += count;
            }
        }
    }

    private static int FlattenedStringLength(string[] rows) {
        int total = 0;
        foreach (string row in rows) {
            total += row.Split(new[] { ',' }).Length;
        }
        return total;
    }

    // The anteater's snout position is a flattened start; its action is a row pick (the
    // action string always reads from its first entry).
    [HarmonyPatch(typeof(RumRunnersLevelAnteater), nameof(RumRunnersLevelAnteater.LevelInit))]
    [HarmonyPostfix]
    private static void SnoutManipulator(RumRunnersLevelAnteater __instance) {
        PatternString position = __instance.snoutPositionPattern;
        if (position != null) {
            int flat = RngState.Index(RngSpots.RumSnoutPosition, Mode, -1, FlattenedLength(position), true);
            if (flat >= 0) {
                ApplyFlattened(position, flat);
            }
        }

        string[] rows = __instance.properties.CurrentState.anteaterSnout.snoutActionArray;
        if (rows.Length > 0) {
            int pick = RngState.Index(RngSpots.RumSnoutAction, Mode, __instance.snoutAttackPattern.GetMainStringIndex(), rows.Length, false);
            __instance.snoutAttackPattern.SetMainStringIndex(pick);
            __instance.snoutAttackPattern.SetSubStringIndex(0);
            __instance.snoutAttackPattern.subPatternString = rows[pick].Split(new[] { ',' });
        }
    }
}
#endif
