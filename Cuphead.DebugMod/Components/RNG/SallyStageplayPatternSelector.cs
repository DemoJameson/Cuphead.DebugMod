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
internal class SallyStageplayPatternSelector {

    private static Level.Mode Mode => Level.ScoringData.difficulty;
    private static SallyStagePlayLevelAngel currentAngel;

    // Act 1's attack cycle is decided once per fight when the level's State objects are
    // constructed, and NextPattern only walks an index forward from there - so the start
    // is pinned up-front (preIncrement).
    [HarmonyPatch(typeof(SallyStagePlayLevel), nameof(SallyStagePlayLevel.PartialInit))]
    [HarmonyPostfix]
    private static void PhaseOnePatternManipulator(SallyStagePlayLevel __instance) {
        LevelProperties.SallyStagePlay.State[] states = (LevelProperties.SallyStagePlay.State[])RngSpots.FindField(
            typeof(LevelProperties.SallyStagePlay), "states").GetValue(__instance.properties);
        if (states == null || states.Length < 1 || states[0].patterns.Length < 2) {
            return;
        }
        states[0].patternIndex = RngState.Index(
            RngSpots.SallyMainPattern, Mode, states[0].patternIndex, states[0].patterns.Length, true);
    }

    // The act-1 loop keeps running after CurrentState switches to House and advances the
    // House index during the transition. Reapply the phase-2 start when OnPhase2 stops
    // that loop, before the phase-2 pattern loop restarts.
    [HarmonyPatch(typeof(SallyStagePlayLevelSally), nameof(SallyStagePlayLevelSally.OnPhase2))]
    [HarmonyPostfix]
    private static void PhaseTwoPatternManipulator(SallyStagePlayLevelSally __instance) {
        LevelProperties.SallyStagePlay.State state = __instance.properties.CurrentState;
        if (state.stateName != LevelProperties.SallyStagePlay.States.House || state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.SallyPhase2Pattern, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // Sally's three cycles are rolled once per fight in LevelInit. Jump type and jump
    // count advance before their first actual use, while teleport offset is read directly
    // and advances afterward.
    [HarmonyPatch(typeof(SallyStagePlayLevelSally), nameof(SallyStagePlayLevelSally.LevelInit))]
    [HarmonyPostfix]
    private static void SallyCycleManipulator(SallyStagePlayLevelSally __instance, LevelProperties.SallyStagePlay properties) {
        __instance.jumpTypeIndex = RngState.Index(
            RngSpots.SallyJumpType, Mode, __instance.jumpTypeIndex,
            properties.CurrentState.jump.JumpAttackString.Split(new[] { ',' }).Length, true);
        __instance.jumpCountIndex = RngState.Index(
            RngSpots.SallyJumpCount, Mode, __instance.jumpCountIndex,
            properties.CurrentState.jump.JumpAttackCountString.Split(new[] { ',' }).Length, true);
        __instance.teleportOffsetIndex = RngState.Index(
            RngSpots.SallyTeleportOffset, Mode, __instance.teleportOffsetIndex,
            properties.CurrentState.teleport.appearOffsetString.Split(new[] { ',' }).Length, false);
    }

    // Phase 3 chooses an attack row and a raw index, then advances to the next Meteor.
    // Redirect main_cr to a wholesale replacement so the row and start can be resolved
    // independently while preserving both vanilla rolls and the first-Meteor skip.
    [HarmonyPatch(typeof(SallyStagePlayLevelAngel), nameof(SallyStagePlayLevelAngel.LevelInit))]
    [HarmonyPostfix]
    private static void RememberAngel(SallyStagePlayLevelAngel __instance) {
        currentAngel = __instance;
    }

    [HarmonyPatch(typeof(SallyStagePlayLevelAngel), "intro_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void AngelMainCallManipulator(ILContext il) {
        ILCursor cursor = new(il);
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("main_cr") == true)) {
            cursor.EmitDelegate<Func<IEnumerator, IEnumerator>>(original =>
                currentAngel == null ? original : new_main_cr(currentAngel));
            cursor.Index++;
        }
    }

    private static IEnumerator new_main_cr(SallyStagePlayLevelAngel __instance) {
        if (__instance == null) {
            yield break;
        }
        LevelProperties.SallyStagePlay.General p = __instance.properties.CurrentState.general;
        int vanillaRow = UnityEngine.Random.Range(0, p.attackString.Length);
        string[] main = p.attackString[vanillaRow].Split(new[] { ',' });
        int vanillaStart = UnityEngine.Random.Range(0, main.Length);

        int selectedRow = RngState.Index(
            RngSpots.SallyAngelPattern, Mode, vanillaRow, p.attackString.Length, false);
        if (selectedRow != vanillaRow) {
            main = p.attackString[selectedRow].Split(new[] { ',' });
        }
        int mainIndex = RngState.Index(
            RngSpots.SallyAngelStart, Mode, vanillaStart % main.Length, main.Length, false);

        __instance.nextAttack = mainIndex;
        while (main[mainIndex] != "M") {
            mainIndex = (mainIndex + 1) % main.Length;
            yield return null;
        }
        for (;;) {
            while (__instance.state != SallyStagePlayLevelAngel.State.Idle) {
                yield return null;
            }
            __instance.animator.SetBool("OnPh3Attack", true);
            __instance.StartCoroutine(__instance.sign_slide_cr());
            yield return __instance.animator.WaitForAnimationToStart(__instance, "Phase3_Attack_Start", false);
            string text = main[mainIndex];
            if (text != null) {
                if (text == "L") {
                    __instance.StartCoroutine(__instance.lightning_cr());
                } else if (text == "M") {
                    __instance.StartCoroutine(__instance.meteor_cr());
                } else if (text == "T") {
                    __instance.StartCoroutine(__instance.tidal_wave_cr());
                }
            }
            mainIndex = (mainIndex + 1) % main.Length;
            __instance.GetNextAttack(main[mainIndex]);
            yield return null;
        }
    }
}
