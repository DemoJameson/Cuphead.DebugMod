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
public class DicePalacePatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData != null
        ? Level.ScoringData.difficulty
        : Level.Current != null ? Level.Current.mode : Level.CurrentMode;
    private static DicePalaceFlyingMemoryLevelStuffedToy currentToy;

    // The three heart positions are rolled independently whenever the board resets.
    [HarmonyPatch(typeof(DicePalaceMainLevelGameInfo), "ChooseHearts")]
    [HarmonyPostfix]
    public static void HeartsManipulator() {
        int[] hearts = DicePalaceMainLevelGameInfo.HEART_INDEXES;
        hearts[0] = RngState.Index(RngSpots.DiceHeart1, Mode, hearts[0], 3, false);
        hearts[1] = 4 + RngState.Index(RngSpots.DiceHeart2, Mode, hearts[1] - 4, 3, false);
        hearts[2] = 8 + RngState.Index(RngSpots.DiceHeart3, Mode, hearts[2] - 8, 3, false);
    }

    // Mr. Wheezy's first spit count is rolled when the cigar initializes, then walked.
    [HarmonyPatch(typeof(DicePalaceCigarLevelCigar), nameof(DicePalaceCigarLevelCigar.LevelInit))]
    [HarmonyPostfix]
    public static void CigarAttackCountManipulator(DicePalaceCigarLevelCigar __instance) {
        int count = __instance.properties.CurrentState.spiralSmoke.attackCount.Split(new[] { ',' }).Length;
        __instance.spitAttackCountIndex = RngState.Index(
            RngSpots.DiceCigarSpit, Mode, __instance.spitAttackCountIndex, count, false);
    }

    // Chips rolls his starting chip attack row once, then walks the rows in order. The
    // coroutine differs by version only in animation-speed timing, parsing API and cycle
    // delay, so replace it wholesale with those small sections gated.
    [HarmonyPatch(typeof(DicePalaceChipsLevelChips), "StartAttacking")]
    [HarmonyPrefix]
    public static bool ChipsStartAttackingManipulator(DicePalaceChipsLevelChips __instance) {
        __instance.StartCoroutine(new_chipAttack_cr(__instance));
        return false;
    }

    private static IEnumerator new_chipAttack_cr(DicePalaceChipsLevelChips __instance) {
        LevelProperties.DicePalaceChips.Chips p = __instance.properties.CurrentState.chips;
        yield return CupheadTime.WaitForSeconds(__instance, p.initialAttackDelay);
        int vanillaIndex = UnityEngine.Random.Range(0, p.chipAttackString.Length);
        int mainStringIndex = RngState.Index(RngSpots.DiceChipsPattern, Mode,
            vanillaIndex, p.chipAttackString.Length, false);
        int dir = -1;
        int attackIndex = UnityEngine.Random.Range(0, __instance.maxAttacksPerCycle);
        for (;;) {
            string[] currentAttackChips = p.chipAttackString[mainStringIndex].Split(new[] { ',' });
            __instance.maxAttacksPerCycle = currentAttackChips.Length;
            for (int j = 0; j < __instance.chips.Length; j++) {
                float rotationSpeed = Rand.Bool() ? 5f : -5f;
                __instance.chips[j].rotationSpeed = rotationSpeed;
            }
            __instance.animator.SetBool("IsSpread", true);
            yield return __instance.animator.WaitForAnimationToStart(__instance, "Spread_Open", false);
            float startPos = __instance.chips[__instance.chips.Length - 1].chipTransform.position.y;
            float frameTime = 0f;
            float time = 1.5f;
            float t = 0f;
            int counter = 0;
            while (t < time) {
                float val = EaseUtils.Ease(EaseUtils.EaseType.linear, 0f, 1f, t / time);
#if v1_0 || v1_1
                frameTime += CupheadTime.Delta;
                t += CupheadTime.Delta;
#else
                frameTime += CupheadTime.Delta * __instance.animator.speed;
                t += CupheadTime.Delta * __instance.animator.speed;
#endif
                if (frameTime > 0.041666668f) {
                    frameTime -= 0.041666668f;
                    for (int k = __instance.chips.Length - 1; k >= 0; k--) {
                        float spacing = k != 0
                            ? __instance.chips[k].chipTransform.GetComponent<Renderer>().bounds.size.y / 1.7f
                            : __instance.chips[k].chipTransform.GetComponent<Renderer>().bounds.size.y / 5.5f;
                        float targetY = startPos + counter * spacing;
                        Vector3 position = __instance.chips[k].chipTransform.position;
                        position.y = Mathf.Lerp(position.y, targetY, val);
                        __instance.chips[k].chipTransform.position = position;
                        counter = (counter + 1) % __instance.chips.Length;
                        float wobble = Mathf.Sin(t / 0.7f);
                        __instance.chips[k].chipTransform.localRotation = Quaternion.Euler(
                            new Vector3(0f, 0f, wobble * __instance.chips[k].rotationSpeed));
                    }
                }
                yield return null;
            }

            __instance.currentlyFloating = true;
            foreach (DicePalaceChipsLevelChips.ChipPieces chipPieces in __instance.chips) {
                __instance.StartCoroutine(__instance.rotate_chips_cr(
                    chipPieces.chipTransform, chipPieces.rotationSpeed, 0.7f, t));
            }
            yield return null;
            for (int i = attackIndex; i < currentAttackChips.Length; i++) {
                string[] chipsInVolley = currentAttackChips[i].Split(new[] { '-' });
                __instance.SFX_DicePalaceChipsShoot();
                foreach (string chip in chipsInVolley) {
                    if (chip[0] == 'D') {
#if v1_0 || v1_1
                        float delay = float.Parse(chip.Substring(1));
#else
                        float delay = Parser.FloatParse(chip.Substring(1));
#endif
                        yield return CupheadTime.WaitForSeconds(__instance, delay);
                    } else {
#if v1_0 || v1_1
                        int chipIndex = int.Parse(chip) - 1;
#else
                        int chipIndex = Parser.IntParse(chip) - 1;
#endif
                        bool last = __instance.currentAttackCount >= __instance.maxAttacksPerCycle - 1;
                        __instance.StartCoroutine(__instance.moveChip_cr(
                            __instance.transform.GetChild(chipIndex).transform, dir, last));
                    }
                }
                __instance.currentAttackCount++;
                if (__instance.currentAttackCount >= __instance.maxAttacksPerCycle) {
                    __instance.currentAttackCount = 0;
                    attackIndex = UnityEngine.Random.Range(0, __instance.maxAttacksPerCycle);
                } else {
                    yield return CupheadTime.WaitForSeconds(__instance, p.chipAttackDelay);
                }
                attackIndex = 0;
            }

            while (__instance.chipInFlight) {
                yield return null;
            }
            yield return CupheadTime.WaitForSeconds(__instance, 1f);
            time = 0.3f;
            t = 0f;
            counter = 0;
            __instance.animator.SetBool("IsSpread", false);
            yield return __instance.animator.WaitForAnimationToStart(__instance, "Spread_Close", false);
            yield return CupheadTime.WaitForSeconds(__instance, 0.4f);
            __instance.currentlyFloating = false;
            while (t < time) {
                float val = EaseUtils.Ease(EaseUtils.EaseType.linear, 0f, 1f, t / time);
                for (int n = __instance.chips.Length - 1; n >= 0; n--) {
                    float offset = n != __instance.chips.Length - 1 ? 10f : 0f;
                    float targetY = __instance.chips[n].startPosition.y - counter * offset;
                    Vector3 position = __instance.chips[n].chipTransform.position;
                    position.y = Mathf.Lerp(position.y, targetY, val);
                    __instance.chips[n].chipTransform.position = position;
                    counter = (counter + 1) % __instance.chips.Length;
                }
                t += CupheadTime.Delta;
                yield return null;
            }
            dir *= -1;
            yield return null;
            mainStringIndex = (mainStringIndex + 1) % p.chipAttackString.Length;
#if v1_0 || v1_1
            yield return CupheadTime.WaitForSeconds(__instance, p.attackCycleDelay);
#else
            float cycleTime = 0f;
            while (cycleTime < p.attackCycleDelay) {
                cycleTime += CupheadTime.Delta * __instance.animator.speed;
                yield return null;
            }
#endif
        }
    }

    // Hopus Pocus walks one fixed 22-attack cycle from a rolled start, per difficulty.
    [HarmonyPatch(typeof(DicePalaceRabbitLevel), nameof(DicePalaceRabbitLevel.Start))]
    [HarmonyPrefix]
    public static void RabbitPatternManipulator(DicePalaceRabbitLevel __instance) {
        LevelProperties.DicePalaceRabbit.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.DiceRabbitPattern, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // The magic parry orbs start from one side and then alternate.
    [HarmonyPatch(typeof(DicePalaceRabbitLevelRabbit), nameof(DicePalaceRabbitLevelRabbit.LevelInit))]
    [HarmonyPostfix]
    public static void RabbitParryDirectionManipulator(DicePalaceRabbitLevelRabbit __instance) {
        int pick = RngState.Index(RngSpots.DiceRabbitParrySide, Mode, __instance.isMagicParryTop ? 0 : 1, 2, false);
        __instance.isMagicParryTop = pick == 0;
    }

    // The roulette alternates twirl rounds and marble rounds from a rolled start.
    [HarmonyPatch(typeof(DicePalaceRouletteLevel), nameof(DicePalaceRouletteLevel.Start))]
    [HarmonyPrefix]
    public static void RoulettePatternManipulator(DicePalaceRouletteLevel __instance) {
        LevelProperties.DicePalaceRoulette.State state = __instance.properties.CurrentState;
        if (state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(
            RngSpots.DiceRouletteOverall, Mode, state.patternIndex, state.patterns.Length, true);
    }

    // Pirouletta re-rolls the twirl amount row on every twirl and consumes the row's
    // first entry (verified in game: the row is discarded after each twirl).
    [HarmonyPatch(typeof(DicePalaceRouletteLevelRoulette), "twirl_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void RouletteTwirlAmountsListManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Twirl::twirlAmount") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("GetRandom") == true)) {
            cursor.EmitDelegate<Func<string, string>>(rolled => {
                string[] rows = RouletteTwirlRows();
                int vanilla = Array.IndexOf(rows, rolled);
                if (vanilla < 0) {
                    return rolled;
                }
                int pick = RngState.Index(RngSpots.DiceRouletteTwirl, Mode, vanilla, rows.Length, false);
                return rows[pick];
            });
        }
    }

    private static string[] RouletteTwirlRows() {
        object properties = typeof(LevelProperties.DicePalaceRoulette)
            .GetMethod("GetMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?.Invoke(null, new object[] { Mode });
        if (properties == null) {
            return new string[0];
        }
        object[] states = (object[])RngSpots.FindField(typeof(LevelProperties.DicePalaceRoulette), "states").GetValue(properties);
        if (states == null || states.Length == 0) {
            return new string[0];
        }
        return ((LevelProperties.DicePalaceRoulette.State)states[0]).twirl.twirlAmount;
    }

    // Mr. Chimes picks the matching game's card layout once per fight.
    [HarmonyPatch(typeof(DicePalaceFlyingMemoryLevelGameManager), "LevelInit")]
    [HarmonyILManipulator]
    public static void MemoryCardSetManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("FlippyCard::patternOrder") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("GetRandom") == true)) {
            cursor.EmitDelegate<Func<string, string>>(rolled => {
                string[] rows = MemoryRows(state => state.flippyCard.patternOrder);
                int vanilla = Array.IndexOf(rows, rolled);
                if (vanilla < 0) {
                    return rolled;
                }
                int pick = RngState.Index(RngSpots.DiceMemoryCardSet, Mode, vanilla, rows.Length, false);
                return rows[pick];
            });
        }
    }

    // The stuffed toy chooses its angle row and starting indexes once per fight. Replace
    // pick_angle_cr wholesale (identical except parsing API) and redirect it from intro_cr.
    [HarmonyPatch(typeof(DicePalaceFlyingMemoryLevelStuffedToy), nameof(DicePalaceFlyingMemoryLevelStuffedToy.LevelInit))]
    [HarmonyPostfix]
    public static void RememberStuffedToy(DicePalaceFlyingMemoryLevelStuffedToy __instance) {
        currentToy = __instance;
    }

    [HarmonyPatch(typeof(DicePalaceFlyingMemoryLevelStuffedToy), "intro_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void MemoryAngleCallManipulator(ILContext il) {
        ILCursor cursor = new(il);
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("pick_angle_cr") == true)) {
            cursor.EmitDelegate<Func<IEnumerator, IEnumerator>>(original =>
                currentToy == null ? original : new_pick_angle_cr(currentToy));
            cursor.Index++;
        }
    }

    [HarmonyPatch(typeof(DicePalaceFlyingMemoryLevelStuffedToy), nameof(DicePalaceFlyingMemoryLevelStuffedToy.Open))]
    [HarmonyPrefix]
    public static bool MemoryOpenManipulator(DicePalaceFlyingMemoryLevelStuffedToy __instance) {
        __instance.state = DicePalaceFlyingMemoryLevelStuffedToy.State.Open;
        __instance.animator.SetTrigger("OnMatch");
        __instance.animator.SetBool("OnClosing", false);
        __instance.StartCoroutine(new_open_cr(__instance));
        return false;
    }

    private static IEnumerator new_pick_angle_cr(DicePalaceFlyingMemoryLevelStuffedToy __instance) {
        LevelProperties.DicePalaceFlyingMemory.StuffedToy p = __instance.properties.CurrentState.stuffedToy;

        int vanillaAngleRow = UnityEngine.Random.Range(0, p.angleString.Length);
        int angleRow = vanillaAngleRow;
        if (Mode != Level.Mode.Hard) {
            angleRow = RngState.Index(RngSpots.DiceMemoryAnglePattern, Mode,
                vanillaAngleRow, p.angleString.Length, false);
        }
        string[] angleString = p.angleString[angleRow].Split(new[] { ',' });
        string[] countString = p.bounceCount.GetRandom<string>().Split(new[] { ',' });
        string[] angleAddString = p.angleAdditionString.GetRandom<string>().Split(new[] { ',' });

        int angleIndex = UnityEngine.Random.Range(0, angleString.Length);
        angleIndex = Mode == Level.Mode.Hard
            ? RngState.Index(RngSpots.DiceMemoryAngle, Mode, angleIndex, angleString.Length, false)
            : RngState.Index(RngSpots.DiceMemoryAngleStart, Mode, angleIndex, angleString.Length, false);
        int maxCountIndex = UnityEngine.Random.Range(0, countString.Length);
        if (Mode == Level.Mode.Hard) {
            // The original loop advances this index before its first normal use.
            maxCountIndex = RngState.Index(RngSpots.DiceMemoryMaxCount, Mode,
                maxCountIndex, countString.Length, true);
        }
        int vanillaAngleAddIndex = UnityEngine.Random.Range(0, angleAddString.Length);
        int angleAddIndex = vanillaAngleAddIndex;
        if (Mode == Level.Mode.Hard) {
            // Make the selected radio entry the first adjustment actually applied.
            angleAddIndex = RngState.Index(RngSpots.DiceMemoryAngleAdd, Mode,
                vanillaAngleAddIndex, angleAddString.Length, true);
        }

        float chosenAngle = 0f;
        float angle = 0f;
        float angleAdd = 0f;
        float t = 0f;
        float dirChangeTime = p.directionChangeDelay;
        ParseMemoryFloat(angleString[angleIndex], out angle);
        ParseMemoryFloat(countString[maxCountIndex], out __instance.maxCount);
        ParseMemoryFloat(angleAddString[angleAddIndex], out angleAdd);
        __instance.maxCount = 0f;
        __instance.currentAngle = angle;
        __instance.transform.SetEulerAngles(new float?(0f), new float?(0f), new float?(angle));
        __instance.sprite.transform.SetEulerAngles(new float?(0f), new float?(0f), new float?(0f));
        __instance.StartCoroutine(__instance.move_cr());
        yield return null;
        for (;;) {
            if (((float)__instance.bounceCounter >= __instance.maxCount && __instance.state == DicePalaceFlyingMemoryLevelStuffedToy.State.Closed) || __instance.guessedWrong) {
                if (__instance.guessedWrong) {
                    if (!__instance.startedPunishment) {
                        __instance.StartCoroutine(__instance.punishment_cr());
                    } else {
                        __instance.timer = 0f;
                    }
                    while (__instance.currentlyColliding) {
                        yield return new WaitForEndOfFrame();
                    }
                    __instance.isMoving = false;
                    while (t < dirChangeTime) {
                        t += CupheadTime.FixedDelta;
                        yield return new WaitForFixedUpdate();
                    }
                    __instance.isMoving = true;
                    while (__instance.currentlyColliding) {
                        yield return new WaitForEndOfFrame();
                    }
                    angleIndex = (angleIndex + 1) % angleString.Length;
                    ParseMemoryFloat(angleString[angleIndex], out angle);
                    t = 0f;
                }
                angleAddIndex = (angleAddIndex + 1) % angleAddString.Length;
                maxCountIndex = (maxCountIndex + 1) % countString.Length;
                ParseMemoryFloat(countString[maxCountIndex], out __instance.maxCount);
                ParseMemoryFloat(angleAddString[angleAddIndex], out angleAdd);
                if (!__instance.guessedWrong) {
                    chosenAngle = __instance.currentAngle + angleAdd;
                } else {
                    chosenAngle = angle;
                }
                __instance.bounceCounter = 0;
                __instance.guessedWrong = false;
                __instance.transform.SetEulerAngles(new float?(0f), new float?(0f), new float?(chosenAngle));
                __instance.sprite.transform.SetEulerAngles(new float?(0f), new float?(0f), new float?(0f));
                __instance.velocity = __instance.transform.right;
            }
            yield return new WaitForFixedUpdate();
        }
    }

    private static IEnumerator new_open_cr(DicePalaceFlyingMemoryLevelStuffedToy __instance) {
        LevelProperties.DicePalaceFlyingMemory.StuffedToy p = __instance.properties.CurrentState.stuffedToy;
        int shot = 0;
#if v1_0 || v1_1
        // Preserve the dead but stream-consuming roll present in these versions.
        float time = p.shotDelayRange;
#endif
        AudioManager.Stop("dice_palace_memory_monkey_shake");
        yield return __instance.animator.WaitForAnimationToStart(__instance, "Open_Attack_A", false);
        __instance.isMoving = false;
        __instance.GetComponent<DamageReceiver>().enabled = true;
        while (__instance.currentlyColliding) {
            yield return null;
        }
        yield return CupheadTime.WaitForSeconds(__instance, p.directionChangeDelay);
        yield return CupheadTime.WaitForSeconds(__instance, p.attackAnti);
        __instance.isMoving = true;
        __instance.animator.SetTrigger("Continue");
        while (__instance.state == DicePalaceFlyingMemoryLevelStuffedToy.State.Open) {
            ParseMemoryInt(__instance.shotPattern[__instance.shotIndex], out shot);
            switch (shot) {
                case 1:
                    __instance.FireSingle(p.regularSpeed);
                    break;
                case 2:
                    __instance.FireSpreadshot();
                    break;
                case 3:
                    __instance.FireSpiral();
                    break;
            }
            yield return null;
            __instance.shotIndex = (__instance.shotIndex + 1) % __instance.shotPattern.Length;
            float delay = RngState.Float(RngSpots.DiceMemoryShotDelay, Mode, p.shotDelayRange);
            yield return CupheadTime.WaitForSeconds(__instance, delay);
            if (__instance.state != DicePalaceFlyingMemoryLevelStuffedToy.State.Open) {
                break;
            }
            __instance.animator.SetTrigger("OnAttack");
            yield return __instance.animator.WaitForAnimationToStart(__instance, "Open_Attack_B", false);
            __instance.isMoving = false;
            yield return null;
            yield return CupheadTime.WaitForSeconds(__instance, p.attackAnti);
            __instance.animator.SetTrigger("Continue");
            __instance.isMoving = true;
        }
        yield return null;
    }

    private static bool ParseMemoryFloat(string value, out float result) {
#if v1_0 || v1_1
        return float.TryParse(value, out result);
#else
        return Parser.FloatTryParse(value, out result);
#endif
    }

    private static bool ParseMemoryInt(string value, out int result) {
#if v1_0 || v1_1
        return int.TryParse(value, out result);
#else
        return Parser.IntTryParse(value, out result);
#endif
    }

    private static string[] MemoryRows(Func<LevelProperties.DicePalaceFlyingMemory.State, string[]> pick) {
        object properties = typeof(LevelProperties.DicePalaceFlyingMemory)
            .GetMethod("GetMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?.Invoke(null, new object[] { Mode });
        if (properties == null) {
            return new string[0];
        }
        object[] states = (object[])RngSpots.FindField(typeof(LevelProperties.DicePalaceFlyingMemory), "states").GetValue(properties);
        if (states == null || states.Length == 0) {
            return new string[0];
        }
        return pick((LevelProperties.DicePalaceFlyingMemory.State)states[0]);
    }
}
