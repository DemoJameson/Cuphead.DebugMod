using HarmonyLib;

namespace BepInEx.CupheadDebugMod.Components;

internal static class StageLoadTiming {
    private static Levels? pending;
    private static Levels? active;

    public static void Request(Levels level) {
        pending = level;
    }

    public static void Clear() {
        pending = null;
        active = null;
    }

    [HarmonyPatch(typeof(Level), "Start")]
    [HarmonyPrefix]
    private static void StartPrefix(Level __instance) {
        if (__instance == null) {
            return;
        }
        if (pending.HasValue && pending.Value == __instance.CurrentLevel) {
            SceneLoader.EndTransitionDelay = 0.6f;
            active = pending;
            pending = null;
            return;
        }
        if (active.HasValue && active.Value == __instance.CurrentLevel) {
            SceneLoader.EndTransitionDelay = 0.6f;
            return;
        }
        pending = null;
    }

    [HarmonyPatch(typeof(Level), "OnDestroy")]
    [HarmonyPrefix]
    private static void DestroyPrefix(Level __instance) {
        if (!active.HasValue || __instance == null || __instance.CurrentLevel != active.Value) {
            return;
        }
        bool sameSceneReload = SceneLoader.CurrentLevel == active.Value &&
            SceneLoader.SceneName == LevelProperties.GetLevelScene(active.Value);
        if (sameSceneReload) {
            pending = active;
        } else {
            active = null;
        }
    }
}
