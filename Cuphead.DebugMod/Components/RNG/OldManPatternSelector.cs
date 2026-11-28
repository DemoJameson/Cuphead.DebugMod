#if v1_3
using System;
using System.Collections;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using UnityEngine;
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

    // LevelInit starts both platform coroutines while CurrentState is still phase 1.
    // Redirect their calls to wholesale replacements so the removal row and the flattened
    // movement-cycle start are resolved directly without iterator hooks.
    [HarmonyPatch(typeof(OldManLevelPlatformManager), nameof(OldManLevelPlatformManager.LevelInit))]
    [HarmonyILManipulator]
    private static void PlatformCallManipulator(ILContext il) {
        var removalReplacement = AccessTools.Method(typeof(OldManPatternSelector), nameof(new_handle_remove_platforms_cr));
        var movementReplacement = AccessTools.Method(typeof(OldManPatternSelector), nameof(new_handle_platforms_cr));
        ILCursor cursor = new(il);
        while (cursor.TryGotoNext(i => i.OpCode == OpCodes.Call &&
                   (i.Operand?.ToString().Contains("handle_remove_platforms_cr") == true ||
                    i.Operand?.ToString().Contains("handle_platforms_cr") == true))) {
            cursor.Next.Operand = cursor.Next.Operand.ToString().Contains("handle_remove_platforms_cr")
                ? removalReplacement
                : movementReplacement;
            cursor.Index++;
        }
    }

    private static IEnumerator new_handle_remove_platforms_cr(OldManLevelPlatformManager __instance) {
        if (__instance == null) {
            yield break;
        }
        float bossHealthMax = __instance.properties.CurrentHealth;
        float bossHealthMin = bossHealthMax * __instance.properties.GetNextStateHealthTrigger();
        int currentCount = 0;
        string[] rows = __instance.properties.CurrentState.platforms.removeOrder;
        if (rows == null || rows.Length == 0) {
            yield break;
        }
        int vanillaRow = UnityEngine.Random.Range(0, rows.Length);
        int selectedRow = RngState.Index(RngSpots.OldManPlatformRemoval, Mode, vanillaRow, rows.Length, false);
        string[] removeOrder = rows[selectedRow].Split(new[] { ',' });
        string[] removeThreshold = __instance.properties.CurrentState.platforms.removeThreshold.Split(new[] { ',' });
        if (removeOrder.Length != removeThreshold.Length) {
            UnityEngine.Debug.Break();
        }
        if (removeOrder.Length == 0) {
            yield break;
        }
        for (int i = 0; i < removeOrder.Length; i++) {
            int platform = 0;
            float threshold = 0f;
            Parser.IntTryParse(removeOrder[i], out platform);
            Parser.FloatTryParse(removeThreshold[i], out threshold);
            __instance.removeOrderList.Add(platform);
            __instance.removeThresholdList.Add(threshold);
        }
        while (currentCount < __instance.removeThresholdList.Count) {
            float t = Mathf.InverseLerp(bossHealthMax, bossHealthMin, __instance.properties.CurrentHealth);
            if (t > __instance.removeThresholdList[currentCount]) {
                __instance.RemovePlatform(__instance.removeOrderList[currentCount]);
                currentCount++;
            }
            yield return null;
        }
    }

    private static IEnumerator new_handle_platforms_cr(OldManLevelPlatformManager __instance) {
        if (__instance == null) {
            yield break;
        }
        yield return CupheadTime.WaitForSeconds(__instance, 3f);
        LevelProperties.OldMan.Platforms p = __instance.properties.CurrentState.platforms;
        if (p.moveOrder == null || p.moveOrder.Length == 0) {
            yield break;
        }
        int vanillaMainIndex = UnityEngine.Random.Range(0, p.moveOrder.Length);
        string[] startingRow = p.moveOrder[vanillaMainIndex].Split(new[] { ',' });
        int vanillaOrderIndex = UnityEngine.Random.Range(0, startingRow.Length);
        int vanillaFlatIndex = MovementFlatIndex(p.moveOrder, vanillaMainIndex, vanillaOrderIndex);
        int selectedFlatIndex = RngState.Index(
            RngSpots.OldManPlatformMovement, Mode, vanillaFlatIndex, MovementEntryCount(p.moveOrder), false);
        int orderMainIndex;
        int orderIndex;
        MovementRowIndex(p.moveOrder, selectedFlatIndex, out orderMainIndex, out orderIndex);
        bool skipPlatform = false;
        bool stoppedMoving = false;
        while (!stoppedMoving) {
            if (!__instance.inPhaseOne) {
                stoppedMoving = true;
                yield return null;
            }
            skipPlatform = false;
            string[] orderString = p.moveOrder[orderMainIndex].Split(new[] { ',' });
            string[] spawnOrder = orderString[orderIndex].Split(new[] { '-' });
            foreach (string s in spawnOrder) {
                int num = 0;
                Parser.IntTryParse(s, out num);
                if (__instance.allPlatforms[num].isMoving) {
                    skipPlatform = true;
                } else {
                    __instance.StartCoroutine(__instance.move_platform_cr(__instance.allPlatforms[num]));
                }
            }
            if (!skipPlatform) {
                float vanillaDelay = p.delayRange.RandomFloat();
                float delay = RngState.Float(RngSpots.OldManPlatformMovementDelay, Mode, vanillaDelay);
                yield return CupheadTime.WaitForSeconds(__instance, delay);
            }
            if (orderIndex < orderString.Length - 1) {
                orderIndex++;
            } else {
                orderMainIndex = (orderMainIndex + 1) % p.moveOrder.Length;
                orderIndex = 0;
            }
            yield return null;
        }
        __instance.StartCoroutine(__instance.end_phase_cr());
    }

    private static int MovementEntryCount(string[] rows) {
        int count = 0;
        foreach (string row in rows) {
            count += row.Split(new[] { ',' }).Length;
        }
        return count;
    }

    private static int MovementFlatIndex(string[] rows, int rowIndex, int entryIndex) {
        int flatIndex = entryIndex;
        for (int i = 0; i < rowIndex; i++) {
            flatIndex += rows[i].Split(new[] { ',' }).Length;
        }
        return flatIndex;
    }

    private static void MovementRowIndex(string[] rows, int flatIndex, out int rowIndex, out int entryIndex) {
        int remaining = flatIndex;
        for (rowIndex = 0; rowIndex < rows.Length; rowIndex++) {
            int length = rows[rowIndex].Split(new[] { ',' }).Length;
            if (remaining < length) {
                entryIndex = remaining;
                return;
            }
            remaining -= length;
        }
        rowIndex = 0;
        entryIndex = 0;
    }

    // StartPhase2 and bounce_ball_cr exist only in the 1.3 DLC disassembly. Replace both
    // wholesale: the setup is identical, and the ball coroutine can resolve its side and
    // both PatternString starts directly without iterator IL hooks.
    [HarmonyPatch(typeof(OldManLevelSockPuppetHandler), nameof(OldManLevelSockPuppetHandler.StartPhase2))]
    [HarmonyPrefix]
    public static bool StartPhase2Manipulator(OldManLevelSockPuppetHandler __instance) {
        __instance.dwarvesObject.gameObject.SetActive(true);
        __instance.sockPuppetLeft.gameObject.SetActive(true);
        __instance.sockPuppetRight.gameObject.SetActive(true);
        __instance.damageDealer = DamageDealer.NewEnemy();
        __instance.sockPuppetRight.GetComponent<CollisionChild>().OnPlayerCollision += __instance.OnCollisionPlayer;
        __instance.sockPuppetLeft.GetComponent<CollisionChild>().OnPlayerCollision += __instance.OnCollisionPlayer;
        __instance.sockPuppetRight.GetComponent<DamageReceiver>().OnDamageTaken += __instance.OnDamageTaken;
        __instance.sockPuppetLeft.GetComponent<DamageReceiver>().OnDamageTaken += __instance.OnDamageTaken;
        __instance.StartCoroutine(new_bounce_ball_cr(__instance));
        __instance.StartCoroutine(__instance.dwarves_arc_cr());
        ((LevelPlayerController)PlayerManager.GetPlayer(PlayerId.PlayerOne)).motor.OnHitEvent += __instance.TriggerLaugh;
        if (PlayerManager.Multiplayer) {
            ((LevelPlayerController)PlayerManager.GetPlayer(PlayerId.PlayerTwo)).motor.OnHitEvent += __instance.TriggerLaugh;
        }
        return false;
    }

    private static IEnumerator new_bounce_ball_cr(OldManLevelSockPuppetHandler __instance) {
        LevelProperties.OldMan.Hands p = __instance.properties.CurrentState.hands;
        PatternString leftHandPosString = new PatternString(p.leftHandPosString, true, true);
        PatternString rightHandPosString = new PatternString(p.rightHandPosString, true, true);
        PinFlattened(leftHandPosString, RngSpots.OldManPuppetLeft);
        PinFlattened(rightHandPosString, RngSpots.OldManPuppetRight);

        yield return CupheadTime.WaitForSeconds(__instance, 0.3f);
        bool vanillaFromLeft = Rand.Bool();
        __instance.fromLeft = RngState.Index(RngSpots.OldManPuppetBallSide, Mode,
            vanillaFromLeft ? 0 : 1, 2, false) == 0;
        if (__instance.fromLeft) {
            __instance.sockPuppetLeft.AnIEvent_HoldingBall();
        } else {
            __instance.sockPuppetRight.AnIEvent_HoldingBall();
        }
        __instance.sockPuppetLeft.MoveToPos(__instance.KDpuppetYPositions[__instance.leftHandPos].position.y, 1f);
        __instance.StartCoroutine(__instance.move_level_borders_time_cr(1060, Level.Current.Right, 0.5f));
        yield return CupheadTime.WaitForSeconds(__instance, 0.45f);
        __instance.animator.Play("Ph2_Enter");
        yield return __instance.animator.WaitForAnimationToStart(__instance, "LookUpLeftAndBack", false);
        yield return CupheadTime.WaitForSeconds(__instance, 0.3f);
        __instance.sockPuppetRight.MoveToPos(__instance.DpuppetYPositions[__instance.rightHandPos].position.y, 1f);
        __instance.StartCoroutine(__instance.move_level_borders_time_cr(-Level.Current.Left, 152, 0.5f));
        yield return CupheadTime.WaitForSeconds(__instance, 0.7f);
        __instance.animator.Play("LookUpRightAndBack");
        yield return null;
        __instance.animator.SetTrigger("EndIntroLook");
        bool first = true;
        __instance.StartCoroutine(__instance.animate_face_cr());
        for (;;) {
            if (!first) {
                __instance.rightHandPosOld = __instance.rightHandPos;
                __instance.leftHandPosOld = __instance.leftHandPos;
                __instance.rightHandPos = rightHandPosString.PopInt();
                __instance.leftHandPos = leftHandPosString.PopInt();
                __instance.sockPuppetLeft.MoveToPos(__instance.KDpuppetYPositions[__instance.leftHandPos].position.y,
                    Mathf.Abs(__instance.leftHandPosOld - __instance.leftHandPos));
                __instance.sockPuppetRight.MoveToPos(__instance.DpuppetYPositions[__instance.rightHandPos].position.y,
                    Mathf.Abs(__instance.rightHandPosOld - __instance.rightHandPos));
            }
            first = false;
            __instance.sockPuppetRight.animator.SetBool("CanTaunt", __instance.fromLeft);
            __instance.sockPuppetLeft.animator.SetBool("CanTaunt", !__instance.fromLeft);
            while (!__instance.sockPuppetLeft.ready || !__instance.sockPuppetRight.ready) {
                yield return null;
            }
            __instance.sockPuppetRight.animator.SetBool("IsCatching", __instance.fromLeft);
            __instance.sockPuppetLeft.animator.SetBool("IsCatching", !__instance.fromLeft);
            yield return CupheadTime.WaitForSeconds(__instance, p.throwDelay);
            OldManLevelSockPuppet throwingPuppet = __instance.fromLeft
                ? __instance.sockPuppetLeft : __instance.sockPuppetRight;
            throwingPuppet.animator.SetTrigger("IsThrowing");
            __instance.sockPuppetRight.animator.SetBool("CanTaunt", false);
            __instance.sockPuppetLeft.animator.SetBool("CanTaunt", false);
            __instance.sockPuppetRight.StopTaunt();
            __instance.sockPuppetLeft.StopTaunt();
            yield return throwingPuppet.animator.WaitForAnimationToEnd(__instance, "Throw_Start", false, true);
            yield return CupheadTime.WaitForSeconds(__instance, p.throwWarningTime);
            throwingPuppet.animator.Play("Throw");
            yield return null;
            while (throwingPuppet.animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 0.9f) {
                yield return null;
            }
            Vector3 startPos = __instance.fromLeft
                ? __instance.sockPuppetLeft.throwPosition() : __instance.sockPuppetRight.throwPosition();
            Vector3 endPos = __instance.fromLeft
                ? __instance.sockPuppetRight.catchPosition() : __instance.sockPuppetLeft.catchPosition();
            Vector3 pos = new Vector3(__instance.mainPlatformCollider.transform.position.x
                + (__instance.leftHandPos - __instance.rightHandPos) * p.bouncePositionSpacing,
                __instance.mainPlatformCollider.bounds.max.y);
            __instance.puppetBall = __instance.puppetBallPrefab.Spawn<OldManLevelPuppetBall>();
            __instance.puppetBall.Init(startPos, pos, endPos, p);
            throwingPuppet.animator.Play("Throw_End");
            throwingPuppet.animator.Update(0f);
            throwingPuppet.AnIEvent_NotHoldingBall();
            while (!__instance.puppetBall.readyToCatch) {
                yield return null;
            }
            if (__instance.fromLeft) {
                __instance.sockPuppetRight.animator.Play("Catch");
                __instance.sockPuppetRight.animator.Update(0f);
                __instance.sockPuppetRight.animator.SetBool("IsCatching", false);
            } else {
                __instance.sockPuppetLeft.animator.Play("Catch");
                __instance.sockPuppetLeft.animator.Update(0f);
                __instance.sockPuppetLeft.animator.SetBool("IsCatching", false);
            }
            __instance.fromLeft = !__instance.fromLeft;
            yield return null;
        }
    }

    private static void PinFlattened(PatternString positions, string spotId) {
        int flat = RngState.Index(spotId, Mode, -1, FlattenedLength(positions), true);
        if (flat >= 0) {
            ApplyFlattened(positions, flat);
        }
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
