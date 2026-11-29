using BepInEx.CupheadDebugMod.Menu;
﻿using Rewired.Integration.UnityUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace BepInEx.CupheadDebugMod.Components;

public class LevelSelectorFixer : PluginComponent {
    private void Awake() {
        HookHelper.ActiveSceneChanged(OnSceneChanged);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private static bool DebugMenuOpen => FindObjectOfType<DebugMenuRoot>()?.IsOpen == true;

    private void OnSceneChanged(Scene _, Scene __) {
        ApplyMouseInput(DebugMenuOpen);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
        ApplyMouseInput(DebugMenuOpen);
    }

    public static RewiredStandaloneInputModule FindInputModule() {
        EventSystem eventSystem = FindObjectOfType<EventSystem>();
        RewiredStandaloneInputModule inputModule = eventSystem != null
            ? eventSystem.GetComponent<RewiredStandaloneInputModule>()
            : null;
        return inputModule != null ? inputModule : FindObjectOfType<RewiredStandaloneInputModule>();
    }

    public static void ApplyMouseInput(bool forceEnabled) {
        RewiredStandaloneInputModule inputModule = FindInputModule();
        if (inputModule != null) {
            inputModule.allowMouseInput = forceEnabled ||
                SceneManager.GetActiveScene().name == nameof(Scenes.scene_menu);
        }
    }
}
