#if v1_3
using System;
using System.Collections;
using System.Reflection;
using BepInEx.CupheadDebugMod.Rng;
using HarmonyLib;
using MonoMod.Cil;
using OpCodes = Mono.Cecil.Cil.OpCodes;

namespace BepInEx.CupheadDebugMod.Components.RNG;

[HarmonyPatch]
internal class FlyingCowboyPatternSelector : PluginComponent {
    private static Level.Mode Mode => Level.ScoringData.difficulty;
    private static FlyingCowboyLevelCowboy currentCowboy;
    private static readonly FieldInfo PhaseTwoPatternIndexField = RngSpots.FindField(
        typeof(LevelProperties.FlyingCowboy.State), "patternIndex");
    private static readonly FieldInfo DebrisTopIndexField = RngSpots.FindField(
        typeof(FlyingCowboyLevelCowboy), "debrisTopMainIndex");
    private static readonly FieldInfo DebrisBottomIndexField = RngSpots.FindField(
        typeof(FlyingCowboyLevelCowboy), "debrisBottomMainIndex");
    private static readonly FieldInfo DebrisSideIndexField = RngSpots.FindField(
        typeof(FlyingCowboyLevelCowboy), "debrisSideMainIndex");
    private static readonly FieldInfo DebrisCurveField = RngSpots.FindField(
        typeof(FlyingCowboyLevelCowboy), "debrisCurveString");

    private static PatternString ResolveCompound(PatternString pattern, string rowSpot, string startSpot, bool preIncrement) {
        if (pattern == null || pattern.mainPatternString == null || pattern.mainPatternString.Length == 0) {
            return pattern;
        }
        int vanillaRow = pattern.mainIndex;
        int selectedRow = RngState.Index(rowSpot, Mode, vanillaRow, pattern.mainPatternString.Length, false);
        pattern.mainIndex = selectedRow;
        pattern.subPatternString = pattern.mainPatternString[selectedRow].Split(new[] { ',' });
        int vanillaStart = pattern.subIndex % pattern.subPatternString.Length;
        int selectedStart = RngState.Index(startSpot, Mode, vanillaStart, pattern.subPatternString.Length, preIncrement, out bool controlledStart);
        if (preIncrement && controlledStart && selectedStart == pattern.subPatternString.Length - 1) {
            // PopFloat wraps to the next row from a row's last entry, so compensate across rows too.
            int previousRow = (selectedRow + pattern.mainPatternString.Length - 1) % pattern.mainPatternString.Length;
            pattern.mainIndex = previousRow;
            pattern.subPatternString = pattern.mainPatternString[previousRow].Split(new[] { ',' });
            pattern.subIndex = pattern.subPatternString.Length - 1;
        } else {
            pattern.SetSubStringIndex(selectedStart);
        }
        return pattern;
    }

    private static PatternString ResolveRow(PatternString pattern, string rowSpot) {
        if (pattern == null || pattern.mainPatternString == null || pattern.mainPatternString.Length == 0) {
            return pattern;
        }
        int selectedRow = RngState.Index(rowSpot, Mode, pattern.mainIndex, pattern.mainPatternString.Length, false);
        pattern.mainIndex = selectedRow;
        pattern.subPatternString = pattern.mainPatternString[selectedRow].Split(new[] { ',' });
        pattern.subIndex = 0;
        return pattern;
    }

    private static PatternString ResolveSingle(PatternString pattern, string spot, bool preIncrement) {
        if (pattern == null || pattern.subPatternString == null || pattern.subPatternString.Length == 0) {
            return pattern;
        }
        int selected = RngState.Index(spot, Mode, pattern.subIndex, pattern.subPatternString.Length, preIncrement);
        pattern.SetSubStringIndex(selected);
        return pattern;
    }

    [HarmonyPatch(typeof(FlyingCowboyLevel), nameof(FlyingCowboyLevel.PartialInit))]
    [HarmonyPostfix]
    private static void PhaseTwoPatternManipulator(FlyingCowboyLevel __instance) {
        LevelProperties.FlyingCowboy.State[] states = (LevelProperties.FlyingCowboy.State[])RngSpots.FindField(
            typeof(LevelProperties.FlyingCowboy), "states").GetValue(__instance.properties);
        if (states == null || states.Length < 2 || states[1].patterns.Length < 2) {
            return;
        }
        int vanillaIndex = (int)PhaseTwoPatternIndexField.GetValue(states[1]);
        PhaseTwoPatternIndexField.SetValue(states[1], RngState.Index(
            RngSpots.CowboyPhase2Pattern, Mode, vanillaIndex, states[1].patterns.Length, true));
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "Start")]
    [HarmonyPostfix]
    private static void CowboyStartCycles(FlyingCowboyLevelCowboy __instance) {
        ResolveCompound((PatternString)DebrisCurveField.GetValue(__instance),
            RngSpots.CowboyVacuumCurve, RngSpots.CowboyVacuumCurveStart, true);
        ResolveSingle(__instance.ricochetParryString, RngSpots.CowboyRicochetParry, true);
        ResolveCompound(__instance.backshotHighSpawnPosition, RngSpots.CowboyBackshotHigh, RngSpots.CowboyBackshotHighStart, true);
        ResolveCompound(__instance.backshotLowSpawnPosition, RngSpots.CowboyBackshotLow, RngSpots.CowboyBackshotLowStart, true);
        ResolveCompound(__instance.backshotSpawnDelay, RngSpots.CowboyBackshotDelay, RngSpots.CowboyBackshotDelayStart, true);
        ResolveSingle(__instance.backshotBulletParryable, RngSpots.CowboyBackshotParry, true);
        ResolveCompound(__instance.backshotAnticipationStartDistancePattern,
            RngSpots.CowboyBackshotAnticipation, RngSpots.CowboyBackshotAnticipationStart, true);
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), nameof(FlyingCowboyLevelCowboy.LevelInit))]
    [HarmonyPostfix]
    private static void CowboyLevelInitCycles(FlyingCowboyLevelCowboy __instance, LevelProperties.FlyingCowboy properties) {
        currentCowboy = __instance;
        ResolveCompound(__instance.snakeOilShotsPerAttackString,
            RngSpots.CowboySnakeShotCount, RngSpots.CowboySnakeShotCountStart, true);
        ResolveCompound(__instance.snakeOffsetString, RngSpots.CowboySnakeOffset, RngSpots.CowboySnakeOffsetStart, true);
        ResolveCompound(__instance.snakeWidthString, RngSpots.CowboySnakeWidth, RngSpots.CowboySnakeWidthStart, true);
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), nameof(FlyingCowboyLevelCowboy.OnPhase2))]
    [HarmonyPostfix]
    private static void CowboyPhaseTwoCycles(FlyingCowboyLevelCowboy __instance) {
        LevelProperties.FlyingCowboy.Debris debris = __instance.properties.CurrentState.debris;
        DebrisTopIndexField.SetValue(__instance, RngState.Index(RngSpots.CowboyVacuumTop, Mode,
            (int)DebrisTopIndexField.GetValue(__instance), debris.debrisTopSpawn.Length, false));
        DebrisBottomIndexField.SetValue(__instance, RngState.Index(RngSpots.CowboyVacuumBottom, Mode,
            (int)DebrisBottomIndexField.GetValue(__instance), debris.debrisBottomSpawn.Length, false));
        DebrisSideIndexField.SetValue(__instance, RngState.Index(RngSpots.CowboyVacuumSide, Mode,
            (int)DebrisSideIndexField.GetValue(__instance), debris.debrisSideSpawn.Length, false));
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "main_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void CartPatternManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern =>
                ResolveCompound(pattern, RngSpots.CowboyCartPattern, RngSpots.CowboyCartStart, false));
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "spawnBirdEnemies_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void BirdManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern =>
                ResolveCompound(pattern, RngSpots.CowboyBirdLanding, RngSpots.CowboyBirdLandingStart, true));
        }
        cursor.Index = 0;
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Callvirt && i.Operand?.ToString().Contains("MinMax::RandomFloat") == true)) {
            cursor.EmitDelegate<Func<float, float>>(delay => RngState.Float(RngSpots.CowboyBirdDelay, Mode, delay));
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "vacuum_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void VacuumManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern =>
                ResolveSingle(pattern, RngSpots.CowboyVacuumDebrisType, true));
        }
        cursor.Index = 0;
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Callvirt && i.Operand?.ToString().Contains("MinMax::RandomFloat") == true)) {
            cursor.EmitDelegate<Func<float, float>>(delay => RngState.Float(RngSpots.CowboyVacuumWarningDelay, Mode, delay));
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "ricochet_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void RicochetManipulator(ILContext il) {
        ILCursor cursor = new(il);
        int index = 0;
        while (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            int captured = index++;
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern => {
                if (captured == 0) {
                    return ResolveSingle(pattern, RngSpots.CowboyRicochetDelay, true);
                }
                if (captured == 2) {
                    return ResolveSingle(pattern, RngSpots.CowboyRicochetPosition, true);
                }
                if (captured == 3) {
                    return ResolveSingle(pattern, RngSpots.CowboyRicochetSpeed, true);
                }
                return pattern;
            });
            cursor.Index++;
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelCowboy), "shootCoins")]
    [HarmonyILManipulator]
    private static void CoinManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("MinMax::RandomInt") == true)) {
            cursor.EmitDelegate<Func<int, int>>(vanilla => {
                if (currentCowboy == null) {
                    return vanilla;
                }
                MinMax range = currentCowboy.properties.CurrentState.ricochet.coinCountRange;
                int min = (int)range.min;
                int max = (int)range.max;
                if (max <= min) {
                    return vanilla;
                }
                return min + RngState.Index(RngSpots.CowboyCoinCount, Mode, vanilla - min, max - min, false);
            });
        }
        cursor.Index = 0;
        int floatIndex = 0;
        while (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("MinMax::RandomFloat") == true)) {
            int captured = floatIndex++;
            cursor.EmitDelegate<Func<float, float>>(value => RngState.Float(
                captured == 0 ? RngSpots.CowboyCoinSpeed : RngSpots.CowboyCoinHeight, Mode, value));
            cursor.Index++;
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelMeat), nameof(FlyingCowboyLevelMeat.LevelInit))]
    [HarmonyPostfix]
    private static void MeatLevelInitCycles(FlyingCowboyLevelMeat __instance) {
        ResolveSingle(__instance.runningSpitBulletParryPattern, RngSpots.CowboySausageParry, true);
        ResolveSingle(__instance.sausageTimeToMoveString, RngSpots.CowboySausageHeightTiming, true);
        ResolveSingle(__instance.spitBulletParryString, RngSpots.CowboyCanParry, true);
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelMeat), "beans_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void BeansManipulator(ILContext il) {
        ILCursor cursor = new(il);
        int index = 0;
        while (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            int captured = index++;
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern => {
                if (captured == 0) {
                    return ResolveSingle(pattern, RngSpots.CowboyBeanGroupDelay, true);
                }
                if (captured == 1) {
                    return ResolveRow(pattern, RngSpots.CowboyBeanPosition);
                }
                return ResolveSingle(pattern, RngSpots.CowboyBeanExtend, true);
            });
            cursor.Index++;
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelMeat), "shootCanBullets_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void CanBulletManipulator(ILContext il) {
        ILCursor cursor = new(il);
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern =>
                ResolveSingle(pattern, RngSpots.CowboyCanBulletCount, true));
        }
    }

    [HarmonyPatch(typeof(FlyingCowboyLevelMeat), "beanCanTriggerZone_cr", MethodType.Enumerator)]
    [HarmonyILManipulator]
    private static void CanBeanManipulator(ILContext il) {
        ILCursor cursor = new(il);
        int index = 0;
        while (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Newobj && i.Operand.ToString().Contains("PatternString::.ctor"))) {
            int captured = index++;
            cursor.EmitDelegate<Func<PatternString, PatternString>>(pattern => {
                if (captured == 0) {
                    return ResolveSingle(pattern, RngSpots.CowboyCanBeanExtend, true);
                }
                if (captured == 1) {
                    return ResolveSingle(pattern, RngSpots.CowboyCanBeanTop, true);
                }
                return ResolveSingle(pattern, RngSpots.CowboyCanBeanBottom, true);
            });
            cursor.Index++;
        }
        cursor.Index = 0;
        if (cursor.TryGotoNext(MoveType.After,
                i => i.OpCode == OpCodes.Call && i.Operand?.ToString().Contains("MinMax::op_Implicit") == true)) {
            cursor.EmitDelegate<Func<float, float>>(speed => RngState.Float(RngSpots.CowboyCanBeanSpeed, Mode, speed));
        }
    }
}
#endif
