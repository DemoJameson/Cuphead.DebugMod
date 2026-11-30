using System;
using System.Reflection;
using BepInEx.CupheadDebugMod.Config;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace BepInEx.CupheadDebugMod.Components;

public class LoopLastScene : PluginComponent {
    private static int suppression;
    private static bool redirecting;
    private static bool reloadPending;

    internal static MethodInfo LoadSceneTarget => AccessTools.Method(typeof(SceneLoader), "LoadScene", new[] {
        typeof(Scenes), typeof(SceneLoader.Transition), typeof(SceneLoader.Transition), typeof(SceneLoader.Icon)
#if v1_3
        , typeof(SceneLoader.Context)
#endif
    });

    private void Awake() {
        HookHelper.ActiveSceneChanged((previous, next) => {
            reloadPending = false;
        });
    }

    public static void RunUnlooped(Action load) {
        suppression++;
        try {
            load();
        } finally {
            suppression--;
        }
    }

    [HarmonyPatch(typeof(SceneLoader), "LoadScene", new[] {
        typeof(Scenes), typeof(SceneLoader.Transition), typeof(SceneLoader.Transition), typeof(SceneLoader.Icon)
#if v1_3
        , typeof(SceneLoader.Context)
#endif
    })]
    [HarmonyPrefix]
    private static void LoadScenePrefix(ref Scenes scene, ref SceneLoader.Transition transitionStart,
        ref SceneLoader.Transition transitionEnd, ref SceneLoader.Icon icon) {
        Scenes activeScene;
        if (ShouldLoop(scene, out activeScene)) {
            scene = activeScene;
            if (activeScene == Scenes.scene_win) {
                transitionStart = SceneLoader.Transition.Fade;
                transitionEnd = SceneLoader.Transition.Fade;
                icon = SceneLoader.Icon.None;
            }
        }
    }

    [HarmonyPatch(typeof(SceneLoader), "LoadLevel", new[] {
        typeof(Levels), typeof(SceneLoader.Transition), typeof(SceneLoader.Icon)
#if v1_3
        , typeof(SceneLoader.Context)
#endif
    })]
    [HarmonyPrefix]
    private static bool LoadLevelPrefix(ref Levels level, SceneLoader.Transition transitionStart,
        SceneLoader.Icon icon
#if v1_3
        , SceneLoader.Context context
#endif
    ) {
        Scenes activeScene;
        if (!ShouldLoop(SceneFromName(LevelProperties.GetLevelScene(level)), out activeScene)) {
            return true;
        }
        redirecting = true;
        try {
            bool scoreboard = activeScene == Scenes.scene_win;
            SceneLoader.Transition loopStart = scoreboard ? SceneLoader.Transition.Fade : transitionStart;
            SceneLoader.Transition loopEnd = scoreboard ? SceneLoader.Transition.Fade : SceneLoader.Transition.Iris;
            SceneLoader.Icon loopIcon = scoreboard ? SceneLoader.Icon.None : icon;
#if v1_3
            SceneLoader.LoadScene(activeScene, loopStart, loopEnd, loopIcon, context);
#else
            SceneLoader.LoadScene(activeScene, loopStart, loopEnd, loopIcon);
#endif
        } finally {
            redirecting = false;
        }
        return false;
    }

    [HarmonyPatch(typeof(SceneLoader), "LoadDicePalaceLevel")]
    [HarmonyPrefix]
    private static bool LoadDicePalaceLevelPrefix(DicePalaceLevels dicePalaceLevel) {
        Levels target = LevelProperties.GetDicePalaceLevel(dicePalaceLevel);
        Scenes activeScene;
        if (!ShouldLoop(SceneFromName(LevelProperties.GetLevelScene(target)), out activeScene)) {
            return true;
        }
        redirecting = true;
        try {
            SceneLoader.LoadScene(activeScene, SceneLoader.Transition.Fade,
                SceneLoader.Transition.Fade, SceneLoader.Icon.None);
        } finally {
            redirecting = false;
        }
        return false;
    }

#if !v1_3
    [HarmonyPatch(typeof(SceneLoader), "LoadSceneImmediate")]
    [HarmonyPrefix]
    private static bool LoadSceneImmediatePrefix(Scenes scene) {
        Scenes activeScene;
        if (!ShouldLoop(scene, out activeScene)) {
            return true;
        }
        if (activeScene == Scenes.scene_win) {
            SceneLoader.LoadScene(activeScene, SceneLoader.Transition.Fade,
                SceneLoader.Transition.Fade, SceneLoader.Icon.None);
        } else {
            SceneLoader.LoadScene(activeScene, SceneLoader.Transition.Iris,
                SceneLoader.Transition.Iris, SceneLoader.Icon.Hourglass);
        }
        return false;
    }
#endif

    [HarmonyPatch(typeof(Level), "Awake")]
    [HarmonyPrefix]
    private static void LevelAwakePrefix() {
        if (reloadPending && Settings.LoopLastScene.Value) {
            SceneLoader.EndTransitionDelay = 0.6f;
        }
        reloadPending = false;
    }

    private static bool ShouldLoop(Scenes requestedScene, out Scenes activeScene) {
        activeScene = requestedScene;
        if (suppression > 0 || redirecting || SceneLoader.CurrentlyLoading ||
            !Settings.LoopLastScene.Value || !TryGetActiveScene(out activeScene)) {
            return false;
        }
        if (requestedScene == activeScene) {
            return false;
        }
        reloadPending = true;
        return true;
    }

    private static Scenes SceneFromName(string name) {
        return Enum.IsDefined(typeof(Scenes), name)
            ? (Scenes)Enum.Parse(typeof(Scenes), name)
            : default(Scenes);
    }

    private static bool TryGetActiveScene(out Scenes scene) {
        string name = SceneManager.GetActiveScene().name;
        if (!Enum.IsDefined(typeof(Scenes), name)) {
            scene = default(Scenes);
            return false;
        }
        scene = (Scenes)Enum.Parse(typeof(Scenes), name);
        return true;
    }
}
