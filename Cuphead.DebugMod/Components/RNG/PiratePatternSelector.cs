using System;
using System.Collections;
using System.Reflection;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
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
    private static readonly FieldInfo StateIndexField = RngSpots.FindField(typeof(LevelProperties.Pirate), "stateIndex");

    private static LevelProperties.Pirate properties;
    private static PirateLevel currentLevel;

    private static LevelProperties.Pirate.State[] States => (LevelProperties.Pirate.State[])RngSpots.FindField(
        typeof(LevelProperties.Pirate), "states").GetValue(properties);

    [HarmonyPatch(typeof(PirateLevel), nameof(PirateLevel.PartialInit))]
    [HarmonyPostfix]
    public static void PhasePatternManipulator(PirateLevel __instance) {
        properties = __instance.properties;
        currentLevel = __instance;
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
        ApplyCompound(RngSpots.PiratePhase2Overall, RngSpots.PiratePhase2OverallStart, states[1], 1);
        ApplyCompound(RngSpots.PiratePhase3Overall, RngSpots.PiratePhase3OverallStart, states[2], 2);
    }

    private static void ApplyCompound(string primaryId, string startId, LevelProperties.Pirate.State state, int phaseIndex) {
        if (state == null || state.patterns == null) {
            return;
        }
        int listPick = RngState.Index(primaryId, Mode, -1, 2, false);
        if (listPick >= 0) {
            LevelProperties.Pirate.Pattern[][] orders = RngSpots.PirateOrdersFor(Mode, phaseIndex);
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
        if (properties == null || StateIndexField == null) {
            return -1;
        }
        return (int)StateIndexField.GetValue(properties);
    }

    // Harmony does not invoke a prefix on this compiler-generated outer iterator method,
    // so redirect the call made by nextPattern_cr's actual MoveNext state machine instead.
    // The original call only allocates its iterator; its body has not run yet, so replacing
    // that returned IEnumerator loses no vanilla roll or behavior.
    [HarmonyPatch(typeof(PirateLevel), "nextPattern_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void PeashotCallManipulator(ILContext il) {
        ILCursor cursor = new(il);
        while (cursor.TryGotoNext(MoveType.After,
                   i => i.OpCode == OpCodes.Call && i.Operand is MethodReference method && method.Name == "peashot_cr")) {
            cursor.EmitDelegate<Func<IEnumerator, IEnumerator>>(original =>
                currentLevel == null ? original : newPeashot_cr(currentLevel));
            cursor.Index++; // avoid finding the same call again
        }
    }

    private static IEnumerator newPeashot_cr(PirateLevel __instance) {
        LevelProperties.Pirate.Peashot gun = properties.CurrentState.peashot;
        int vanilla = UnityEngine.Random.Range(0, gun.patterns.Length);
        int phase = PhaseOf();
        string spotId = PirateGunSpot(phase);
        int selected = spotId == null
            ? vanilla
            : RngState.Index(spotId, Mode, vanilla, gun.patterns.Length, false);
        KeyValue[] pattern = KeyValue.ListFromString(gun.patterns[selected], new[] { 'P', 'D' });

        __instance.pirate.StartGun();
        yield return CupheadTime.WaitForSeconds(__instance, gun.startDelay);
        for (int i = 0; i < pattern.Length; i++) {
            if (pattern[i].key == "P") {
                int shots = 0;
                while ((float)shots < pattern[i].value) {
                    yield return CupheadTime.WaitForSeconds(__instance, gun.shotDelay);
                    __instance.pirate.FireGun(gun);
                    shots++;
                }
            } else {
                yield return CupheadTime.WaitForSeconds(__instance, pattern[i].value);
            }
            yield return null;
        }
        __instance.pirate.EndGun();
        yield return CupheadTime.WaitForSeconds(__instance, (float)gun.endDelay);
        yield break;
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
