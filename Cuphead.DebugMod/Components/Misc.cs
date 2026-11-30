using BepInEx.CupheadDebugMod.Components.RNG;
using System;
using System.Collections;
using System.Reflection;
using BepInEx.CupheadDebugMod.Config;
using BepInEx.CupheadDebugMod.Menu;
using HarmonyLib;
using MonoMod.Cil;
using UnityEngine;
using UnityEngine.SceneManagement;
using OpCodes = Mono.Cecil.Cil.OpCodes;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace BepInEx.CupheadDebugMod.Components;

[HarmonyPatch]
public class Misc : PluginComponent {
    private static bool damageMultiplierEnabled;
    private static bool invincibilityEnabled;
    private static bool quickRestartPending;
    private static bool sceneFadeComplete;
    private static Levels? pendingQuickRestartLevel;
    private static bool restoreQuickRetryVolumes;
    private static float quickRetryBgmVolume;
    private static float quickRestartSfxVolume;
    private static readonly FieldInfo SceneLoaderLoadingField = AccessTools.Field(typeof(SceneLoader), "currentlyLoading");
    private static readonly FieldInfo SceneLoaderDoneLoadingField = AccessTools.Field(typeof(SceneLoader), "doneLoadingSceneAsync");
    private static readonly FieldInfo CupheadDidFullInitField = AccessTools.Field(typeof(Cuphead), "didFullInit");
    private Action keyUpdateHandler;

    private void Awake() {
        SceneLoader.OnFadeInStartEvent += OnSceneFadeInStart;
        SceneLoader.OnFadeInEndEvent += OnSceneFadeInEnd;
        keyUpdateHandler = () => {
            if (Settings.SwapBetweenFrameLimit.IsDownEx()) {
                SwapBetweenFrameLimit();
            }

            if (Settings.FastForward.IsDownEx()) {
                if (Settings.FastForwardToggle.Value && Time.timeScale != 1.0f) {
                    NormalSpeed();
                }
                else {
                    FastForward();
                }
            }

            if (Settings.FastForward.IsUpEx()) {
                if (!Settings.FastForwardToggle.Value) {
                    NormalSpeed();
                }
            }

            if (Settings.ClearCharmsSupers.IsDownEx()) {
                ClearCharmsSupers();
            }

            if (Settings.QuickRestart.IsDownEx()) {
                TryQuickRetry();
            }

            if (PlayerData.inGame) {
                if (Settings.LevelSelector.IsDownEx() && CurrentSceneName != nameof(Scenes.scene_menu)) {
                    SceneLoader.LoadScene(Scenes.scene_menu, SceneLoader.Transition.Fade, SceneLoader.Transition.Fade);
                }

                if (Settings.Gain5ExCards.IsDownEx()) {
                    Gain5ExCards();
                }

                if (Settings.Gain1ExCard.IsDownEx()) {
                    Gain1ExCard();
                }

                if (Settings.ToggleFrameCounter.IsDownEx()) {
                    FramerateCounter.Init();
                    FramerateCounter.SHOW = !FramerateCounter.SHOW;
                }

                if (Settings.Invincibility.IsDownEx()) {
                    ToggleInvincibility();
                }

                if (Settings.X10Damage.IsDownEx()) {
                    ToggleMegaDamage();
                }
                if (Settings.NoDamage.IsDownEx()) {
                    ToggleNoDamage();
                }

                if (Settings.ReduceCurrency.IsDownEx()) {
                    ReduceCurrency();
                }

                if (Settings.AddCurrency.IsDownEx()) {
                    AddCurrency();
                }
            }
        };
        Settings.OnKeyUpdate += keyUpdateHandler;
    }

    private void OnDestroy() {
        SceneLoader.OnFadeInStartEvent -= OnSceneFadeInStart;
        SceneLoader.OnFadeInEndEvent -= OnSceneFadeInEnd;
        if (keyUpdateHandler != null) {
            Settings.OnKeyUpdate -= keyUpdateHandler;
        }
    }

    [HarmonyPatch(typeof(Cuphead), "Update")]
    [HarmonyPrefix]
    private static bool ReplaceCupheadUpdate() {
        if ((bool)CupheadDidFullInitField.GetValue(null) && !DebugMenuRoot.MenuIsOpen()) {
            PlayerManager.Update();
        }
        Cursor.visible = !Screen.fullScreen || DebugMenuRoot.MenuIsOpen();
        return false;
    }

    [HarmonyPatch(typeof(AudioManager), "Play", new[] { typeof(string) })]
    [HarmonyPrefix]
    private static bool SuppressLatePlayerOneJoinSound(string key) {
        return key != "player_spawn" || !PlayerData.inGame || PlayerManager.Multiplayer;
    }

    [HarmonyPatch(typeof(LevelNewPlayerGUI), nameof(LevelNewPlayerGUI.Init))]
    [HarmonyPrefix]
    private static bool ShowPlayerTwoJoinSplash() {
        return PlayerManager.Multiplayer;
    }

#if v1_3
    [HarmonyPatch(typeof(SceneLoader), "load")]
    [HarmonyPrefix]
    private static void MarkSceneLoadStarted() {
        sceneFadeComplete = false;
    }
#endif

    [HarmonyPatch(typeof(SceneLoader), "ResetBgmVolume")]
    [HarmonyPostfix]
    private static void RestoreQuickRetryVolumesAfterLoad() {
        if (!restoreQuickRetryVolumes) {
            return;
        }
        AudioManager.bgmOptionsVolume = quickRetryBgmVolume;
        AudioManager.sfxOptionsVolume = quickRestartSfxVolume;
        restoreQuickRetryVolumes = false;
    }

    private static void OnSceneFadeInStart(float duration) {
        sceneFadeComplete = false;
    }

    private static void OnSceneFadeInEnd() {
        sceneFadeComplete = true;
        if (pendingQuickRestartLevel.HasValue) {
            RetargetPendingSceneLoad();
        }
    }

    private static void TryQuickRetry() {
        if (quickRestartPending) {
            return;
        }

        Level level = Level.Current;
        if (PauseManager.state != PauseManager.State.Paused &&
            level != null &&
            level.type is Level.Type.Battle or Level.Type.Platforming) {
            if (!SceneLoader.CurrentlyLoading) {
                PerformQuickRetry();
                return;
            }
            if (level.Ending &&
                Enum.GetName(typeof(SceneLoader.Transition), SceneLoader.properties.transitionStart) != "None" &&
                !sceneFadeComplete) {
                if (TryInterruptSceneLoad()) {
                    return;
                }
                pendingQuickRestartLevel = SceneLoader.CurrentLevel;
                quickRestartPending = true;
                return;
            }
        }

        if (SceneLoader.CurrentlyLoading) {
            quickRestartPending = true;
            SceneLoader.instance.StartCoroutine(LoadLastLevelAfterTransition());
        } else {
            LoadLastLevel();
        }
    }

    private static void PerformQuickRetry() {
        PlayerManager.SetPlayerCanSwitch(PlayerId.PlayerOne, canSwitch: false);
        PlayerManager.SetPlayerCanSwitch(PlayerId.PlayerTwo, canSwitch: false);
        if (DicePalaceLoadOptions.IsActiveScene) {
            Levels currentLevel = Level.Current != null ? Level.Current.CurrentLevel : SceneLoader.CurrentLevel;
            DicePalaceLoadOptions.LoadWithRetryTiming(currentLevel);
            DicePalaceMainLevelGameInfo.CleanUpRetry();
            DicePalaceLoadOptions.ReapplyLoadedStats();
            return;
        }
        SceneLoader.ReloadLevel();
    }

    private static bool TryInterruptSceneLoad() {
        if (SceneLoaderLoadingField == null || SceneLoaderDoneLoadingField == null) {
            return false;
        }

        Traverse loader = Traverse.Create(SceneLoader.instance);
        quickRetryBgmVolume = loader.Field("bgmVolumeStart").GetValue<float>();
        quickRestartSfxVolume = loader.Field("sfxVolumeStart").GetValue<float>();
        restoreQuickRetryVolumes = true;
        SceneLoader.instance.StopAllCoroutines();
        SceneLoader.properties.Reset();
        SceneLoaderLoadingField.SetValue(null, false);
        SceneLoaderDoneLoadingField.SetValue(SceneLoader.instance, false);
        SceneLoader.IsInIrisTransition = false;
#if v1_3
        SceneLoader.IsInBlurTransition = false;
#endif
        Traverse.Create<SceneLoader>().Property("SceneName").SetValue(SceneManager.GetActiveScene().name);
        SceneLoader.EndTransitionDelay = 0.6f;
        PerformQuickRetry();
        return true;
    }

    private static void RetargetPendingSceneLoad() {
        Levels level = pendingQuickRestartLevel.Value;
        pendingQuickRestartLevel = null;
        quickRestartPending = false;
        SceneLoader.SetCurrentLevel(level);
        Traverse loader = Traverse.Create<SceneLoader>();
        loader.Property("SceneName").SetValue(LevelProperties.GetLevelScene(level));
        loader.Property("CurrentContext").SetValue(null);
        SceneLoader.properties.transitionEnd = SceneLoader.Transition.Iris;
        SceneLoader.properties.icon = SceneLoader.Icon.Hourglass;
    }

    private static IEnumerator LoadLastLevelAfterTransition() {
        while (SceneLoader.CurrentlyLoading) {
            yield return null;
        }
        quickRestartPending = false;
        if (DicePalaceLoadOptions.IsActiveScene) {
            PerformQuickRetry();
            yield break;
        }
        LoadLastLevel();
    }

    private static void LoadLastLevel() {
        if (DicePalaceLoadOptions.IsActiveScene) {
            PerformQuickRetry();
            return;
        }
        SceneLoader.EndTransitionDelay = 0.6f;
        SceneLoader.LoadLevel(SceneLoader.CurrentLevel, SceneLoader.Transition.Iris,
            SceneLoader.Icon.Hourglass);
    }

    private static void AddCurrency() {
        if (PlayerData.Data.GetCurrency(PlayerId.PlayerOne) < 60) {
            PlayerData.Data.AddCurrency(PlayerId.PlayerOne, 1);
        }

        if (PlayerData.Data.GetCurrency(PlayerId.PlayerTwo) < 60) {
            PlayerData.Data.AddCurrency(PlayerId.PlayerTwo, 1);
        }
    }

    private static void ReduceCurrency() {
        if (PlayerData.Data.GetCurrency(PlayerId.PlayerOne) > 0) {
            PlayerData.Data.AddCurrency(PlayerId.PlayerOne, -1);
        }

        if (PlayerData.Data.GetCurrency(PlayerId.PlayerTwo) > 0) {
            PlayerData.Data.AddCurrency(PlayerId.PlayerTwo, -1);
        }
    }

    private static void ToggleMegaDamage() {
        damageMultiplierEnabled = !damageMultiplierEnabled;
        if (damageMultiplierEnabled) {
            Toast.Show($"Enable {Settings.DamageMultiplier.Value}x Damage");
        } else {
            Toast.Show("Disable Damage Multiplier");
        }
    }

    private static void ToggleNoDamage() {
        Misc.Debug_ToggleNoDamage();
        if (Misc.DEBUG_DO_NO_DAMAGE) {
            Toast.Show("Enable No Damage");
        } else {
            Toast.Show("Disable No Damage");
        }
    }

    private static void ToggleInvincibility() {
        invincibilityEnabled = !invincibilityEnabled;
        if (PlayerStatsManager.DebugInvincible != invincibilityEnabled) {
            PlayerStatsManager.DebugToggleInvincible();
        }
        if (invincibilityEnabled) {
            Toast.Show("Enable Invincibility");
        } else {
            Toast.Show("Disable Invincibility");
        }
    }

    [HarmonyPatch(typeof(PlayerStatsManager), "OnAwake")]
    [HarmonyPostfix]
    private static void ApplyPersistentInvincibility() {
        if (invincibilityEnabled && !PlayerStatsManager.DebugInvincible) {
            PlayerStatsManager.DebugToggleInvincible();
        }
    }

    [HarmonyPatch(typeof(WinScreen), nameof(WinScreen.rotate_bg_cr), MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void FixWinScreen(ILContext il) {
        ILCursor ilCursor = new(il);
        while (ilCursor.TryGotoNext(MoveType.Before, i => i.OpCode == OpCodes.Stfld && i.Operand.ToString().Contains("speed"))) {
            ilCursor.Index--;
            ilCursor.Remove();
            ilCursor.Emit(OpCodes.Ldc_R4, 53f);
            break;
        }
    }

    [HarmonyPatch(typeof(DamageReceiver), nameof(DamageReceiver.TakeDamage))]
    [HarmonyPrefix]
    public static void PatchNoDamage(ref DamageReceiver __instance, DamageDealer.DamageInfo info) {
        if (Misc.DEBUG_DO_NO_DAMAGE && (__instance.type == DamageReceiver.Type.Enemy || __instance.type == DamageReceiver.Type.Other)) {
            info.damage = 0f;
        }

        if (damageMultiplierEnabled && (__instance.type == DamageReceiver.Type.Enemy || __instance.type == DamageReceiver.Type.Other)) {
            info.damage *= Settings.DamageMultiplier.Value;
        }
    }

    private static void Debug_ToggleNoDamage() {
        Misc.DEBUG_DO_NO_DAMAGE = !Misc.DEBUG_DO_NO_DAMAGE;
    }

    private static void Gain1ExCard() {
        PlayerStatsManager[] array = FindObjectsOfType<PlayerStatsManager>();
        foreach (PlayerStatsManager statesManager in array) {
            statesManager.DebugAddSuper();
        }
    }

    private static void Gain5ExCards() {
        PlayerStatsManager[] array2 = FindObjectsOfType<PlayerStatsManager>();
        foreach (PlayerStatsManager statsManager in array2) {
            statsManager.DebugFillSuper();
        }
    }

    private static void SwapBetweenFrameLimit() {
        if (Application.targetFrameRate == 60) {
            Application.targetFrameRate = -1;
            Toast.Show("60 FPS");
        } else {
            Application.targetFrameRate = 60;
            Toast.Show("Unlimited FPS");
        }
    }

    private static void FastForward() {
        Time.timeScale = Settings.FastForwardSpeed.Value;
    }

    private static void NormalSpeed() {
        Time.timeScale = 1f;
    }

    private static void ClearCharmsSupers() {
        if (PlayerData.Data.Loadouts.GetPlayerLoadout(PlayerId.PlayerOne) is { } playerLoadout1) {
            playerLoadout1.charm = Charm.None;
            playerLoadout1.super = Super.None;
        }

        if (PlayerData.Data.Loadouts.GetPlayerLoadout(PlayerId.PlayerTwo) is { } playerLoadout2) {
            playerLoadout2.charm = Charm.None;
            playerLoadout2.super = Super.None;
        }

        Toast.Show("Clear CHARMS and SUPERS");
    }

    [HarmonyPatch(typeof(DicePalaceMainLevelGameManager), nameof(DicePalaceMainLevelGameManager.start_mini_boss_cr), MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void OnMinibossStart(ILContext il) {
        ILCursor ilCursor = new(il);
        while (ilCursor.TryGotoNext(MoveType.After, i => i.OpCode == OpCodes.Stfld && i.Operand.ToString().Contains("time"))) {
            ilCursor.Emit(OpCodes.Call, typeof(Misc).GetMethod(nameof(SetIsMinibossStartingKingDice), BindingFlags.Static | BindingFlags.Public));
            break;
        }
    }

    public static void SetIsMinibossStartingKingDice() {
        DebugInfo.isMinibossStartingKingDice = true;
    }

    [HarmonyPatch(typeof(SlimeLevelSlime), nameof(SlimeLevelSlime.TurnBig))]
    [HarmonyPrefix]
    public static void SignalSpriteSwapSlime() {
        DebugInfo.spriteSwapOnSpriteSwapFrameCounter = DebugInfo.spriteSwapLevelFrameCounter;
    }

    [HarmonyPatch(typeof(MouseLevelBrokenCanMouse), nameof(MouseLevelBrokenCanMouse.StartPattern))]
    [HarmonyPrefix]
    public static void SignalSpriteSwapMouse() {
        DebugInfo.spriteSwapOnSpriteSwapFrameCounter = DebugInfo.spriteSwapLevelFrameCounter;
    }

    [HarmonyPatch(typeof(WeaponBouncerProjectile), nameof(WeaponBouncerProjectile.Die))]
    [HarmonyPrefix]
    public static void OnLobberEXExplosion(ref WeaponBouncerProjectile __instance) {
        if (__instance.isEx) {
            DebugInfo.spriteSwapOnLobberEXFrameCounter = DebugInfo.spriteSwapLevelFrameCounter;
        }
    }

    [HarmonyPatch(typeof(WinScreenTicker), nameof(WinScreenTicker.stars_tally_up_cr), MethodType.Enumerator)]
    [HarmonyILManipulator]
    public static void OnStarSkipInput(ILContext il) {
        ILCursor ilCursor = new(il);
        while (ilCursor.TryGotoNext(MoveType.After, i => i.OpCode == OpCodes.Ldstr && i.Operand.ToString().Contains("win_skill_lvl"))) {
            ilCursor.Index++;
            ilCursor.Emit(OpCodes.Call, typeof(Misc).GetMethod(nameof(SetStarSkipTime), BindingFlags.Static | BindingFlags.Public));
            break;
        }
    }

    public static void SetStarSkipTime() {
        DebugInfo.onWinScreenStarFrame = DebugInfo.winScreenFrameCounter;
    }

    [HarmonyPatch(typeof(WinScreen), nameof(WinScreen.Awake))]
    [HarmonyPrefix]
    public static void OnAwake() {
        DebugInfo.winScreenFrameCounter = 0;
        DebugInfo.onWinScreenButtonPressFrame = 0;
        DebugInfo.onWinScreenStarFrame = 0;
        DebugInfo.winScreenStarSkipFrameOffset = 0;
        DebugInfo.winScreenStarSkipFrameList = [ 0, 0 ];
    }

    public static bool DEBUG_DO_NO_DAMAGE = false;
}