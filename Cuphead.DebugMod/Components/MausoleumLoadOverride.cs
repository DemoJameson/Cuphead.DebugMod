using HarmonyLib;

namespace BepInEx.CupheadDebugMod.Components;

internal static class MausoleumLoadOverride {
    private static Level.Mode? pendingMode;
    private static Level.Mode? activeMode;
    private static Scenes originalMap;
    private static bool mapOverridden;

    public static void Request(Level.Mode mode) {
        Clear();
        pendingMode = mode;
    }

    public static void Clear() {
        RestoreMap();
        pendingMode = null;
        activeMode = null;
    }

    [HarmonyPatch(typeof(MausoleumLevel), "Awake")]
    [HarmonyPrefix]
    private static void AwakePrefix() {
        Level.Mode? mode = pendingMode ?? activeMode;
        if (!mode.HasValue || mapOverridden || PlayerData.Data == null) {
            return;
        }
        originalMap = PlayerData.Data.CurrentMap;
        PlayerData.Data.CurrentMap = MapForMode(mode.Value);
        mapOverridden = true;
        activeMode = mode;
        pendingMode = null;
    }

    [HarmonyPatch(typeof(MausoleumLevel), "Start")]
    [HarmonyPostfix]
    private static void StartPostfix() {
        if (!activeMode.HasValue && pendingMode.HasValue) {
            activeMode = pendingMode;
        }
        pendingMode = null;
        RestoreMap();
    }

    [HarmonyPatch(typeof(MausoleumLevel), "OnDestroy")]
    [HarmonyPrefix]
    private static void DestroyPrefix() {
        bool sameSceneReload = SceneLoader.CurrentLevel == Levels.Mausoleum &&
            SceneLoader.SceneName == LevelProperties.GetLevelScene(Levels.Mausoleum);
        RestoreMap();
        if (sameSceneReload) {
            if (!pendingMode.HasValue && activeMode.HasValue) {
                pendingMode = activeMode;
            }
            activeMode = null;
            return;
        }
        Clear();
    }

    [HarmonyPatch(typeof(Level), "Awake")]
    [HarmonyPostfix]
    private static void LevelAwakePostfix(Level __instance) {
        if (__instance == null || __instance.CurrentLevel == Levels.Mausoleum) {
            return;
        }
        Clear();
    }

    private static Scenes MapForMode(Level.Mode mode) {
        switch (mode) {
            case Level.Mode.Easy: return Scenes.scene_map_world_1;
            case Level.Mode.Hard: return Scenes.scene_map_world_3;
            default: return Scenes.scene_map_world_2;
        }
    }

    private static void RestoreMap() {
        if (!mapOverridden) {
            return;
        }
        if (PlayerData.Data != null) {
            PlayerData.Data.CurrentMap = originalMap;
        }
        mapOverridden = false;
    }
}
