using System;
using System.Collections;
using System.Reflection;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using static DicePalaceMainLevelDice;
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
    [HarmonyPatch(typeof(FlyingMermaidLevelMermaid), nameof(FlyingMermaidLevelMermaid.StartSummon))]
    [HarmonyPrefix]
    public static bool NewStartSummon(ref FlyingMermaidLevelMermaid __instance) {
        __instance.state = FlyingMermaidLevelMermaid.State.Summon;
        __instance.StartCoroutine(new_summon_cr(__instance));
        return false;
    }

    private static IEnumerator new_summon_cr(FlyingMermaidLevelMermaid __instance) {
        LevelProperties.FlyingMermaid.Summon p = __instance.properties.CurrentState.summon;
        __instance.animator.SetBool("Summon", true);
#if v1_3
        yield return __instance.animator.WaitForAnimationToEnd(__instance, "Summon_Start", false, true);
#else
        yield return __instance.animator.WaitForAnimationToEnd(__instance, "Summon_Start", false);
#endif
        AudioManager.Play("level_mermaid_summon_loop_start");
        yield return CupheadTime.WaitForSeconds(__instance, p.holdBeforeCreature);
        FlyingMermaidLevelMermaid.SummonPossibility summon = __instance.nextSummon();
        AudioManager.Play("level_mermaid_summon_loop");
        if (summon != FlyingMermaidLevelMermaid.SummonPossibility.Seahorse) {
            if (summon != FlyingMermaidLevelMermaid.SummonPossibility.Pufferfish) {
                if (summon == FlyingMermaidLevelMermaid.SummonPossibility.Turtle) {
                    __instance.SummonTurtle();
                }
            } else {
                AudioManager.Play("level_mermaid_merdusa_puffer_fish_bubble_up");
                __instance.StartCoroutine(new_summonPufferFish_cr(__instance));
            }
        } else {
            __instance.SummonSeahorse();
        }
        yield return CupheadTime.WaitForSeconds(__instance, p.holdAfterCreature);
        AudioManager.Stop("level_mermaid_summon_loop");
        AudioManager.Play("level_mermaid_summon_loop_end");
        __instance.animator.SetBool("Summon", false);
#if v1_3
        yield return __instance.animator.WaitForAnimationToEnd(__instance, "Summon_End", false, true);
#else
        yield return __instance.animator.WaitForAnimationToEnd(__instance, "Summon_End", false);
#endif

        yield return CupheadTime.WaitForSeconds(__instance, p.hesitateAfterAttack);
        __instance.state = FlyingMermaidLevelMermaid.State.Idle;
        yield break;
    }

    private static IEnumerator new_summonPufferFish_cr(FlyingMermaidLevelMermaid __instance) {
        LevelProperties.FlyingMermaid.Pufferfish p = __instance.properties.CurrentState.pufferfish;
        // ------------- new
        string rolledPattern = p.spawnString.GetRandom<string>();
        string[] rows = MermaidRows(mode0 => mode0.pufferfish.spawnString);
        int vanilla = Array.IndexOf(rows, rolledPattern);
        if (vanilla >= 0) {
            int pick = RngState.Index(RngSpots.MermaidPufferfishPattern, Mode, vanilla, rows.Length, false);
            rolledPattern = rows[pick];
        }
        string[] pattern = rolledPattern.Split(new char[]
        {
            ','
        });
        // ------------- end of new
        int i = UnityEngine.Random.Range(0, pattern.Length);
        float t = 0f;
        float waitTime = 0f;
        int spawnsUntilPinkPufferfish = p.pinkPufferSpawnRange.RandomInt();

        // ------------- new
        MinMax range = MermaidRange(mode0 => mode0.pufferfish.pinkPufferSpawnRange);
        int count = (int) range.max - (int) range.min + 1;
        int pick2 = RngState.Index(RngSpots.MermaidPufferfishParry, Mode, spawnsUntilPinkPufferfish - (int) range.min, count, false);
        spawnsUntilPinkPufferfish = (int) range.min + pick2;
        // ------------- end of new

        while (t < p.spawnDuration && !__instance.stopPufferfish) {
            if (pattern[i][0] == 'D') {
#if v1_0 || v1_1
                float.TryParse(pattern[i].Substring(1), out waitTime);
#else
                Parser.FloatTryParse(pattern[i].Substring(1), out waitTime);
#endif

            } else {
                if (waitTime > 0f) {
                    yield return CupheadTime.WaitForSeconds(__instance, waitTime);
                    t += waitTime;
                }
                string[] spawnLocations = pattern[i].Split(new char[]
                {
                    '-'
                });
                foreach (string s in spawnLocations) {
                    float x = 0f;
#if v1_0 || v1_1
                    float.TryParse(s, out x);
#else
                    Parser.FloatTryParse(s, out x);
#endif
                    spawnsUntilPinkPufferfish--;
                    FlyingMermaidLevelPufferfish prefab;
                    if (spawnsUntilPinkPufferfish == 0) {
                        spawnsUntilPinkPufferfish = p.pinkPufferSpawnRange.RandomInt();
                        prefab = __instance.pinkPufferfishPrefab;
                    } else {
                        prefab = __instance.pufferfishPrefabs[UnityEngine.Random.Range(0, __instance.pufferfishPrefabs.Length)];
                    }
                    __instance.StartCoroutine(__instance.summon_pufferfish_cr(prefab, x));
                }
                waitTime = p.delay;
            }
            i = (i + 1) % pattern.Length;
        }
        yield break;
    }

    //// The pufferfish re-rolls its spawn row and its parry spacing on every summon attack.
    //[HarmonyPatch(typeof(FlyingMermaidLevelMermaid), "summonPufferfish_cr", MethodType.Enumerator)]
    //[HarmonyILManipulator]
    //public static void PufferfishManipulator(ILContext il) {
    //    ILCursor cursor = new(il);
    //    if (cursor.TryGotoNext(MoveType.After,
    //            i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Pufferfish::spawnString") == true,
    //            i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("GetRandom") == true)) {
    //        cursor.EmitDelegate<Func<string, string>>(rolled => {
    //            string[] rows = MermaidRows(mode0 => mode0.pufferfish.spawnString);
    //            int vanilla = Array.IndexOf(rows, rolled);
    //            if (vanilla < 0) {
    //                return rolled;
    //            }
    //            int pick = RngState.Index(RngSpots.MermaidPufferfishPattern, Mode, vanilla, rows.Length, false);
    //            return rows[pick];
    //        });
    //    }

    //    cursor.Index = 0;
    //    while (cursor.TryGotoNext(MoveType.After,
    //               i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Pufferfish::pinkPufferSpawnRange") == true,
    //               i => i.OpCode == OpCodes.Callvirt && i.Operand?.ToString().Contains("RandomInt") == true)) {
    //        cursor.EmitDelegate<Func<int, int>>(rolled => {
    //            MinMax range = MermaidRange(mode0 => mode0.pufferfish.pinkPufferSpawnRange);
    //            int count = (int)range.max - (int)range.min + 1;
    //            int pick = RngState.Index(RngSpots.MermaidPufferfishParry, Mode, rolled - (int)range.min, count, false);
    //            return (int)range.min + pick;
    //        });
    //        cursor.Index++; // avoid infinite loops
    //    }
    //}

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
