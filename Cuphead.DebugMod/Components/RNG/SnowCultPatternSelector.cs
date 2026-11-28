#if v1_3
using System;
using System.Collections;
using System.Reflection;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using UnityEngine;
using MonoMod.Cil;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace BepInEx.CupheadDebugMod.Components.RNG;

// All values come from RngState, which passes vanilla results through untouched and only
// resolves configured spots (see Rng/RngSpots.cs for the catalog).
[HarmonyPatch]
internal class SnowCultPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // Phase 1 walks one fixed attack cycle from a rolled start; the fight always opens on
    // a Cones entry, which is why the catalog grays out every other row.
    [HarmonyPatch(typeof(SnowCultLevelWizard), nameof(SnowCultLevelWizard.LevelInit))]
    [HarmonyPostfix]
    public static void SnowCultPhaseOnePatternManipulator(SnowCultLevelWizard __instance) {
        LevelProperties.SnowCult.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.SnowPhase1Pattern, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // The first cone shot aims at one flattened entry of the location cycle; later shots
    // follow the cycle in order. The PatternString pops advance before reading, so the
    // pin lands on the entry just before the chosen one.
    [HarmonyPatch(typeof(SnowCultLevelWizard), nameof(SnowCultLevelWizard.LevelInit))]
    [HarmonyPostfix]
    public static void SnowCultPhaseOneStartPositionManipulator(SnowCultLevelWizard __instance) {
        PatternString locations = __instance.attackLocationString;
        if (locations == null) {
            return;
        }
        int flat = RngState.Index(RngSpots.SnowPhase1Position, Mode, -1, FlattenedLength(locations), true);
        if (flat >= 0) {
            ApplyFlattened(locations, flat);
        }
    }

    private static int FlattenedLength(PatternString locations) {
        int total = 0;
        foreach (string row in locations.mainPatternString) {
            total += row.Split(new[] { ',' }).Length;
        }
        return total;
    }

    private static void ApplyFlattened(PatternString locations, int flat) {
        int running = 0;
        for (int main = 0; main < locations.mainPatternString.Length; main++) {
            int count = locations.mainPatternString[main].Split(new[] { ',' }).Length;
            if (flat < running + count) {
                locations.mainIndex = main;
                locations.subIndex = flat - running;
                locations.subPatternString = locations.mainPatternString[main].Split(new[] { ',' });
                return;
            }
            running += count;
        }
    }

    // The yeti walks one fixed S/J/L/P cycle from a rolled start. The game's own intro
    // and pattern coroutines are replaced wholesale so the single roll can be resolved
    // without iterator IL surgery.
    [HarmonyPatch(typeof(SnowCultLevelYeti), nameof(SnowCultLevelYeti.StartYeti))]
    [HarmonyPrefix]
    public static bool SnowCultPhaseTwoPatternManipulator(SnowCultLevelYeti __instance) {
        __instance.StartCoroutine(new_intro_cr(__instance));
        if (Level.Current.mode != Level.Mode.Easy) {
            __instance.StartCoroutine(__instance.bats_attack_cr());
        }
        return false;
    }

    private static IEnumerator new_intro_cr(SnowCultLevelYeti __instance) {
        __instance.state = SnowCultLevelYeti.States.Intro;
        __instance.introRibcageClosed = false;
        __instance.transform.position = Vector3.zero;
        __instance.transform.position = __instance.yetiSpawnPoint.position;
        __instance.transform.position += Vector3.up * 300f;
        float t = 0f;
        __instance.sprite = __instance.GetComponent<SpriteRenderer>();
        __instance.animator.Play("Intro", 0, 0f);
        YieldInstruction wait = new WaitForFixedUpdate();
        while (__instance.animator.GetCurrentAnimatorStateInfo(0).fullPathHash == Animator.StringToHash(__instance.animator.GetLayerName(0) + ".Intro")) {
            if (t < 0.34f) {
                __instance.transform.position = new Vector3(__instance.transform.position.x, EaseUtils.EaseOutBack(__instance.yetiSpawnPoint.position.y + 300f, __instance.yetiSpawnPoint.position.y, t * 3f));
                t += CupheadTime.FixedDelta;
            }
            __instance.introShadow.transform.position = new Vector3(__instance.transform.position.x, -25f);
            yield return wait;
        }
        __instance.SetState(SnowCultLevelYeti.States.Idle);
        __instance.StartCoroutine(new_do_patterns_cr(__instance));
        yield return null;
        yield break;
    }

    private static IEnumerator new_do_patterns_cr(SnowCultLevelYeti __instance) {
        LevelProperties.SnowCult.Yeti p = __instance.properties.CurrentState.yeti;
        __instance.patternString = p.yetiPatternString.Split(new char[] { ',' });
        __instance.patternStringIndex = RngState.Index(
            RngSpots.SnowPhase2Pattern, Mode,
            UnityEngine.Random.Range(0, __instance.patternString.Length),
            __instance.patternString.Length, false);
        while (!__instance.forceOutroToStart) {
            string text = __instance.patternString[__instance.patternStringIndex];
            if (text == null) {
                goto IL_144;
            }
            if (!(text == "S")) {
                if (!(text == "J")) {
                    if (!(text == "L")) {
                        if (!(text == "P")) {
                            goto IL_144;
                        }
                        __instance.StartIcePillar();
                    } else {
                        __instance.Snowball();
                    }
                } else {
                    __instance.StartCoroutine(__instance.start_jump_cr());
                }
            } else {
                __instance.StartCoroutine(__instance.start_dash_cr());
            }
            IL_154:
            while (__instance.state != SnowCultLevelYeti.States.Idle) {
                yield return null;
            }
            __instance.patternStringIndex = (__instance.patternStringIndex + 1) % __instance.patternString.Length;
            yield return null;
            continue;
            IL_144:
            __instance.Snowball();
            goto IL_154;
        }
        yield break;
    }

    // Jack Frost walks one fixed attack cycle from a rolled start. Its first Switch
    // attack is consumed by StartSwitch's intro skip, so every cycle row remains selectable.
    [HarmonyPatch(typeof(SnowCultLevel), nameof(SnowCultLevel.OnStateChanged))]
    [HarmonyPostfix]
    public static void SnowCultPhaseThreePatternManipulator(SnowCultLevel __instance) {
        if (__instance.properties.CurrentState.stateName != LevelProperties.SnowCult.States.JackFrost) {
            return;
        }
        LevelProperties.SnowCult.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.SnowPhase3Pattern, Mode, state.patternIndex, state.patterns.Length, true);
    }
}
#endif
