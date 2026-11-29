using HarmonyLib;
using UnityEngine;

namespace BepInEx.CupheadDebugMod.Components;

public class DiceGateLoadOverride : PluginComponent {
    private static DiceGateLoadOptions pending;
    private static DiceGateLoadOptions active;
    private static Scenes originalMap;
    private static bool mapOverridden;
    private static string defaultAnimationTrigger;

    private void Awake() {
        HookHelper.ActiveSceneChanged((previous, next) => {
            if (next.name != "scene_level_dice_gate" && next.name != "scene_load_helper") {
                Clear();
            }
        });
    }

    internal static void Request(DiceGateLoadOptions options) {
        Clear();
        pending = CloneOptions(options);
    }

    private static DiceGateLoadOptions CloneOptions(DiceGateLoadOptions source) {
        if (source == null) {
            return null;
        }
        return new DiceGateLoadOptions {
            Location = source.Location,
            Passage = source.Passage
        };
    }

    public static void Clear() {
        if (mapOverridden && PlayerData.Data != null) {
            PlayerData.Data.CurrentMap = originalMap;
        }
        mapOverridden = false;
        pending = null;
        active = null;
    }

    [HarmonyPatch(typeof(DiceGateLevel), "Start")]
    [HarmonyPrefix]
    private static void StartPrefix(DiceGateLevel __instance) {
        DiceGateLoadOptions options = pending ?? active;
        if (options == null || mapOverridden || PlayerData.Data == null || __instance == null) {
            return;
        }
        SceneLoader.EndTransitionDelay = 0.6f;
        DialogueInteractionPoint point = Traverse.Create(__instance)
            .Field("dialogueInteractionPoint").GetValue<DialogueInteractionPoint>();
        defaultAnimationTrigger = point != null ? point.animationTriggerOnEnd : null;
        originalMap = PlayerData.Data.CurrentMap;
        PlayerData.Data.CurrentMap = options.Location == DiceGateLocation.Isle1
            ? Scenes.scene_map_world_1
            : Scenes.scene_map_world_2;
        mapOverridden = true;
        active = CloneOptions(options);
        pending = null;
    }

    [HarmonyPatch(typeof(DiceGateLevel), "Start")]
    [HarmonyPostfix]
    private static void StartPostfix(DiceGateLevel __instance) {
        if (active == null || __instance == null) {
            return;
        }
        bool open = active.Passage == DiceGatePassage.Open;
        Traverse traverse = Traverse.Create(__instance);
        AbstractLevelInteractiveEntity toNextWorld = traverse.Field("toNextWorld")
            .GetValue<AbstractLevelInteractiveEntity>();
        GameObject kingDice = traverse.Field("kingDice").GetValue<GameObject>();
        DialogueInteractionPoint point = traverse.Field("dialogueInteractionPoint")
            .GetValue<DialogueInteractionPoint>();
        string completeTrigger = traverse.Field("completeLevelAnimationTrigger").GetValue<string>();

        if (toNextWorld != null) {
            toNextWorld.enabled = open;
        }
        if (kingDice != null) {
            kingDice.SetActive(true);
        }
        if (point != null) {
            point.animationTriggerOnEnd = open ? completeTrigger : defaultAnimationTrigger;
        }
        if (active.Location == DiceGateLocation.Isle1) {
            Dialoguer.SetGlobalFloat(16, open ? 2f : 1f);
        } else {
            Dialoguer.SetGlobalFloat(17, open ? 1f : 0f);
        }
    }

    [HarmonyPatch(typeof(PlayerData), "SaveCurrentFile")]
    [HarmonyPrefix]
    private static bool SkipTemporaryMapSave() {
        return !mapOverridden;
    }

    [HarmonyPatch(typeof(DiceGateLevel), "OnDestroy")]
    [HarmonyPrefix]
    private static void DestroyPrefix() {
        bool sameSceneReload = SceneLoader.CurrentLevel == Levels.DiceGate &&
            SceneLoader.SceneName == LevelProperties.GetLevelScene(Levels.DiceGate);
        if (mapOverridden && PlayerData.Data != null) {
            PlayerData.Data.CurrentMap = originalMap;
        }
        mapOverridden = false;
        if (sameSceneReload) {
            if (pending == null && active != null) {
                pending = CloneOptions(active);
            }
            active = null;
            return;
        }
        Clear();
    }
}
