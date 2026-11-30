using System;
using BepInEx.Configuration;
using BepInEx.CupheadDebugMod.Menu;
using UnityEngine;
using static BepInEx.CupheadDebugMod.Config.SettingsEnums;

namespace BepInEx.CupheadDebugMod.Config;

[PluginComponentPriority(int.MaxValue)]
public class Settings : PluginComponent {
    public static ConfigEntry<KeyboardShortcut> Hitboxes;
    public static ConfigEntry<KeyboardShortcut> PlatformHitboxes;
    public static ConfigEntry<KeyboardShortcut> HighlightingHitboxes;

    public static ConfigEntry<bool> MuteInBackground;
    public static ConfigEntry<bool> RunInBackground;
    public static ConfigEntry<bool> IgnoreInputWhenLoseFocus;
    public static ConfigEntry<bool> PauseGameWhileMenuOpen;
    public static ConfigEntry<bool> SkipTitleScreen;
    public static ConfigEntry<LobberCritSettings> GuaranteeLobberExCrit;
    public static ConfigEntry<KeyboardShortcut> Invincibility;
    public static ConfigEntry<KeyboardShortcut> Gain5ExCards;
    public static ConfigEntry<KeyboardShortcut> Gain1ExCard;
    public static ConfigEntry<KeyboardShortcut> ReduceCurrency;
    public static ConfigEntry<KeyboardShortcut> AddCurrency;
    public static ConfigEntry<KeyboardShortcut> X10Damage;
    public static ConfigEntry<float> DamageMultiplier;
    public static ConfigEntry<KeyboardShortcut> NoDamage;
    public static ConfigEntry<KeyboardShortcut> LevelSelector;
    public static ConfigEntry<KeyboardShortcut> ToggleFrameCounter;
    public static ConfigEntry<KeyboardShortcut> SwapBetweenFrameLimit;
    public static ConfigEntry<KeyboardShortcut> FastForward;
    public static ConfigEntry<bool> FastForwardToggle;
    public static ConfigEntry<float> FastForwardSpeed;
    public static ConfigEntry<KeyboardShortcut> ClearCharmsSupers;
    public static ConfigEntry<KeyboardShortcut> QuickRestart;

    public static ConfigEntry<KeyboardShortcut> ToggleBetweenPanels;

    public static ConfigEntry<KeyboardShortcut> CameraZoomIn;
    public static ConfigEntry<KeyboardShortcut> CameraZoomOut;
    public static ConfigEntry<KeyboardShortcut> CameraZoomReset;

    public static ConfigEntry<bool> AllowRecollectCoins;

    public static ConfigEntry<KeyboardShortcut> DecreaseSpeed;
    public static ConfigEntry<KeyboardShortcut> IncreaseSpeed;
    public static ConfigEntry<KeyboardShortcut> ResetSpeed;
    public static ConfigEntry<KeyboardShortcut> PauseResume;
    public static ConfigEntry<KeyboardShortcut> FrameAdvance;

    public static ConfigEntry<bool> RTATime;
    public static ConfigEntry<bool> IGTTime;
    public static ConfigEntry<bool> Goal;
    public static ConfigEntry<bool> Parries;
    public static ConfigEntry<bool> Supers;
    public static ConfigEntry<bool> Damage;
    public static ConfigEntry<bool> CurrentRank;
    public static ConfigEntry<bool> Difficulty;
    public static ConfigEntry<bool> DmgMultiplier;
    public static ConfigEntry<bool> PlayerCount;
    public static ConfigEntry<bool> CurrentScene;
    public static ConfigEntry<bool> WeaponCooldowns;
    public static ConfigEntry<bool> OnEXWeaponCooldown;
    public static ConfigEntry<bool> ScreenCoordinates;
    public static ConfigEntry<bool> JumpFrames;
    public static ConfigEntry<bool> QuadEXOffset;

#if v1_3
    public static ConfigEntry<RelicLevels> RelicLevel;
#endif

    public static ConfigEntry<bool> LoopLastScene;

    public static ConfigEntry<bool> ShowUnusedLevels;

    public static ConfigEntry<KeyboardShortcut> RngMenu;
    public static ConfigEntry<bool> EnablePatternForms;

    public static event Action OnKeyUpdate;

    public void Awake() {
        ConfigFile config = Plugin.Instance.Config;
        int order = 0;

        Hitboxes = config.Bind("Hitbox", "Hitboxes", new KeyboardShortcut(KeyCode.H, KeyCode.LeftControl), --order);
        PlatformHitboxes = config.Bind("Hitbox", "Platform Hitboxes", new KeyboardShortcut(KeyCode.P, KeyCode.LeftControl), --order);
        HighlightingHitboxes = config.Bind("Hitbox", "Highlighting Hitboxes", new KeyboardShortcut(KeyCode.B, KeyCode.LeftControl), --order);

        MuteInBackground = config.Bind("Misc", "Mute In Background", false, --order, browsable: false);
        RunInBackground = config.Bind("Misc", "Run In Background", false, --order, browsable: false);
        IgnoreInputWhenLoseFocus = config.Bind("Misc", "Ignore Input When Lose Focus", false, --order, browsable: false);
        PauseGameWhileMenuOpen = config.Bind("General", "Pause Game While Menu Is Open", true, --order, browsable: false);
        SkipTitleScreen = config.Bind("Misc", "Skip Title Screen", true, --order, browsable: false);
        QuickRestart = config.Bind("Misc", "Quick Restart", new KeyboardShortcut(KeyCode.R), --order);
        LevelSelector = config.Bind("Misc", "Level Selector", new KeyboardShortcut(KeyCode.BackQuote), --order);
        Gain5ExCards = config.Bind("Misc", "Gain 5 Ex Cards", new KeyboardShortcut(KeyCode.Alpha1), --order);
        Gain1ExCard = config.Bind("Misc", "Gain 1 Ex Card", new KeyboardShortcut(KeyCode.Alpha2), --order);
        ClearCharmsSupers = config.Bind("Misc", "Clear CHARMS and SUPERS", new KeyboardShortcut(KeyCode.Alpha3), --order);
        X10Damage = config.Bind("Misc", "Toggle Damage Multiplier", new KeyboardShortcut(KeyCode.Alpha4), --order);
        DamageMultiplier = config.Bind("Misc", "Damage Multiplier", 10f, --order, browsable: false);
        NoDamage = config.Bind("Misc", "No Damage", new KeyboardShortcut(KeyCode.Alpha6), --order);
        ConfigEntry<KeyboardShortcut> legacyInvincibilityOneFight = config.Bind("Misc", "Invincibility One Fight", new KeyboardShortcut(KeyCode.Alpha5), --order, browsable: false);
        Invincibility = config.Bind("Misc", "Invincibility", legacyInvincibilityOneFight.Value, --order);
        ToggleFrameCounter = config.Bind("Misc", "Toggle FrameCounter", new KeyboardShortcut(KeyCode.F4), --order);
        SwapBetweenFrameLimit = config.Bind("Misc", "Swap Between Frame Limit", new KeyboardShortcut(KeyCode.F5), --order);
        FastForward = config.Bind("Misc", "Fast Forward", new KeyboardShortcut(KeyCode.F6), --order);
        FastForwardToggle = config.Bind("Misc", "Toggle Fast Forward?", false, --order, browsable: false);
        FastForwardSpeed = config.Bind("Misc", "Fast Forward Speed (0-100, decimals allowed)", 5.0f, --order, browsable: false);
        GuaranteeLobberExCrit = config.Bind("Misc", "Lobber EX Crit", LobberCritSettings.Random, --order, browsable: false);

        ToggleBetweenPanels = config.Bind("Panel", "Toggle Between Panels", new KeyboardShortcut(KeyCode.F2), --order);

        CameraZoomIn = config.Bind("Camera", "Camera Zoom In", new KeyboardShortcut(KeyCode.PageUp, KeyCode.LeftControl), --order);
        CameraZoomOut = config.Bind("Camera", "Camera Zoom Out", new KeyboardShortcut(KeyCode.PageDown, KeyCode.LeftControl), --order);
        CameraZoomReset = config.Bind("Camera", "Camera Zoom Reset", new KeyboardShortcut(KeyCode.End, KeyCode.LeftControl), --order);

        AllowRecollectCoins = config.Bind("Coin", "Allow Recollect Coins", true, --order, browsable: false);
        ReduceCurrency = config.Bind("Coin", "Reduce Coin", new KeyboardShortcut(KeyCode.Alpha5), --order);
        AddCurrency = config.Bind("Coin", "Add Coin", new KeyboardShortcut(KeyCode.Alpha6), --order);

        DecreaseSpeed = config.Bind("Game Speed", "Decrease Game Speed", new KeyboardShortcut(KeyCode.Minus), --order);
        IncreaseSpeed = config.Bind("Game Speed", "Increase Game Speed", new KeyboardShortcut(KeyCode.Plus), --order);
        ResetSpeed = config.Bind("Game Speed", "Reset Game Speed", new KeyboardShortcut(KeyCode.Alpha0), --order);
        PauseResume = config.Bind("Game Speed", "Pause or Resume", new KeyboardShortcut(KeyCode.RightBracket), --order);
        FrameAdvance = config.Bind("Game Speed", "Frame Advance", new KeyboardShortcut(KeyCode.LeftBracket), --order);

        RTATime = config.Bind("InfoHUD", "RTA Time", true, --order, browsable: false);
        IGTTime = config.Bind("InfoHUD", "IGT Time", true, --order, browsable: false);
        WeaponCooldowns = config.Bind("InfoHUD", "Weapon Cooldowns", true, --order, browsable: false);
        OnEXWeaponCooldown = config.Bind("InfoHUD", "Weapon Cooldown on EX", true, --order, browsable: false);
        Goal = config.Bind("InfoHUD", "Goal", false, --order, browsable: false);
        Parries = config.Bind("InfoHUD", "Parries", false, --order, browsable: false);
        Supers = config.Bind("InfoHUD", "Supers", false, --order, browsable: false);
        Damage = config.Bind("InfoHUD", "Damage", false, --order, browsable: false);
        CurrentRank = config.Bind("InfoHUD", "Current Rank", false, --order, browsable: false);
        Difficulty = config.Bind("InfoHUD", "Difficulty", false, --order, browsable: false);
        DmgMultiplier = config.Bind("InfoHUD", "Damage Multiplier", false, --order, browsable: false);
        PlayerCount = config.Bind("InfoHUD", "Player Count", false, --order, browsable: false);
        CurrentScene = config.Bind("InfoHUD", "Current Scene", false, --order, browsable: false);
        ScreenCoordinates = config.Bind("InfoHUD", "Screen Coordinates", false, --order, browsable: false);
        JumpFrames = config.Bind("InfoHUD", "Jump Frames", false, --order, browsable: false);
        QuadEXOffset = config.Bind("InfoHUD", "Goopy/Werner Quad Feedback", false, --order, browsable: false);

#if v1_3
        RelicLevel = config.Bind("DLC", "Relic Level", RelicLevels.Default, browsable: false);
#endif

        ConfigEntry<bool> legacyLoopScoreboard = config.Bind("Scoreboard", "Loop Scoreboard", false, --order, browsable: false);
        LoopLastScene = config.Bind("General", "Loop Last Scene", legacyLoopScoreboard.Value, --order, browsable: false);

        ShowUnusedLevels = config.Bind("Misc", "Show Unused Levels / Items", false, --order, browsable: false);

        // Every boss's RNG moved into the in-game menu (profiles live in
        // BepInEx/config/Cuphead.DebugMod/rng_profiles.cfg); the legacy entries are gone.
        RngMenu = config.Bind("Menu", "In-game Menu", new KeyboardShortcut(KeyCode.F7), --order);
        EnablePatternForms = config.Bind("Menu", "Enable Pattern Forms", false, --order, browsable: false);
    }

    private void Update() {
        if (!DebugMenuRoot.MenuIsOpen()) {
            OnKeyUpdate?.Invoke();
        }
    }
}
