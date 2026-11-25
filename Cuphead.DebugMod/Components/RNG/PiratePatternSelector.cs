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
public class PiratePatternSelector : PluginComponent {

    private static Level.Mode Mode => Level.ScoringData.difficulty;

    // Phases number the fight's states in order, which differs per difficulty: Regular
    // and Expert have a single-attack opener plus two two-order phases and the boat,
    // while Simple plays many short single-attack states. The two-order phases pick one
    // of the game's lists in the State constructor and roll a start index inside it, so
    // the compound card pins the list (readonly field swap) and the start index.
    private static readonly FieldInfo PatternsField = typeof(LevelProperties.Pirate.State).GetField(
        "patterns", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static LevelProperties.Pirate properties;

    private static LevelProperties.Pirate.State[] States => (LevelProperties.Pirate.State[])RngSpots.FindField(
        typeof(LevelProperties.Pirate), "states").GetValue(properties);

    [HarmonyPatch(typeof(PirateLevel), nameof(PirateLevel.PartialInit))]
    [HarmonyPostfix]
    public static void PhasePatternManipulator(PirateLevel __instance) {
        properties = __instance.properties;
        LevelProperties.Pirate.State[] states = States;
        if (states == null || states.Length < 4) {
            return;
        }
        if (Mode == Level.Mode.Easy) {
            // Simple's attackable phases 4 and 7 (the two states whose lists have a real
            // start roll); the single-entry phases have nothing to pin.
            PinStart(RngSpots.PiratePhase4Overall, states[3]);
            PinStart(RngSpots.PiratePhase7Overall, states[6]);
            return;
        }
        ApplyCompound(RngSpots.PiratePhase2Overall, RngSpots.PiratePhase2OverallStart, states[1]);
        ApplyCompound(RngSpots.PiratePhase3Overall, RngSpots.PiratePhase3OverallStart, states[2]);
    }

    private static void ApplyCompound(string primaryId, string startId, LevelProperties.Pirate.State state) {
        if (state == null || state.patterns == null) {
            return;
        }
        int listPick = RngState.Index(primaryId, Mode, -1, 2, false);
        if (listPick >= 0) {
            LevelProperties.Pirate.Pattern[][] orders = RngSpots.PirateOrdersFor(Mode);
            if (orders != null && listPick < orders.Length) {
                PatternsField.SetValue(state, orders[listPick]);
            }
        }
        PinStart(startId, state);
    }

    private static void PinStart(string startId, LevelProperties.Pirate.State state) {
        if (state == null || state.patterns == null || state.patterns.Length < 2) {
            return;
        }
        state.patternIndex = RngState.Index(startId, Mode, state.patternIndex, state.patterns.Length, true);
    }

    private static int PhaseOf() {
        LevelProperties.Pirate.State current = properties.CurrentState;
        LevelProperties.Pirate.State[] states = States;
        for (int i = 0; i < states.Length; i++) {
            if (ReferenceEquals(states[i], current)
                || (states[i].healthTrigger == current.healthTrigger && states[i].stateName == current.stateName)) {
                return i;
            }
        }
        return -1;
    }

    // The gun's volley pattern re-rolls once per Peashot attack and is consumed as-is.
    [HarmonyPatch(typeof(PirateLevel), "peashot_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void GunManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("Peashot::patterns") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("UnityEngine.Random::Range") == true)) {
            cursor.EmitDelegate<Func<int, int>>(randomIndex => {
                if (properties == null) {
                    return randomIndex;
                }
                string spotId = PirateGunSpot(PhaseOf());
                if (spotId == null) {
                    return randomIndex;
                }
                return RngState.Index(spotId, Mode, randomIndex, properties.CurrentState.peashot.patterns.Length, false);
            });
        }
    }

    private static string PirateGunSpot(int phase) {
        switch (phase) {
            case 0: return RngSpots.PiratePhase1Gun;
            case 1: return RngSpots.PiratePhase2Gun;
            case 2: return RngSpots.PiratePhase3Gun;
            case 3: return RngSpots.PiratePhase4Gun;
            case 4: return RngSpots.PiratePhase5Gun;
            case 5: return RngSpots.PiratePhase6Gun;
            case 6: return RngSpots.PiratePhase7Gun;
            default: return null;
        }
    }

    // The gap between two dogfish re-rolls per fish through the MinMax implicit
    // conversion, so the converted result is passed through RngState.
    [HarmonyPatch(typeof(PirateLevel), "dogFish_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void DogfishDelayManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Ldfld && i.Operand?.ToString().Contains("DogFish::nextFishDelay") == true,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("op_Implicit") == true)) {
            cursor.EmitDelegate<Func<float, float>>(randomDelay => RngState.Float(
                RngSpots.PirateDogfishDelay, Mode, randomDelay));
        }
    }
}
