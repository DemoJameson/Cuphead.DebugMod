using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.CupheadDebugMod.Config;
using UnityEngine;
using UnityEngine.UI;
using static BepInEx.CupheadDebugMod.Config.Settings;
using static BepInEx.CupheadDebugMod.Config.SettingsEnums;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>Static, non-collapsible editors for the mod's global BepInEx settings.</summary>
internal sealed class GlobalSettingsPage {
    private const float Gap = RngCardUi.Gap;
    private const float CycleWidth = 280f;
    private const float SentinelLabelWidth = 90f;

    private readonly RectTransform content;
    private readonly float contentWidth;
    private readonly Action<bool> onPatternFormsChanged;
    private int rowIndex;
    private static LobberCritSettings lastLobberChoice = LobberCritSettings.Always;
#if v1_3
    private static RelicLevels lastRelicChoice = RelicLevels.BrokenRelic;
#endif

    public GlobalSettingsPage(RectTransform content, float contentWidth, Action<bool> onPatternFormsChanged) {
        this.content = content;
        this.contentWidth = contentWidth;
        this.onPatternFormsChanged = onPatternFormsChanged;
    }

    public float Build() {
        rowIndex = 0;
        float y = 0f;

        y = AddSection(y, "General");
        y = AddToggle(y, "MuteInBackground", MuteInBackground, "Mute In Background");
        y = AddToggle(y, "RunInBackground", RunInBackground, "Run In Background");
        y = AddToggle(y, "IgnoreInputWhenLoseFocus", IgnoreInputWhenLoseFocus, "Ignore Input When Lose Focus");
        y = AddToggle(y, "PauseGameWhileMenuOpen", PauseGameWhileMenuOpen, "Pause Game While Menu Is Open");
        y = AddToggle(y, "SkipTitleScreen", SkipTitleScreen, "Skip Title Screen");

        y = AddSection(y, "Gameplay");
        y = AddSentinelEnum(y, "LobberExCrit", GuaranteeLobberExCrit, "Lobber EX Crit",
            LobberCritSettings.Random, lastLobberChoice, value => lastLobberChoice = value, "Random?");
        y = AddSlider(y, "DamageMultiplier", DamageMultiplier, "Damage Multiplier", 0f, 10000f, 1f);
        y = AddToggle(y, "AllowRecollectCoins", AllowRecollectCoins, "Allow Recollect Coins");
        y = AddToggle(y, "LoopLastScene", LoopLastScene, "Loop Last Scene");

        y = AddSection(y, "Fast Forward");
        y = AddToggle(y, "FastForwardToggle", FastForwardToggle, "Toggle Fast Forward?");
        y = AddSlider(y, "FastForwardSpeed", FastForwardSpeed, "Fast Forward Speed", 0f, 100f, 0.1f);

        y = AddSection(y, "Info HUD");
        y = AddToggle(y, "RTATime", RTATime, "RTA Time");
        y = AddToggle(y, "IGTTime", IGTTime, "IGT Time");
        y = AddToggle(y, "WeaponCooldowns", WeaponCooldowns, "Weapon Cooldowns");
        y = AddToggle(y, "OnEXWeaponCooldown", OnEXWeaponCooldown, "Weapon Cooldown on EX");
        y = AddToggle(y, "Goal", Goal, "Goal");
        y = AddToggle(y, "Parries", Parries, "Parries");
        y = AddToggle(y, "Supers", Supers, "Supers");
        y = AddToggle(y, "Damage", Damage, "Damage");
        y = AddToggle(y, "CurrentRank", CurrentRank, "Current Rank");
        y = AddToggle(y, "Difficulty", Difficulty, "Difficulty");
        y = AddToggle(y, "DmgMultiplier", DmgMultiplier, "Damage Multiplier");
        y = AddToggle(y, "PlayerCount", PlayerCount, "Player Count");
        y = AddToggle(y, "CurrentScene", CurrentScene, "Current Scene");
        y = AddToggle(y, "ScreenCoordinates", ScreenCoordinates, "Screen Coordinates");
        y = AddToggle(y, "JumpFrames", JumpFrames, "Jump Frames");
        y = AddToggle(y, "QuadEXOffset", QuadEXOffset, "Goopy/Werner Quad Feedback");

        y = AddSection(y, "Level Select");
        y = AddToggle(y, "ShowUnusedLevels", ShowUnusedLevels, "Show Unused Levels / Items");

#if v1_3
        y = AddSection(y, "DLC");
        y = AddSentinelEnum(y, "RelicLevel", RelicLevel, "Relic Level",
            RelicLevels.Default, lastRelicChoice, value => lastRelicChoice = value, "Default?");
#endif

        y = AddSection(y, "RNG Menu");
        y = AddToggle(y, "EnablePatternForms", EnablePatternForms, "Pattern Forms", on => {
            if (onPatternFormsChanged != null) {
                onPatternFormsChanged(on);
            }
        });

        return y;
    }

    private float AddSection(float y, string label) {
        GameObject row = Ui.Row(content, "GlobalSection_" + label, MenuTheme.SectionBg, y, MenuTheme.SectionHeight);
        Ui.RowLabel(row, label, MenuTheme.FontSizeLabel, MenuTheme.WindowBg, MenuTheme.Padding, MenuTheme.Padding);
        return y + MenuTheme.SectionHeight + Gap;
    }

    private GameObject AddRow(float y, string id) {
        rowIndex++;
        return Ui.Row(content, "Global_" + id, rowIndex % 2 == 0 ? MenuTheme.RowBgAlt : MenuTheme.RowBg,
            y, MenuTheme.RowHeight);
    }

    private float AddToggle(float y, string id, ConfigEntry<bool> setting, string label, Action<bool> afterChange = null) {
        GameObject row = AddRow(y, id);
        Ui.AddCheckboxRow(row, id, label, setting.Value, on => {
            setting.Value = on;
            if (afterChange != null) {
                afterChange(on);
            }
        });
        return y + MenuTheme.RowHeight + 2f;
    }

    private float AddSentinelEnum<T>(float y, string id, ConfigEntry<T> setting, string label,
        T sentinel, T fallback, Action<T> remember, string sentinelLabel) where T : struct, IConvertible {
        List<T> options = new List<T>();
        foreach (T value in (T[])Enum.GetValues(typeof(T))) {
            if (!EqualityComparer<T>.Default.Equals(value, sentinel)) {
                options.Add(value);
            }
        }
        if (options.Count == 0) {
            return y;
        }

        T current = setting.Value;
        bool usesSentinel = EqualityComparer<T>.Default.Equals(current, sentinel);
        T rememberedChoice = usesSentinel ? fallback : current;
        int selectedIndex = options.IndexOf(rememberedChoice);
        if (selectedIndex < 0) {
            selectedIndex = 0;
            rememberedChoice = options[selectedIndex];
        }
        if (remember != null) {
            remember(rememberedChoice);
        }

        GameObject row = AddRow(y, id);
        float controlsWidth = CycleWidth + SentinelLabelWidth + MenuTheme.CheckSize + 30f;
        Ui.RowLabel(row, label, MenuTheme.FontSizeLabel, MenuTheme.Text, MenuTheme.Padding,
            controlsWidth + MenuTheme.Padding);

        UiCycle cycle = null;
        UiCheck sentinelCheck = UiCheck.Create(row.transform, id + "_Sentinel", MenuTheme.CheckSize,
            usesSentinel, on => {
                usesSentinel = on;
                setting.Value = on ? sentinel : options[selectedIndex];
                if (cycle != null) {
                    cycle.SetInteractable(!on);
                }
            });
        Ui.PlaceRight(sentinelCheck.Root, MenuTheme.Padding + CycleWidth + SentinelLabelWidth + 10f);

        GameObject sentinelLabelGo = Ui.Create("SentinelLabel", row.transform);
        Ui.PlaceRight(sentinelLabelGo, MenuTheme.Padding + CycleWidth + 8f);
        RectTransform sentinelLabelRect = Ui.Rect(sentinelLabelGo);
        sentinelLabelRect.sizeDelta = new Vector2(SentinelLabelWidth, 24f);
        Ui.Label(sentinelLabelGo, sentinelLabel, MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleRight);

        cycle = UiCycle.Create(row.transform, id + "_Cycle", CycleWidth, MenuTheme.ControlSize,
            DescribeEnum(rememberedChoice), () => Cycle(-1), () => Cycle(1));
        Ui.PlaceRight(cycle.Root, MenuTheme.Padding);
        cycle.SetInteractable(!usesSentinel);

        void Cycle(int direction) {
            if (usesSentinel) {
                return;
            }
            selectedIndex = (selectedIndex + direction + options.Count) % options.Count;
            rememberedChoice = options[selectedIndex];
            setting.Value = rememberedChoice;
            if (remember != null) {
                remember(rememberedChoice);
            }
            cycle.SetText(DescribeEnum(setting.Value));
        }

        return y + MenuTheme.RowHeight + 2f;
    }

    private float AddSlider(float y, string id, ConfigEntry<float> setting, string label,
        float min, float max, float step) {
        float initial = Mathf.Clamp(setting.Value, min, max);
        if (setting.Value != initial) {
            setting.Value = initial;
        }

        GameObject row = AddRow(y, id);
        float width = Mathf.Clamp(contentWidth - 300f, 320f, MenuTheme.SliderWidth);
        UiSliderField slider = null;
        slider = UiSliderField.Create(row.transform, id, width, 36f, min, max, step, step, 2,
            initial, false, null, null, drag => { }, () => setting.Value = slider.Value, null);
        Ui.PlaceRight(slider.Root, MenuTheme.Padding);
        Ui.RowLabel(row, label, MenuTheme.FontSizeLabel, MenuTheme.Text, MenuTheme.Padding,
            width + MenuTheme.Padding + 12f);
        return y + MenuTheme.RowHeight + 2f;
    }

    private static string DescribeEnum<T>(T value) {
        FieldInfo field = typeof(T).GetField(value.ToString());
        DescriptionAttribute description = field == null
            ? null
            : (DescriptionAttribute)Attribute.GetCustomAttribute(field, typeof(DescriptionAttribute));
        return description != null ? description.Description : value.ToString();
    }
}
