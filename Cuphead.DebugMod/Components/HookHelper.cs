using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace BepInEx.CupheadDebugMod.Components;

public class HookHelper : PluginComponent {
    private static Harmony harmony;
    private static readonly List<UnityAction<Scene, Scene>> Actions = new();

    public static void ActiveSceneChanged(UnityAction<Scene, Scene> action) {
        Actions.Add(action);
        SceneManager.activeSceneChanged += action;
    }

    public static void ActiveSceneChanged(Action action) {
        void UnityAction(Scene _, Scene __) => action();
        Actions.Add(UnityAction);
        SceneManager.activeSceneChanged += UnityAction;
    }

    private void Awake() {
        harmony = Harmony.CreateAndPatchAll(typeof(HookHelper).Assembly);
        EnsureStageLoadPatches(typeof(WinScreenLoadOverride), AccessTools.Method(typeof(WinScreen), "Awake"));
        EnsureStageLoadPatches(typeof(DiceGateLoadOverride), AccessTools.Method(typeof(DiceGateLevel), "Start"));
        EnsureStageLoadPatches(typeof(MausoleumLoadOverride), AccessTools.Method(typeof(MausoleumLevel), "Awake"));
        EnsureStageLoadPatches(typeof(StageLoadTiming), AccessTools.Method(typeof(Level), "Start"));
        EnsureStageLoadPatches(typeof(LoopLastScene), LoopLastScene.LoadSceneTarget);
    }

    private static void EnsureStageLoadPatches(Type patchClass, MethodBase target) {
        if (target != null && HasPatchFrom(target, patchClass)) {
            return;
        }
        harmony.PatchAll(patchClass);
    }

    private static bool HasPatchFrom(MethodBase target, Type patchClass) {
        HarmonyLib.Patches info = Harmony.GetPatchInfo(target);
        if (info == null) {
            return false;
        }
        if (info.Prefixes != null) {
            foreach (HarmonyLib.Patch patch in info.Prefixes) {
                if (patch.PatchMethod != null && patch.PatchMethod.DeclaringType == patchClass) {
                    return true;
                }
            }
        }
        if (info.Postfixes != null) {
            foreach (HarmonyLib.Patch patch in info.Postfixes) {
                if (patch.PatchMethod != null && patch.PatchMethod.DeclaringType == patchClass) {
                    return true;
                }
            }
        }
        return false;
    }

    private void OnDestroy() {
        harmony.UnpatchSelf();
        foreach (UnityAction<Scene, Scene> action in Actions) {
            SceneManager.activeSceneChanged -= action;
        }
        Actions.Clear();
    }
}