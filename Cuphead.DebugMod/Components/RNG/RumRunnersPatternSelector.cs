#if v1_3
using System;
using System.Collections;
using System.Globalization;
using BepInEx.CupheadDebugMod.Rng;
using UnityEngine;
using HarmonyLib;

namespace BepInEx.CupheadDebugMod.Components.RNG;

// All values come from RngState, which passes vanilla results through untouched and only
// resolves configured spots (see Rng/RngSpots.cs for the catalog).
[HarmonyPatch]
internal class RumRunnersPatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // OnIntroEnd is the non-iterator entry point. Skip it and start wholesale replacements
    // for introExit and run_cr so no iterator IL surgery or reflection is needed.
    [HarmonyPatch(typeof(RumRunnersLevelSpider), "OnIntroEnd")]
    [HarmonyPrefix]
    private static bool SpiderIntroPrefix(RumRunnersLevelSpider __instance) {
        __instance.policeman.SetProperties(__instance.properties.CurrentState.spider, __instance);
        Level.Current.OnLevelStartEvent -= __instance.OnIntroEnd;
        __instance.StartCoroutine(new_introExit_cr(__instance));
        return false;
    }

    private static IEnumerator new_introExit_cr(RumRunnersLevelSpider __instance) {
        yield return CupheadTime.WaitForSeconds(__instance, 0.2f);
        __instance.animator.SetTrigger("IntroExit");
        yield return __instance.animator.WaitForAnimationToEnd(__instance, "IntroExit", false, true);
        __instance.StartCoroutine(new_run_cr(__instance));
        yield break;
    }

    private static IEnumerator new_run_cr(RumRunnersLevelSpider __instance) {
        if (__instance == null) {
            yield break;
        }
        LevelProperties.RumRunners.Spider p = __instance.properties.CurrentState.spider;
        Transform[] spawnPoints = __instance.spawnPoints;
        AnimationClip runClip = __instance.runClip;
        Collider2D collider = __instance.collider;
        RumRunnersLevelPoliceman policeman = __instance.policeman;
        float scaleX = __instance.scaleX;
        bool hasSummoned = false;
        bool spawnedCop = false;
        __instance.moving = false;

        // Keep every vanilla constructor roll in the same order. The controllable cycles
        // are then walked locally from those vanilla cursors, avoiding private field writes.
        PatternString copPositionString = new PatternString(p.copPositionString, true, true);
        PatternString copBulletTypeString = new PatternString(p.copBulletTypeString, true, true);
        string[] positionEntries = FlattenRows(p.spiderPositionString);
        PatternString spiderPositionPattern = new PatternString(p.spiderPositionString, true, true);
        int positionCursor = ResolveCycleStart(RngSpots.RumSpiderPosition, p.spiderPositionString,
            spiderPositionPattern, positionEntries, 2);
        string[] actionEntries = FlattenRows(p.spiderActionString);
        PatternString spiderActionPattern = new PatternString(p.spiderActionString, true, true);
        int actionCursor = ResolveCycleStart(RngSpots.RumSpiderAction, p.spiderActionString,
            spiderActionPattern, actionEntries, 1);
        string[] actionPositionEntries = FlattenRows(new[] { p.spiderActionPositionString });
        PatternString spiderActionPositionPattern = new PatternString(p.spiderActionPositionString, true);
        int actionPositionCursor = ResolveCycleStart(RngSpots.RumSpiderActionPosition,
            new[] { p.spiderActionPositionString }, spiderActionPositionPattern, actionPositionEntries, 2);

        YieldInstruction wait = new WaitForFixedUpdate();
        float copSpawnPos = p.copSpawnSpiderDist;
        __instance.copSpawnPos = copSpawnPos;
        bool isInitial = true;
        for (;;) {
            char summonChar;
            if (isInitial) {
                bool vanillaMine = !Rand.Bool();
                int firstAction = RngState.Index(RngSpots.RumSpiderFirstAction, Mode,
                    vanillaMine ? 1 : 0, 2, false);
                summonChar = firstAction == 0 ? 'N' : 'M';
                spawnedCop = true;
            } else {
                yield return CupheadTime.WaitForSeconds(__instance, p.spiderEnterDelay);
                actionCursor = NextIndex(actionCursor, actionEntries.Length);
                summonChar = actionEntries[actionCursor][0];
            }

            positionCursor = NextIndex(positionCursor, positionEntries.Length);
            int spawnPointIndex;
            int.TryParse(positionEntries[positionCursor], NumberStyles.Integer, CultureInfo.InvariantCulture, out spawnPointIndex);
            float dir = __instance.goingLeft ? -1f : 1f;
            float popOutX = -640f * dir;
            actionPositionCursor = NextIndex(actionPositionCursor, actionPositionEntries.Length);
            float actionPosition;
            float.TryParse(actionPositionEntries[actionPositionCursor], NumberStyles.Float,
                CultureInfo.InvariantCulture, out actionPosition);
            float summonPos = Mathf.Lerp(popOutX, -popOutX, actionPosition);

            int summonType;
            if (summonChar == 'B') {
                summonPos = Mathf.Lerp(popOutX, -popOutX, 0.05f);
                summonType = 2; // Caterpillar
                if (spawnPointIndex == 2) {
                    // Vanilla Caterpillar cannot use the Top lane and rerolls to Middle or Bottom.
                    spawnPointIndex = Rand.Bool() ? 0 : 1;
                }
            } else if (summonChar == 'G') {
                summonType = 0; // Grubs
            } else if (summonChar == 'M') {
                summonType = 1; // Mine
            } else {
                summonType = 3; // None
                hasSummoned = true;
            }
            __instance.summonType = (RumRunnersLevelSpider.SummonType)summonType;

            if (!isInitial) {
                __instance.transform.position = new Vector3(((float)Level.Current.Right + 350f) * -dir,
                    spawnPoints[spawnPointIndex].position.y);
            }
            if (isInitial && summonType == 1) {
                hasSummoned = false;
                summonPos = Mathf.Lerp(popOutX, -popOutX, 0.75f);
            }

            float timeToSummon = Mathf.Abs(__instance.transform.position.x - summonPos) / p.spiderSpeed;
            float animatorStartTime = 1f - timeToSummon / runClip.length;
            int copPos = copPositionString.PopInt();
            Vector3 nextCopPosition = new Vector3(spawnPoints[copPos].position.x * dir,
                spawnPoints[copPos].position.y);
            __instance.nextCopPosition = nextCopPosition;
            __instance.transform.SetScale(new float?(scaleX * dir), null, null);
            if (!isInitial) {
                string stateName = "Run";
                if (summonType == 0) {
                    stateName = "GrubSummonEnter";
                } else if (summonType == 2) {
                    stateName = "RunCaterpillar";
                }
                __instance.animator.Play(stateName, 0, animatorStartTime);
            }
            bool isPink = copBulletTypeString.PopLetter() == 'P';
            __instance.moving = true;
            if (summonType == 0) {
                __instance.SFX_RUMRUN_Spider_GrubSummon_PhoneTinyVoice();
            }

            while ((__instance.goingLeft && __instance.transform.position.x > popOutX) ||
                   (!__instance.goingLeft && __instance.transform.position.x < popOutX)) {
                __instance.transform.position += Vector3.right * p.spiderSpeed * CupheadTime.FixedDelta * dir;
                __instance.transform.SetPosition(null, new float?(
                    RumRunnersLevel.GroundWalkingPosY(__instance.transform.position, collider, 0f, 200f)), null);
                yield return wait;
            }
            while (__instance.moving) {
                if (!hasSummoned && ((__instance.goingLeft && __instance.transform.position.x <= summonPos) ||
                    (!__instance.goingLeft && __instance.transform.position.x >= summonPos))) {
                    __instance.SummonSelection();
                    hasSummoned = true;
                }
                while (__instance.isSummoning) {
                    yield return null;
                }
                if ((!__instance.goingLeft && (float)Level.Current.Right + 350f > __instance.transform.position.x) ||
                    (__instance.goingLeft && (float)Level.Current.Left - 350f < __instance.transform.position.x)) {
                    float copSpawnDistanceRemaining = copSpawnPos - dir * __instance.transform.position.x;
                    if (!spawnedCop && copSpawnDistanceRemaining < 0f) {
                        policeman.CopAppear(nextCopPosition, isPink, __instance.goingLeft);
                        spawnedCop = true;
                        __instance.nextCopPosition = Vector3.up * 5000f;
                    }
                    __instance.transform.position += Vector3.right * p.spiderSpeed * CupheadTime.FixedDelta * dir;
                    __instance.transform.SetPosition(null, new float?(
                        RumRunnersLevel.GroundWalkingPosY(__instance.transform.position, collider, 0f, 200f)), null);
                    yield return wait;
                } else {
                    __instance.moving = false;
                }
            }
            hasSummoned = false;
            spawnedCop = false;
            __instance.goingLeft = !__instance.goingLeft;
            isInitial = false;
            yield return wait;
        }
    }

    private static string[] FlattenRows(string[] rows) {
        int total = 0;
        foreach (string row in rows) {
            total += row.Split(new[] { ',' }).Length;
        }
        string[] entries = new string[total];
        int index = 0;
        foreach (string row in rows) {
            foreach (string entry in row.Split(new[] { ',' })) {
                entries[index++] = entry.Trim();
            }
        }
        return entries;
    }

    private static int ResolveCycleStart(string spotId, string[] rows, PatternString vanillaPattern,
        string[] entries, int popCount) {
        if (entries.Length == 0) {
            return 0;
        }
        int vanillaCursor = PatternCursor(vanillaPattern, rows);
        int vanillaTarget = NextIndex(vanillaCursor, entries.Length, popCount);
        int selected = RngState.Index(spotId, Mode, vanillaTarget, entries.Length, false);
        return PreviousIndex(selected, entries.Length, popCount);
    }

    private static int PatternCursor(PatternString pattern, string[] rows) {
        int flat = 0;
        int main = pattern.GetMainStringIndex();
        for (int i = 0; i < main; i++) {
            flat += rows[i].Split(new[] { ',' }).Length;
        }
        return flat + pattern.GetSubStringIndex();
    }

    private static int NextIndex(int index, int count, int amount = 1) {
        return (index + amount) % count;
    }

    private static int PreviousIndex(int index, int count, int amount = 1) {
        return (index - amount + count) % count;
    }

    private static int FindLaneEntry(string[] entries, int lane) {
        if (lane < 0) {
            return -1;
        }
        for (int i = 0; i < entries.Length; i++) {
            int parsed;
            if (int.TryParse(entries[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed == lane) {
                return i;
            }
        }
        return -1;
    }

    private static void SetPatternCursor(PatternString pattern, string[] rows, int flat) {
        int running = 0;
        for (int main = 0; main < rows.Length; main++) {
            int count = rows[main].Split(new[] { ',' }).Length;
            if (flat < running + count) {
                pattern.SetMainStringIndex(main);
                pattern.SetSubStringIndex(flat - running);
                pattern.subPatternString = rows[main].Split(new[] { ',' });
                return;
            }
            running += count;
        }
    }

    // Mine waves always begin at entry zero of the selected row; the vanilla sub-index
    // roll is discarded by mine_cr. Only the row is therefore configurable.
    [HarmonyPatch(typeof(RumRunnersLevelSpider), nameof(RumRunnersLevelSpider.LevelInit))]
    [HarmonyPostfix]
    private static void MinePlacementManipulator(RumRunnersLevelSpider __instance) {
        string[] rows = __instance.properties.CurrentState.mine.minePlacementString;
        int selected = RngState.Index(RngSpots.RumMinePlacement, Mode, -1, rows.Length, false);
        if (selected >= 0) {
            __instance.mineMainIndex = selected;
            __instance.mineIndex = 0;
        }
    }

    // The anteater's snout position picks one of three lanes; its action is a row pick
    // (the action string always reads from its first entry).
    [HarmonyPatch(typeof(RumRunnersLevelAnteater), nameof(RumRunnersLevelAnteater.LevelInit))]
    [HarmonyPostfix]
    private static void SnoutManipulator(RumRunnersLevelAnteater __instance) {
        string[] positionRows = __instance.properties.CurrentState.anteaterSnout.snoutPosString;
        PatternString position = __instance.snoutPositionPattern;
        if (position != null) {
            string[] entries = FlattenRows(positionRows);
            int lane = RngState.Index(RngSpots.RumSnoutPosition, Mode, -1, 3, false);
            int target = FindLaneEntry(entries, lane);
            if (target >= 0 && entries.Length > 0) {
                SetPatternCursor(position, positionRows, PreviousIndex(target, entries.Length));
            }
        }

        string[] rows = __instance.properties.CurrentState.anteaterSnout.snoutActionArray;
        PatternString attack = __instance.snoutAttackPattern;
        if (rows.Length > 0 && attack != null) {
            int pick = RngState.Index(RngSpots.RumSnoutAction, Mode,
                attack.GetMainStringIndex(), rows.Length, false);
            attack.SetMainStringIndex(pick);
            attack.SetSubStringIndex(0);
            attack.subPatternString = rows[pick].Split(new[] { ',' });
        }
    }
}
#endif
