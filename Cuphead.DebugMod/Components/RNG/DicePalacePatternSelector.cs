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
public class DicePalacePatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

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

    // Chips rolls his starting chip attack row once, then walks the rows in order.
    [HarmonyPatch(typeof(DicePalaceChipsLevelChips), "chipAttack_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void ChipsPatternManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Chips::chipAttackString") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("UnityEngine.Random::Range") == true)) {
            cursor.EmitDelegate<Func<int, int>>(randomIndex => {
                LevelProperties.DicePalaceChips.State state = DiceChipsState();
                if (state == null) {
                    return randomIndex;
                }
                return RngState.Index(RngSpots.DiceChipsPattern, Mode, randomIndex,
                    state.chips.chipAttackString.Length, false);
            });
        }
    }

    private static LevelProperties.DicePalaceChips.State DiceChipsState() {
        object properties = typeof(LevelProperties.DicePalaceChips)
            .GetMethod("GetMode", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?.Invoke(null, new object[] { Mode });
        if (properties == null) {
            return null;
        }
        object[] states = (object[])RngSpots.FindField(typeof(LevelProperties.DicePalaceChips), "states").GetValue(properties);
        return states != null && states.Length > 0 ? (LevelProperties.DicePalaceChips.State)states[0] : null;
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

    // The stuffed toy rolls its angle, bounce count and angle addition starts once per
    // fight and then walks each row.
    [HarmonyPatch(typeof(DicePalaceFlyingMemoryLevelStuffedToy), "pick_angle_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void MemoryAngleManipulator(ILContext il) {
        ILCursor cursor = new(il);
        int rollIndex = 0;
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("UnityEngine.Random::Range") == true)) {
            int index = rollIndex++;
            cursor.EmitDelegate<Func<int, int>>(randomIndex => {
                if (index == 0) {
                    return RngState.Index(RngSpots.DiceMemoryAngle, Mode, randomIndex, MemoryRowLength(state => state.stuffedToy.angleString), false);
                }
                if (index == 1) {
                    return RngState.Index(RngSpots.DiceMemoryMaxCount, Mode, randomIndex, MemoryRowLength(state => state.stuffedToy.bounceCount), false);
                }
                return RngState.Index(RngSpots.DiceMemoryAngleAdd, Mode, randomIndex, MemoryRowLength(state => state.stuffedToy.angleAdditionString), false);
            });
            cursor.Index++; // avoid infinite loops
        }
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

    private static int MemoryRowLength(Func<LevelProperties.DicePalaceFlyingMemory.State, string[]> pick) {
        string[] rows = MemoryRows(pick);
        return rows != null && rows.Length > 0 ? rows[0].Split(new[] { ',' }).Length : 0;
    }
}
