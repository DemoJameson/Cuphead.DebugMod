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
public class FlyingMermaidPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    private static readonly FieldInfo FishPatternField = typeof(FlyingMermaidLevelMermaid).GetField(
        "fishPattern", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo FishIndexField = typeof(FlyingMermaidLevelMermaid).GetField(
        "fishIndex", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo SummonPatternField = typeof(FlyingMermaidLevelMermaid).GetField(
        "summonPattern", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo SummonIndexField = typeof(FlyingMermaidLevelMermaid).GetField(
        "summonIndex", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo SpreadPinkIndexField = typeof(FlyingMermaidLevelMermaid).GetField(
        "spreadFishPinkIndex", BindingFlags.Instance | BindingFlags.NonPublic);

    // The fight carries exactly one spreadshot and one homer fish in a shuffled order;
    // pinning replaces the array with a fixed one so the start index always maps to the
    // same fish.
    private static readonly FlyingMermaidLevelMermaid.FishPossibility[] FixedFish =
        { FlyingMermaidLevelMermaid.FishPossibility.Spreadshot, FlyingMermaidLevelMermaid.FishPossibility.Homer };

    [HarmonyPatch(typeof(FlyingMermaidLevel), nameof(FlyingMermaidLevel.PartialInit))]
    [HarmonyPostfix]
    public static void PhasePatternManipulator(FlyingMermaidLevel __instance) {
        LevelProperties.FlyingMermaid.State[] states = (LevelProperties.FlyingMermaid.State[])RngSpots.FindField(
            typeof(LevelProperties.FlyingMermaid), "states").GetValue(__instance.properties);
        if (states == null || states.Length < 1) {
            return;
        }
        PinCycle(RngSpots.MermaidMainPattern, states[0]);
        if (Mode == Level.Mode.Easy && states.Length > 1) {
            PinCycle(RngSpots.MermaidGenericPattern, states[1]);
        }
    }

    private static void PinCycle(string spotId, LevelProperties.FlyingMermaid.State state) {
        if (state == null || state.patterns == null || state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(spotId, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // The fish pair, the summon permutation, and the spreadshot parry walk are all
    // decided once when the mermaid initializes.
    [HarmonyPatch(typeof(FlyingMermaidLevelMermaid), nameof(FlyingMermaidLevelMermaid.LevelInit))]
    [HarmonyPostfix]
    public static void MermaidInitManipulator(FlyingMermaidLevelMermaid __instance, LevelProperties.FlyingMermaid properties) {
        int fishPick = RngState.Index(RngSpots.MermaidFishType, Mode, -1, 2, false);
        if (fishPick >= 0) {
            FishPatternField.SetValue(__instance, FixedFish);
            FishIndexField.SetValue(__instance, RngState.Index(
                RngSpots.MermaidFishType, Mode, (int)FishIndexField.GetValue(__instance), 2, true));
        }

        int orderPick = RngState.Index(RngSpots.MermaidSummonOrder, Mode, -1, 6, false);
        if (orderPick >= 0) {
            SummonPatternField.SetValue(__instance, SummonPermutation(orderPick));
            SummonIndexField.SetValue(__instance, RngState.Index(
                RngSpots.MermaidSummonStart, Mode, (int)SummonIndexField.GetValue(__instance), 3, true));
        }

#if !v1_0
        FieldInfo pinkField = RngSpots.FindField(typeof(LevelProperties.FlyingMermaid.SpreadshotFish), "spreadshotPinkString");
        string pink = pinkField == null ? null : (string)pinkField.GetValue(properties.CurrentState.spreadshotFish);
#else
        string pink = null;
#endif
        if (!string.IsNullOrEmpty(pink)) {
            SpreadPinkIndexField.SetValue(__instance, RngState.Index(
                RngSpots.MermaidSpreadPink, Mode, (int)SpreadPinkIndexField.GetValue(__instance), pink.Length, false));
        }
    }

    /// <summary>The fight shuffles the three summons; the six permutations below are all
    /// outcomes vanilla can roll (same enumeration as the catalog's option list).</summary>
    private static FlyingMermaidLevelMermaid.SummonPossibility[] SummonPermutation(int index) {
        FlyingMermaidLevelMermaid.SummonPossibility[] names = {
            FlyingMermaidLevelMermaid.SummonPossibility.Seahorse,
            FlyingMermaidLevelMermaid.SummonPossibility.Pufferfish,
            FlyingMermaidLevelMermaid.SummonPossibility.Turtle
        };
        int count = 0;
        for (int a = 0; a < 3; a++) {
            for (int b = 0; b < 3; b++) {
                if (b == a) {
                    continue;
                }
                if (count++ == index) {
                    return new[] { names[a], names[b], names[3 - a - b] };
                }
            }
        }
        return names;
    }

    // The pufferfish re-rolls its spawn row and its parry spacing on every summon attack.
    [HarmonyPatch(typeof(FlyingMermaidLevelMermaid), "summonPufferfish_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void PufferfishManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Pufferfish::spawnString") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("GetRandom") == true)) {
            cursor.EmitDelegate<Func<string, string>>(rolled => {
                string[] rows = MermaidRows(mode0 => mode0.pufferfish.spawnString);
                int vanilla = Array.IndexOf(rows, rolled);
                if (vanilla < 0) {
                    return rolled;
                }
                int pick = RngState.Index(RngSpots.MermaidPufferfishPattern, Mode, vanilla, rows.Length, false);
                return rows[pick];
            });
        }

        cursor.Index = 0;
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Pufferfish::pinkPufferSpawnRange") == true,
                   i => i.OpCode == OpCodes.Callvirt && i.Operand?.ToString().Contains("RandomInt") == true)) {
            cursor.EmitDelegate<Func<int, int>>(rolled => {
                MinMax range = MermaidRange(mode0 => mode0.pufferfish.pinkPufferSpawnRange);
                int count = (int)range.max - (int)range.min + 1;
                int pick = RngState.Index(RngSpots.MermaidPufferfishParry, Mode, rolled - (int)range.min, count, false);
                return (int)range.min + pick;
            });
            cursor.Index++; // avoid infinite loops
        }
    }

    // The final phase's pillar rows walk from one rolled start index.
    [HarmonyPatch(typeof(FlyingMermaidLevelMerdusaHead), "spawn_yellow_dots_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void PillarManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Coral::yellowDotPosString") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("UnityEngine.Random::Range") == true)) {
            cursor.EmitDelegate<Func<int, int>>(randomIndex => {
                string[] rows = MermaidRows(mode0 => mode0.coral.yellowDotPosString);
                return RngState.Index(RngSpots.MermaidPillarStart, Mode, randomIndex, rows.Length, false);
            });
        }
    }

    private static string[] MermaidRows(Func<LevelProperties.FlyingMermaid.State, string[]> pick) {
        LevelProperties.FlyingMermaid properties = LevelProperties.FlyingMermaid.GetMode(Mode);
        LevelProperties.FlyingMermaid.State[] states = (LevelProperties.FlyingMermaid.State[])RngSpots.FindField(
            typeof(LevelProperties.FlyingMermaid), "states").GetValue(properties);
        return states != null && states.Length > 0 ? pick(states[0]) : new string[0];
    }

    private static MinMax MermaidRange(Func<LevelProperties.FlyingMermaid.State, MinMax> pick) {
        LevelProperties.FlyingMermaid properties = LevelProperties.FlyingMermaid.GetMode(Mode);
        LevelProperties.FlyingMermaid.State[] states = (LevelProperties.FlyingMermaid.State[])RngSpots.FindField(
            typeof(LevelProperties.FlyingMermaid), "states").GetValue(properties);
        return states != null && states.Length > 0 ? pick(states[0]) : new MinMax(0f, 1f);
    }
}
