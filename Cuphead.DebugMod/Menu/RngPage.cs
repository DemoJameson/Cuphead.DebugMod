using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using BepInEx.CupheadDebugMod.Components;
using BepInEx.CupheadDebugMod.Config;
using BepInEx.CupheadDebugMod.Rng;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>
/// The RNG page of the debug menu. Renders one card/row per spot from the catalog and
/// edits the active profile live. Layout is fully manual (no layout groups) so it behaves
/// the same on Unity 5.6 and 2017.4.
/// </summary>
internal sealed class RngPage {
    private const float Gap = RngCardUi.Gap;

    private readonly RectTransform content;
    private readonly RectTransform tabs;
    private readonly Text profileLabel;
    private readonly Text footerStatus;
    private readonly Button copyButton;
    private readonly Action<string, Level.Mode, StageLoadOptions> loadStage;
    private readonly Dictionary<string, StageLoadOptions> stageLoadOptionsByStage =
        new Dictionary<string, StageLoadOptions>(StringComparer.Ordinal);
    private CanvasGroup canvasGroup;

    private Level.Mode selectedDifficulty = Level.Mode.Normal;
    private string selectedStage;
    private PageKind currentPage = PageKind.Globals;
    private PlayerId selectedEquipmentPlayer = PlayerId.PlayerOne;
    private readonly HashSet<string> expanded = new HashSet<string>();

    private enum PageKind {
        Globals,
        Equipment,
        Stage
    }

    private Level.Mode EffectiveMode {
        get {
            Level.Mode fixedMode;
            return StageCatalog.TryGetFixedMode(SelectedStage, out fixedMode)
                ? fixedMode
                : selectedDifficulty;
        }
    }

    /// <summary>The build-time width of the spot rows (window minus sidebar), kept current
    /// by the menu root when the window resizes; fixed-width controls derive from it so
    /// they fit any aspect ratio.</summary>
    public float ContentWidth {
        get; set;
    }

    /// <summary>Slider lock toggles survive page rebuilds; keyed per control ("pool:...", "form:...").</summary>
    private readonly Dictionary<string, bool> lockStates = new Dictionary<string, bool>(StringComparer.Ordinal);
    private readonly HashSet<string> expandedForms = new HashSet<string>(StringComparer.Ordinal);

    public RngPage(RectTransform content, RectTransform tabs, Text profileLabel, Text footerStatus,
        Button copyButton, Action<string, Level.Mode, StageLoadOptions> loadStage) {
        this.content = content;
        this.tabs = tabs;
        this.profileLabel = profileLabel;
        this.footerStatus = footerStatus;
        this.copyButton = copyButton;
        this.loadStage = loadStage;

        canvasGroup = content.GetComponent<CanvasGroup>();
        if (canvasGroup == null) {
            canvasGroup = content.gameObject.AddComponent<CanvasGroup>();
        }
    }

    private StageLoadOptions GetStageLoadOptions(string stageId) {
        StageLoadOptions options;
        if (!stageLoadOptionsByStage.TryGetValue(stageId, out options)) {
            options = new StageLoadOptions();
            stageLoadOptionsByStage.Add(stageId, options);
        }
        return options;
    }

    public void Refresh() {
        UpdateProfileHeader();
        RebuildTabs();
        RebuildContent();
    }

    /// <summary>The stage (fight) this page renders; one boss per page, picked from the sidebar.</summary>
    public string SelectedStage {
        get {
            if (selectedStage == null) {
                selectedStage = RngSpots.All.Length > 0 ? RngSpots.StageOf(RngSpots.All[0].Id) : "";
            }
            return selectedStage;
        }
    }

    public bool ShowingGlobals => currentPage == PageKind.Globals;
    public bool ShowingEquipment => currentPage == PageKind.Equipment;

    /// <summary>Switches the page to another stage. Returns false when it was already shown.</summary>
    public bool SelectStage(string stageId) {
        if (currentPage == PageKind.Stage && SelectedStage == stageId) {
            return false;
        }
        currentPage = PageKind.Stage;
        selectedStage = stageId;
        Refresh();
        return true;
    }

    public bool SelectGlobals() {
        if (currentPage == PageKind.Globals) {
            return false;
        }
        currentPage = PageKind.Globals;
        Refresh();
        return true;
    }

    public bool SelectEquipment() {
        if (currentPage == PageKind.Equipment) {
            return false;
        }
        currentPage = PageKind.Equipment;
        Refresh();
        return true;
    }

    public void SelectEquipmentPlayer(PlayerId player) {
        if (selectedEquipmentPlayer == player) {
            return;
        }
        selectedEquipmentPlayer = player;
        Refresh();
    }

    /// <summary>Refreshes only the profile/footer labels (used after in-place edits).</summary>
    public void RefreshHeader() {
        UpdateProfileHeader();
    }

    /// <summary>Collapses every expanded form whose key starts with the prefix (empty prefix = all).
    /// Called when forms are toggled off so they stay collapsed when toggled back on.</summary>
    public void CollapseForms(string keyPrefix) {
        List<string> matches = new List<string>();
        foreach (string key in expandedForms) {
            if (key.StartsWith(keyPrefix, StringComparison.Ordinal)) {
                matches.Add(key);
            }
        }
        foreach (string key in matches) {
            expandedForms.Remove(key);
        }
    }

    public void CycleProfile(int direction) {
        List<string> names = new List<string>(new[] { RngProfiles.VanillaName, RngProfiles.PerfectName, RngProfiles.CustomName });
        int index = names.IndexOf(RngProfiles.ActiveName);
        if (index < 0) {
            index = 0;
        }
        index = (index + direction + names.Count) % names.Count;
        RngProfiles.SetActive(names[index]);
        Refresh();
    }

    public void CopyToCustom() {
        RngProfiles.CopyBuiltInToCustom();
        Refresh();
    }

    private void UpdateProfileHeader() {
        if (currentPage == PageKind.Globals) {
            profileLabel.text = "Globals";
            copyButton.gameObject.SetActive(false);
            footerStatus.text = "Global settings - changes save automatically";
            canvasGroup.interactable = true;
            canvasGroup.alpha = 1f;
            return;
        }
        if (currentPage == PageKind.Equipment) {
            profileLabel.text = "Equipment";
            copyButton.gameObject.SetActive(false);
            footerStatus.text = (selectedEquipmentPlayer == PlayerId.PlayerOne ? "Player 1" : "Player 2") +
                " equipment - changes save to the current save file";
            canvasGroup.interactable = true;
            canvasGroup.alpha = 1f;
            return;
        }

        RngProfile active = RngProfiles.Active;
        profileLabel.text = active != null ? active.Name : "?";

        bool builtIn = active != null && active.BuiltIn;
        copyButton.gameObject.SetActive(builtIn);

        int modified = CountModified(active);
        int formCount = 0;
        int perEventPins = CountPerEventPins(active, ref formCount);

        string status;
        if (active != null && active.Name == RngProfiles.VanillaName) {
            status = "Vanilla - everything unmodified";
        } else if (builtIn) {
            status = "read-only - Copy to Custom to edit";
        } else {
            status = modified == 0 ? "no spots modified" : modified + " spot" + (modified == 1 ? "" : "s") + " modified";
            if (formCount > 0) {
                status += ", " + formCount + " form" + (formCount == 1 ? "" : "s");
            }
        }
        if (perEventPins > 0) {
            status += " - (!) " + perEventPins + " per-event pin" + (perEventPins == 1 ? "" : "s") + " repeat one outcome";
        }
        footerStatus.text = status;

        bool readOnly = active != null && active.ReadOnly;
        canvasGroup.interactable = !readOnly;
        canvasGroup.alpha = readOnly ? 0.65f : 1f;
    }

    private static int CountModified(RngProfile profile) {
        if (profile == null) {
            return 0;
        }
        int count = 0;
        foreach (string key in profile.Spots.Keys) {
            if (RngSpots.FindByStoredKey(key) != null) {
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// Counts per-event spots configured to force one constant outcome forever (a looping
    /// pin or sequence tail, or a legacy lock). Vanilla re-rolls these per attack, so an
    /// unbroken constant is not something the unmodified game can produce - surfaced in the
    /// footer. Plain pins and non-looping sequences stay unbadged: "first value, then
    /// natural randomness" is vanilla-faithful.
    /// </summary>
    private static int CountPerEventPins(RngProfile profile, ref int formCount) {
        if (profile == null) {
            return 0;
        }

        int pins = 0;
        Level.Mode[] modes = new Level.Mode[] { Level.Mode.Easy, Level.Mode.Normal, Level.Mode.Hard };
        foreach (RngSpot spot in RngSpots.All) {
            if (!spot.PerEvent || spot.OncePerFight) {
                continue;
            }
            foreach (Level.Mode mode in modes) {
                if (!spot.IsAvailable(mode)) {
                    continue; // per-difficulty variants only count for their own difficulty
                }
                RngSpotConfig config;
                if (profile.Spots.TryGetValue(spot.Key(mode), out config) && config != null && config.IsConstantRepeat) {
                    pins++;
                }
            }
        }

        foreach (RngFormSet set in profile.FormSets.Values) {
            if (!set.Enabled) {
                continue;
            }
            foreach (RngForm form in set.Forms) {
                if (!form.Enabled) {
                    continue;
                }
                foreach (string assignmentKey in form.Assignments.Keys) {
                    RngSpot spot = RngSpots.FindByStoredKey(assignmentKey);
                    if (spot != null && spot.PerEvent) {
                        pins++;
                    }
                }
                formCount++;
            }
        }
        return pins;
    }

    private void RebuildContent() {
        float scrollY = content.anchoredPosition.y;

        // a page rebuild destroys the hovered control; drop its tooltip with it
        UiTooltip.Hide();

        for (int i = content.childCount - 1; i >= 0; i--) {
            UnityEngine.Object.DestroyImmediate(content.GetChild(i).gameObject);
        }

        float y = 0f;
        if (currentPage == PageKind.Globals) {
            GlobalSettingsPage globals = new GlobalSettingsPage(content, ContentWidth, on => {
                RngState.ResetSession();
                if (!on) {
                    CollapseForms("");
                }
                Refresh();
            });
            y = globals.Build();
            content.sizeDelta = new Vector2(0f, y + 12f);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrollY, 0f, Mathf.Max(0f, content.sizeDelta.y)));
            return;
        }
        if (currentPage == PageKind.Equipment) {
            EquipmentPage equipment = new EquipmentPage(content, ContentWidth, selectedEquipmentPlayer, Refresh);
            y = equipment.Build();
            content.sizeDelta = new Vector2(0f, y + 12f);
            content.anchoredPosition = Vector2.zero;
            return;
        }

        // one stage per page: the stage band doubles as the page header and hosts the
        // stage's Forms strip in advanced mode
        bool hasRngSpots = HasRngSpots(SelectedStage);
        StageDefinition selectedDefinition;
        bool hasStageOptions = StageCatalog.TryGet(SelectedStage, out selectedDefinition) &&
            selectedDefinition.OptionsKind != StageOptionsKind.None;
        y = AddStage(y, SelectedStage, StageCatalog.Label(SelectedStage), hasRngSpots);
        if (!hasRngSpots) {
            if (!hasStageOptions) {
                y = AddNote(y, "No additional options for this scene.");
            }
            content.sizeDelta = new Vector2(0f, y + 12f);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrollY, 0f, Mathf.Max(0f, content.sizeDelta.y)));
            return;
        }

        string lastGroup = null;
        bool advanced = Settings.EnablePatternForms.Value;
        Level.Mode mode = EffectiveMode;
        foreach (RngSpot spot in RngSpots.All) {
            if (RngSpots.PageOf(spot.Id) != SelectedStage) {
                continue;
            }
            if (!spot.IsAvailable(mode)) {
                continue;
            }

            RngOption[] options = spot.Options != null ? spot.Options(mode) : null;
            if (options != null && options.Length < 2 && string.IsNullOrEmpty(spot.CompoundWith)) {
                continue; // nothing meaningful to control on this difficulty
            }

            if (spot.Group != lastGroup) {
                y = AddPhaseRow(y, spot.Group);
                lastGroup = spot.Group;
            }

            if (advanced) {
                // advanced mode works entirely on forms; every spot is edited inside them
                continue;
            }

            if (spot.CompoundSecondary && spot.UiFor(mode) != RngUi.Radio) {
                continue; // edited inside its primary's compound card
            }

            y = AddSpotCard(y, spot, options);

            if (spot.Id == RngSpots.BaronessMiniboss3) {
                y = AddMinibossDuplicateWarning(y);
            }
        }

        y = AddNote(y, "Hover over the badge on each card to see how its randomness works.");

        content.sizeDelta = new Vector2(0f, y + 12f);
        content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scrollY, 0f, Mathf.Max(0f, content.sizeDelta.y)));
    }

    /// <summary>Warning row under the miniboss cards: forcing the same miniboss into
    /// several slots (or configuring pick pools that overlap on one miniboss) is possible
    /// but not something vanilla's without-replacement pick can produce.</summary>
    private float AddMinibossDuplicateWarning(float y) {
        List<int>[] pools = new List<int>[3];
        Level.Mode mode = EffectiveMode;
        for (int i = 0; i < 3; i++) {
            pools[i] = new List<int>();
            RngSpot spot = RngSpots.FindForMode(i == 0 ? RngSpots.BaronessMiniboss1 : i == 1 ? RngSpots.BaronessMiniboss2 : RngSpots.BaronessMiniboss3, mode);
            RngProfile profile = RngProfiles.Active;
            RngSpotConfig config = profile != null ? profile.GetSpot(spot.Key(mode)) : null;
            if (config != null) {
                foreach (RngPoolEntry entry in config.Pool) {
                    pools[i].Add(entry.IntValue);
                }
            }
        }

        bool duplicate = false;
        for (int i = 0; i < 3 && !duplicate; i++) {
            for (int j = i + 1; j < 3; j++) {
                foreach (int value in pools[i]) {
                    if (pools[j].Contains(value)) {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate) {
                    break;
                }
            }
        }
        if (!duplicate) {
            return y;
        }

        GameObject warningRow = Ui.Row(content, "Baroness_DuplicateWarning", MenuTheme.CardBg, y, 40f);
        Ui.RowLabel(warningRow, "(!) The same miniboss is forced into more than one slot - vanilla never repeats a miniboss within a fight.", MenuTheme.FontSizeSmall, MenuTheme.Warning, 40f, 0f);
        return y + 40f + 2f;
    }

    private bool HasRngSpots(string stageId) {
        foreach (RngSpot spot in RngSpots.All) {
            if (RngSpots.PageOf(spot.Id) == stageId) {
                return true;
            }
        }
        return false;
    }

    private float AddStage(float y, string stageId, string stageLabel, bool showForms) {
        GameObject titleRow = Ui.Row(content, "Section_" + stageId, MenuTheme.SectionBg, y, MenuTheme.SectionHeight);
        Ui.RowLabel(titleRow, stageLabel, MenuTheme.FontSizeLabel, MenuTheme.WindowBg, MenuTheme.Padding, 0f);
        y += MenuTheme.SectionHeight + Gap;

        if (showForms && Settings.EnablePatternForms.Value) {
            FormSetCard card = new FormSetCard(this, RngSpots.StageOfPage(stageId), EffectiveMode);
            y = card.Build(content, y);
        }
        return y;
    }

    private float AddPhaseRow(float y, string label) {
        GameObject row = Ui.Row(content, "Phase_" + label, MenuTheme.WindowBg, y, 32f);
        Ui.RowLabel(row, label, MenuTheme.FontSizeSmall, MenuTheme.TextDim, MenuTheme.Padding, 0f);
        return y + 32f + 2f;
    }

    private void RebuildTabs() {
        for (int i = tabs.childCount - 1; i >= 0; i--) {
            UnityEngine.Object.DestroyImmediate(tabs.GetChild(i).gameObject);
        }

        GameObject row = Ui.Row(tabs, "Tabs", MenuTheme.WindowBg, 0f, MenuTheme.DifficultyTabsHeight - Gap);
        if (currentPage == PageKind.Globals) {
            Ui.RowLabel(row, "Globals", MenuTheme.FontSizeLabel, MenuTheme.Text,
                MenuTheme.Padding, MenuTheme.Padding);
            return;
        }
        if (currentPage == PageKind.Equipment) {
            Ui.RowLabel(row, "Equipment", MenuTheme.FontSizeLabel, MenuTheme.Text,
                MenuTheme.Padding, 260f);
            float equipmentRight = MenuTheme.Padding;
            AddEquipmentPlayerTab(row, "Player 2", PlayerId.PlayerTwo, ref equipmentRight);
            AddEquipmentPlayerTab(row, "Player 1", PlayerId.PlayerOne, ref equipmentRight);
            return;
        }

        float right = MenuTheme.Padding;
        StageDefinition stage;
        bool hasStage = StageCatalog.TryGet(SelectedStage, out stage);
        bool fixedDifficulty = StageCatalog.TryGetFixedMode(SelectedStage, out _);
        AddTabButton(row, "Expert", Level.Mode.Hard, ref right, enabled: !fixedDifficulty);
        AddTabButton(row, "Regular", Level.Mode.Normal, ref right, enabled: !fixedDifficulty);
        AddTabButton(row, "Simple", Level.Mode.Easy, ref right, enabled: !fixedDifficulty);
        StageLoadOptions options = GetStageLoadOptions(SelectedStage);
        AddLoadBossButton(row, ref right, options);

        if (hasStage && stage.DicePalace) {
            DicePalaceLoadOptions diceOptions = options.DicePalace;
            AddCompactTicker(row, "DiceSuper", "Super", 48f, 0f, 50f, 5f, 2,
                diceOptions.SuperMeter, ticker => {
                    diceOptions.SuperMeter = ticker.Value;
                    ticker.SetValue(diceOptions.SuperMeter);
                }, ref right);
            AddCompactTicker(row, "DiceHP", "HP", 28f, 1f, 9f, 1f, 0,
                diceOptions.Health, ticker => {
                    diceOptions.Health = Mathf.RoundToInt(ticker.Value);
                    ticker.SetValue(diceOptions.Health);
                }, ref right);
            if (SelectedStage == RngSpots.DiceMainPage) {
                AddStartingSpotCycle(row, ref right, diceOptions);
            }
        } else if (hasStage && stage.OptionsKind == StageOptionsKind.DiceGate) {
            AddDiceGateControls(row, ref right, options.DiceGate);
        } else if (hasStage && stage.OptionsKind == StageOptionsKind.Scoreboard) {
            AddScoreboardControls(row, ref right, options.Scoreboard);
        }
    }

    private void AddEquipmentPlayerTab(GameObject row, string label, PlayerId player, ref float right) {
        const float width = 120f;
        const float gap = 12f;
        GameObject buttonGo = Ui.Create("EquipmentPlayer_" + player, row.transform);
        RectTransform rect = Ui.Rect(buttonGo);
        rect.anchorMin = new Vector2(1f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-right, 0f);
        rect.sizeDelta = new Vector2(width, 36f);
        right += width + gap;

        bool selected = selectedEquipmentPlayer == player;
        Ui.MakeButton(buttonGo, () => SelectEquipmentPlayer(player),
            selected ? MenuTheme.Accent : MenuTheme.ButtonBg);
        GameObject textGo = Ui.Create("Label", buttonGo.transform);
        Ui.Stretch(textGo);
        Ui.Label(textGo, label, MenuTheme.FontSizeButton,
            selected ? MenuTheme.WindowBg : MenuTheme.Text, TextAnchor.MiddleCenter);
    }

    private void AddLoadBossButton(GameObject row, ref float right, StageLoadOptions options, float gap = 14f) {
        string stageId = SelectedStage;
        GameObject buttonGo = Ui.TextButton(row.transform, "LoadStage", "Load Stage",
            MenuTheme.LoadBossButtonWidth, 36f, () => loadStage(stageId, EffectiveMode, options), MenuTheme.FontSizeButton);
        RectTransform rt = Ui.Rect(buttonGo);
        rt.anchorMin = new Vector2(1f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-right, 0f);
        right += MenuTheme.LoadBossButtonWidth + gap;
    }

    private void AddCompactTicker(GameObject row, string name, string label, float labelWidth,
        float min, float max, float step, int decimals, float initial, Action<UiSliderField> onCommit,
        ref float right) {
        GameObject labelGo = Ui.Create(name + "Label", row.transform);
        Ui.PlaceRight(labelGo, right);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.sizeDelta = new Vector2(labelWidth, 24f);
        Ui.Label(labelGo, label, MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleRight);

        UiSliderField ticker = null;
        ticker = UiSliderField.Create(row.transform, name, 80f, 36f, min, max, step, step,
            decimals, initial, false, null, null, null, () => onCommit(ticker), null, false);
        Ui.PlaceRight(ticker.Root, right + labelWidth + 2f);
        right += labelWidth + 2f + 80f + 2f;
    }

    private UiCycle AddLabeledCycle(GameObject row, string name, string label, float labelWidth,
        float width, float height, string initialText, Action onPrev, Action onNext, ref float right) {
        GameObject labelGo = Ui.Create(name + "Label", row.transform);
        Ui.PlaceRight(labelGo, right);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.sizeDelta = new Vector2(labelWidth, 24f);
        Ui.Label(labelGo, label, MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleRight);

        UiCycle cycle = UiCycle.Create(row.transform, name, width, height, initialText, onPrev, onNext);
        Ui.PlaceRight(cycle.Root, right + labelWidth + 2f);
        right += labelWidth + 2f + width + 2f;
        return cycle;
    }

    private void AddDiceGateControls(GameObject row, ref float right, DiceGateLoadOptions options) {
        string[] passages = { "Blocked", "Open" };
        int passage = options.Passage == DiceGatePassage.Open ? 1 : 0;
        UiCycle passageCycle = null;
        passageCycle = AddLabeledCycle(row, "DiceGatePassage", "Passage", 72f, 175f, 36f,
            passages[passage], () => CyclePassage(-1), () => CyclePassage(1), ref right);

        string[] locations = { "Isle 1", "Isle 2" };
        int location = options.Location == DiceGateLocation.Isle2 ? 1 : 0;
        UiCycle locationCycle = null;
        locationCycle = AddLabeledCycle(row, "DiceGateLocation", "Location", 78f, 175f, 36f,
            locations[location], () => CycleLocation(-1), () => CycleLocation(1), ref right);

        void CyclePassage(int direction) {
            passage = (passage + direction + passages.Length) % passages.Length;
            options.Passage = passage == 1 ? DiceGatePassage.Open : DiceGatePassage.Blocked;
            passageCycle.SetText(passages[passage]);
        }

        void CycleLocation(int direction) {
            location = (location + direction + locations.Length) % locations.Length;
            options.Location = location == 1 ? DiceGateLocation.Isle2 : DiceGateLocation.Isle1;
            locationCycle.SetText(locations[location]);
        }
    }

    private void AddScoreboardControls(GameObject row, ref float right, WinScreenLoadOptions options) {
        UiCheck newBest = UiCheck.Create(row.transform, "ScoreboardNewBest", 20f, options.NewBest,
            value => { options.NewBest = value; });
        Ui.PlaceRight(newBest.Root, right + 54f);
        GameObject newBestLabelGo = Ui.Create("ScoreboardNewBestLabel", row.transform);
        Ui.PlaceRight(newBestLabelGo, right);
        RectTransform newBestLabelRect = Ui.Rect(newBestLabelGo);
        newBestLabelRect.sizeDelta = new Vector2(50f, 24f);
        Ui.Label(newBestLabelGo, "New Best", MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleLeft);
        right += 24f + 50f + 2f;

        AddScoreboardTicker(row, "ScoreboardCoins", "Coin", 0f, 5f, options.GoldCoin,
            value => { options.GoldCoin = value; }, ref right);
        AddScoreboardTicker(row, "ScoreboardSuper", "Super", 0f, 99f, options.SuperMeter,
            value => { options.SuperMeter = value; }, ref right);
        AddScoreboardTicker(row, "ScoreboardParries", "Parries", 0f, 99f, options.Parries,
            value => { options.Parries = value; }, ref right);
        AddScoreboardTicker(row, "ScoreboardHP", "HP", 0f, 3f, options.Health,
            value => { options.Health = value; }, ref right);
        AddScoreboardTicker(row, "ScoreboardTime", "Time", 0f, 999f, options.Time,
            value => { options.Time = value; }, ref right);

        string[] variants = { "Boss", "Run & Gun" };
        int variant = options.Variant == WinScreenVariant.RunNGun ? 1 : 0;
        UiCycle variantCycle = null;
        variantCycle = AddLabeledCycle(row, "ScoreboardVariant", "Type", 42f, 144f, 28f,
            variants[variant], () => CycleVariant(-1), () => CycleVariant(1), ref right);

        void CycleVariant(int direction) {
            variant = (variant + direction + variants.Length) % variants.Length;
            options.Variant = variant == 1 ? WinScreenVariant.RunNGun : WinScreenVariant.Boss;
            variantCycle.SetText(variants[variant]);
        }
    }

    private void AddScoreboardTicker(GameObject row, string name, string label,
        float min, float max, int initial, Action<int> onCommit, ref float right) {
        const float width = 54f;
        GameObject group = Ui.Create(name + "Group", row.transform);
        Ui.PlaceRight(group, right);
        RectTransform groupRect = Ui.Rect(group);
        groupRect.sizeDelta = new Vector2(width, 46f);

        UiSliderField ticker = null;
        ticker = UiSliderField.Create(group.transform, name, width, 28f, min, max, 1f, 1f,
            0, initial, false, null, null, null, () => {
                int value = Mathf.RoundToInt(ticker.Value);
                onCommit(value);
                ticker.SetValue(value);
            }, null, showTrack: false, compact: true);
        RectTransform tickerRect = Ui.Rect(ticker.Root);
        tickerRect.anchorMin = new Vector2(1f, 0.5f);
        tickerRect.anchorMax = new Vector2(1f, 0.5f);
        tickerRect.pivot = new Vector2(1f, 0.5f);
        tickerRect.anchoredPosition = new Vector2(0f, 8f);

        GameObject labelGo = Ui.Create(name + "Label", group.transform);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.anchorMin = new Vector2(0.5f, 0.5f);
        labelRect.anchorMax = new Vector2(0.5f, 0.5f);
        labelRect.pivot = new Vector2(0.5f, 0.5f);
        labelRect.sizeDelta = new Vector2(width, 14f);
        labelRect.anchoredPosition = new Vector2(0f, -14f);
        Ui.Label(labelGo, label, MenuTheme.FontSizeTiny, MenuTheme.TextDim, TextAnchor.MiddleCenter);
        right += width + 4f;
    }

    private void AddStartingSpotCycle(GameObject row, ref float right, DicePalaceLoadOptions options) {
        const float labelWidth = 44f;
        int selected = options.StartingSpace;
        GameObject labelGo = Ui.Create("DiceSpotLabel", row.transform);
        Ui.PlaceRight(labelGo, right);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.sizeDelta = new Vector2(labelWidth, 24f);
        Ui.Label(labelGo, "Spot", MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleRight);

        UiCycle cycle = null;
        cycle = UiCycle.Create(row.transform, "DiceStartingSpot", 200f, 36f,
            DicePalaceLoadOptions.StartingSpaceLabels[selected], () => Cycle(-1), () => Cycle(1));
        Ui.PlaceRight(cycle.Root, right + labelWidth + 4f);
        right += labelWidth + 4f + 200f + 8f;

        void Cycle(int direction) {
            selected = (selected + direction + DicePalaceLoadOptions.StartingSpaceLabels.Length) %
                DicePalaceLoadOptions.StartingSpaceLabels.Length;
            options.StartingSpace = selected;
            cycle.SetText(DicePalaceLoadOptions.StartingSpaceLabels[selected]);
        }
    }

    private void AddTabButton(GameObject row, string label, Level.Mode mode, ref float right,
        float width = 104f, float gap = 12f, bool enabled = true) {
        GameObject buttonGo = Ui.Create("Tab_" + label, row.transform);
        RectTransform rt = Ui.Rect(buttonGo);
        rt.anchorMin = new Vector2(1f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-right, 0f);
        rt.sizeDelta = new Vector2(width, 36f);
        right += width + gap;

        bool selected = enabled && selectedDifficulty == mode;
        if (enabled) {
            Ui.MakeButton(buttonGo, () => {
                selectedDifficulty = mode;
                Refresh();
            }, selected ? MenuTheme.Accent : MenuTheme.ButtonBg);
        } else {
            Ui.Panel(buttonGo, MenuTheme.DisabledButtonBg);
        }

        GameObject textGo = Ui.Create("Label", buttonGo.transform);
        Ui.Stretch(textGo);
        Color labelColor = !enabled ? MenuTheme.TextDim : selected ? MenuTheme.WindowBg : MenuTheme.Text;
        Ui.Label(textGo, label, MenuTheme.FontSizeButton, labelColor, TextAnchor.MiddleCenter);
    }

    private float AddNote(float y, string text) {
        GameObject row = Ui.Row(content, "Note", MenuTheme.WindowBg, y, 52f);
        Ui.RowLabel(row, text, MenuTheme.FontSizeSmall, MenuTheme.TextDim, MenuTheme.Padding, 0f);
        return y + 52f + Gap;
    }


    // ------------------------------------------------------------------
    // Spot editor dispatch
    // ------------------------------------------------------------------

    private float AddSpotCard(float y, RngSpot spot, RngOption[] options) {
        Level.Mode mode = EffectiveMode;
        return BuildSpotEditor(content, y, spot, options, spot.Id,
            s => new PatternCard.SpotBinding(s, mode),
            s => new SpotIntBackend(s, mode),
            s => new SpotFloatBackend(s, mode));
    }

    /// <summary>Builds any spot editor against either the simple profile or a form.
    /// Adding a new editor shape is a single change here and immediately works in both modes.</summary>
    private float BuildSpotEditor(RectTransform content, float y, RngSpot spot, RngOption[] options, string expansionKey,
        Func<RngSpot, PatternCard.Binding> binding,
        Func<RngSpot, IntSequenceBackend> intBackend,
        Func<RngSpot, FloatSequenceBackend> floatBackend) {
        Level.Mode mode = EffectiveMode;
        if (!string.IsNullOrEmpty(spot.CompoundWith)) {
            RngSpot secondary = RngSpots.FindForMode(spot.CompoundWith, mode);
            if (secondary != null && secondary.UiFor(mode) == RngUi.Radio) {
                return y; // the paired index renders standalone below
            }
            if (spot.UiFor(mode) == RngUi.IndexedPattern) {
                IndexedPatternCard card = new IndexedPatternCard(this, spot, secondary, mode,
                    secondary.Label, options, secondary.Options(mode),
                    binding(spot), binding(secondary), intBackend(spot), intBackend(secondary),
                    expansionKey);
                return card.Build(content, y);
            }
            if (spot.UiFor(mode) == RngUi.SequenceCompound || (spot.UiFor(mode) == RngUi.Derived && spot.PerEvent)) {
                CompoundSequenceCard card = new CompoundSequenceCard(this, spot, secondary, mode,
                    intBackend(spot), intBackend(secondary), options, spot.CompoundStartOptions,
                    expansionKey);
                return card.Build(content, y);
            }
            CompoundCard compound = new CompoundCard(this, spot, mode, options,
                binding(spot), binding(secondary), spot.CompoundStartOptions,
                spot.CompoundPrimaryLabel ?? "Pattern",
                spot.CompoundSecondaryLabel ?? "Start at", expansionKey);
            return compound.Build(content, y);
        }
        if (spot.Shape == RngShape.Float) {
            FloatCard floatCard = new FloatCard(this, spot, mode, floatBackend(spot), expansionKey);
            return floatCard.Build(content, y);
        }
        IntSequenceBackend sequenceBackend = SupportsSequences(spot, mode) ? intBackend(spot) : null;
        PatternCard patternCard = new PatternCard(this, spot, options, mode,
            binding(spot), sequenceBackend, expansionKey);
        return patternCard.Build(content, y);
    }

    private static bool SupportsSequences(RngSpot spot, Level.Mode mode) {
        if (spot.UiFor(mode) == RngUi.Radio) {
            return false;
        }
        return spot.PerEvent && spot.Shape == RngShape.Choice;
    }

    // ------------------------------------------------------------------
    // Pattern cards
    // ------------------------------------------------------------------
    /// <summary>
    /// The pattern-spot UI shared by both modes: random by default, or one forced value.
    /// Options are always clickable - selecting one pins it (in simple mode via the spot's
    /// profile config, inside a form via that form's assignment), unselecting it goes back
    /// to random - so the interaction is identical everywhere.
    /// </summary>
    private sealed class PatternCard {
        private readonly RngPage page;
        private readonly RngSpot spot;
        private readonly RngOption[] options;
        private readonly Level.Mode mode;
        private readonly Binding binding;
        private readonly string expansionKey;
        private readonly IntSequenceBackend sequenceBackend;

        /// <summary>Where the card's selection is stored: the spot config, or a form assignment.</summary>
        public abstract class Binding {
            public abstract bool IsConfigured();
            public abstract int Selected();
            public abstract void Set(int index);
        }

        public sealed class SpotBinding : Binding {
            private readonly RngSpot spot;
            private readonly Level.Mode mode;

            public SpotBinding(RngSpot spot, Level.Mode mode) {
                this.spot = spot;
                this.mode = mode;
            }

            public override bool IsConfigured() {
                return RngProfiles.GetSpotConfig(spot, mode) != null;
            }

            public override int Selected() {
                RngSpotConfig config = RngProfiles.GetSpotConfig(spot, mode);
                if (config == null || config.Pool.Count == 0) {
                    return -1;
                }
                return config.Pool[0].IntValue;
            }

            public override void Set(int index) {
                if (index < 0) {
                    RngProfiles.ClearSpot(spot, mode);
                } else {
                    RngProfiles.SetStartPool(spot, mode, new List<RngPoolEntry> { new RngPoolEntry(index, 1f) });
                }
            }
        }

        public sealed class FormBinding : Binding {
            private readonly string stageId;
            private readonly Level.Mode mode;
            private readonly int formIndex;
            private readonly RngSpot spot;

            public FormBinding(string stageId, Level.Mode mode, int formIndex, RngSpot spot) {
                this.stageId = stageId;
                this.mode = mode;
                this.formIndex = formIndex;
                this.spot = spot;
            }

            public override bool IsConfigured() {
                RngForm form = Form();
                return form != null && form.Assignments.ContainsKey(spot.Key(mode));
            }

            public override int Selected() {
                RngForm form = Form();
                if (form == null) {
                    return -1;
                }
                RngFormValue value;
                if (!form.Assignments.TryGetValue(spot.Key(mode), out value) || value.IsFloat) {
                    return -1;
                }
                return value.IntValue;
            }

            public override void Set(int index) {
                RngProfiles.SetFormAssignment(stageId, mode, formIndex, spot.Key(mode), index < 0 ? (RngFormValue?)null : RngFormValue.Int(index));
            }

            private RngForm Form() {
                RngFormSet set = RngProfiles.GetFormSet(stageId, mode);
                if (set == null || formIndex < 0 || formIndex >= set.Forms.Count) {
                    return null;
                }
                return set.Forms[formIndex];
            }
        }

        public PatternCard(RngPage page, RngSpot spot, RngOption[] options, Level.Mode mode, Binding binding, IntSequenceBackend sequenceBackend, string expansionKey) {
            this.page = page;
            this.spot = spot;
            this.options = options;
            this.mode = mode;
            this.binding = binding;
            this.sequenceBackend = sequenceBackend;
            this.expansionKey = expansionKey;
        }

        /// <summary>Per-event choice spots use the per-attack editor (cycler + Random
        /// checkbox + plan steps); the backend decides where everything is stored (spot
        /// config in simple mode, the form itself in forms). Once-per-fight picks use the
        /// same cycler but get no plan steps - their single roll never reaches them.</summary>
        private bool SupportsSequence {
                    get { return SupportsSequences(spot, mode) && sequenceBackend != null; }
        }

        private bool SupportsPlan {
                    get { return SupportsSequence && !spot.OncePerFight; }
        }

        public float Build(RectTransform content, float y) {
            bool isConfigured = SupportsSequence ? sequenceBackend.IsConfigured() : binding.IsConfigured();
            y = RngCardUi.Begin(content, page.expanded, expansionKey, y, spot, isConfigured,
                page.Refresh,
                SupportsPlan ? (Action)(() => SequenceUi.AppendChoiceStep(sequenceBackend, options, page.Refresh)) : null,
                hint: spot.Hint);

            if (!page.expanded.Contains(expansionKey)) {
                return y;
            }

            if (SupportsSequence) {
                if (spot.RadioPlan) {
                    // the radio-plan style: every round's start is picked from a
                    // collapsible radio list that shows the whole cycle order
                    y = BuildRadioPlan(content, y);
                } else {
                    // the per-attack editor: the standing value, the plan steps after it, and
                    // the option pips - no radio list, this spot is rolled independently
                    y = SequenceUi.BuildChoiceStanding(content, "Card_" + expansionKey, 0, sequenceBackend, options, page.Refresh, y, !spot.OncePerFight, spot.StepMaxIndex);
                    if (SupportsPlan) {
                        y = SequenceUi.BuildChoiceSteps(content, "Card_" + expansionKey, 0, sequenceBackend, options, page.Refresh, y, spot.StepMaxIndex);
                    }
                    if (spot.PasteSteps && SupportsPlan) {
                        y = SequenceUi.BuildPasteRow(content, "Card_" + expansionKey, spot, sequenceBackend, options, page.Refresh, y);
                        y = AddRepeatFallbackWarning(content, y);
                    }
                }
            } else {
                y = BuildRadioBody(content, isConfigured, y);
            }

            return y + Gap;
        }

        /// <summary>Warning row under the platform rows: a repeating 3 reaches rows with
        /// only 3 platforms, where the mod falls back to the 3rd platform instead.</summary>
        private float AddRepeatFallbackWarning(RectTransform content, float y) {
            if (!sequenceBackend.GetLoop()) {
                return y;
            }
            int repeatValue = -1;
            List<int> steps = sequenceBackend.GetSteps();
            if (steps.Count > 0) {
                repeatValue = steps[steps.Count - 1];
            } else if (sequenceBackend.HasPin()) {
                repeatValue = sequenceBackend.GetPin();
            }
            if (repeatValue != 3) {
                return y;
            }
            GameObject warningRow = Ui.Row(content, "Card_" + expansionKey + "_RepeatWarning", MenuTheme.CardBg, y, 40f);
            Ui.RowLabel(warningRow, "(!) The repeating value 3 reaches rows with only 3 platforms - there the mod will alternate and use the 3rd platform (2) instead.", MenuTheme.FontSizeSmall, MenuTheme.Warning, 40f, 0f);
            return y + 40f + 2f;
        }

        /// <summary>The radio-plan editor for per-event spots whose rounds pick a start
        /// inside a fixed cycle (Goopy's jump pattern): the standing round plus every plan
        /// step is a collapsible radio list over the cycle, so the order stays visible
        /// while the plan stays compact.</summary>
        private float BuildRadioPlan(RectTransform content, float y) {
            int blockCount = 1 + sequenceBackend.GetSteps().Count;
            for (int block = 0; block < blockCount; block++) {
                bool isLast = block == blockCount - 1;
                string blockKey = expansionKey + "_r" + block;
                bool expanded = page.expanded.Contains(blockKey);
                int value = block == 0 ? (sequenceBackend.HasPin() ? sequenceBackend.GetPin() : -1) : StepAt(block - 1);
                int captured = block;

                Color background = block % 2 == 0 ? MenuTheme.RowBg : MenuTheme.RowBgAlt;
                string summary = value >= 0 && value < options.Length ? options[value].Label : "Random";
                y = RngCardUi.BuildBlockHeader(content, blockKey, y, background, expanded,
                    (block == 0 ? "Every round: " : "Round " + (block + 1) + ": ") + summary,
                    value < 0, isLast, sequenceBackend.GetLoop(),
                    () => {
                        if (page.expanded.Contains(blockKey)) {
                            page.expanded.Remove(blockKey);
                        } else {
                            page.expanded.Add(blockKey);
                        }
                        page.Refresh();
                    },
                    on => {
                        sequenceBackend.Write(sequenceBackend.HasPin() ? sequenceBackend.GetPin() : (int?)null,
                            sequenceBackend.GetSteps(), on);
                        page.Refresh();
                    },
                    block > 0, () => RemoveRadioBlock(captured));

                if (!expanded) {
                    continue;
                }

                // the cycle as a radio list: "Random" plus one row per entry in order
                y = RngCardUi.AddRadioRow(content, blockKey, 0, "Random", -1, value, picked => SetRadioBlock(captured, picked), y);
                y = RngCardUi.AddRadioOptions(content, blockKey, options, value, picked => SetRadioBlock(captured, picked), y);
                y += 4f;
            }

            return y;
        }

        private int StepAt(int index) {
            List<int> steps = sequenceBackend.GetSteps();
            return index < steps.Count ? steps[index] : -1;
        }

        private void SetRadioBlock(int block, int value) {
            if (block == 0) {
                sequenceBackend.Write(value < 0 ? (int?)null : value, sequenceBackend.GetSteps(), sequenceBackend.GetLoop());
            } else {
                List<int> steps = sequenceBackend.GetSteps();
                int index = block - 1;
                while (steps.Count <= index) {
                    steps.Add(-1);
                }
                steps[index] = value;
                sequenceBackend.Write(sequenceBackend.HasPin() ? sequenceBackend.GetPin() : (int?)null, steps, sequenceBackend.GetLoop());
            }
            page.Refresh();
        }

        private void RemoveRadioBlock(int block) {
            if (block <= 0) {
                return;
            }
            List<int> steps = sequenceBackend.GetSteps();
            int index = block - 1;
            if (index < steps.Count) {
                steps.RemoveAt(index);
            }
            sequenceBackend.Write(sequenceBackend.HasPin() ? sequenceBackend.GetPin() : (int?)null, steps, sequenceBackend.GetLoop());

            int blockCount = 1 + steps.Count;
            for (int j = block + 1; j <= blockCount; j++) {
                string oldKey = expansionKey + "_r" + j;
                if (page.expanded.Contains(oldKey)) {
                    page.expanded.Remove(oldKey);
                    page.expanded.Add(expansionKey + "_r" + (j - 1));
                }
            }
            page.expanded.Remove(expansionKey + "_r" + blockCount);
            page.Refresh();
        }

        /// <summary>The start-position editor: options as radio rows - selecting one pins
        /// it, unselecting goes back to random. Display-only rows (not selectable) render
        /// grayed out.</summary>
        private float BuildRadioBody(RectTransform content, bool isConfigured, float y) {
            int selected = binding.Selected();
            if (selected >= options.Length) {
                selected = options.Length - 1;
            }

            if (!isConfigured) {
                GameObject randomRow = Ui.Row(content, "Card_" + expansionKey + "_RandomNote", MenuTheme.RowBg, y, 28f);
                Ui.RowLabel(randomRow, "Random - the game picks naturally", MenuTheme.FontSizeSmall, MenuTheme.TextDim, 40f, 0f);
                y += 28f;
            }

            y = RngCardUi.AddRadioOptions(content, expansionKey, options, selected, picked => {
                binding.Set(picked);
                page.Refresh();
            }, y, false);

            return y;
        }
    }

    /// <summary>
    /// The float-spot card: the value list lives on its own rows under an expandable
    /// header, mirroring the pattern cards. The first value and every sequence step carry
    /// the same Random checkbox (checked = that occurrence rolls naturally), and the spot
    /// counts as active while at least one value in the list is not random.
    /// </summary>
    private sealed class FloatCard {
        private readonly RngPage page;
        private readonly RngSpot spot;
        private readonly Level.Mode mode;
        private readonly FloatSequenceBackend backend;
        private readonly string expansionKey;

        public FloatCard(RngPage page, RngSpot spot, Level.Mode mode, FloatSequenceBackend backend, string expansionKey) {
            this.page = page;
            this.spot = spot;
            this.mode = mode;
            this.backend = backend;
            this.expansionKey = expansionKey;
        }

        public float Build(RectTransform content, float y) {
            RngFloatRange range = spot.FloatRange(mode);
            bool isConfigured = IsConfigured();
            y = RngCardUi.Begin(content, page.expanded, expansionKey, y, spot, isConfigured,
                page.Refresh, () => SequenceUi.AppendFloatStep(backend, range, page.Refresh),
                hint: spot.Hint);
            if (!page.expanded.Contains(expansionKey)) {
                return y;
            }

            y = SequenceUi.BuildFloatFirstRow(content, "Card_" + expansionKey, 0, backend, range, page.Refresh, y, page.ContentWidth);
            y = SequenceUi.BuildFloatSteps(content, "Card_" + expansionKey, 0, backend, range, page.Refresh, y, page.ContentWidth);

            return y + Gap;
        }

        /// <summary>Active while at least one value in the list is not the random sentinel.</summary>
        private bool IsConfigured() {
            foreach (float value in backend.GetValues()) {
                if (!RngProfiles.IsRandomFloat(value)) {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Compound card for a spot whose value is an ordered list plus a "which attack comes
    /// first" pick inside it (the pitchfork). Group 1 pins which order (or leaves it to the
    /// game); group 2 pins the first attack, with its options derived from the chosen
    /// order. The second group only unlocks once an order is pinned, and switching to an
    /// order that does not contain the pinned attack resets it to random.
    /// </summary>
    private sealed class CompoundCard {
        private readonly RngPage page;
        private readonly RngSpot primary;
        private readonly Level.Mode mode;
        private readonly PatternCard.Binding orderBinding;
        private readonly PatternCard.Binding typeBinding;
        private readonly RngOption[] orderOptions;
        private readonly Func<Level.Mode, int, RngOption[]> typeOptionsFor;
        private readonly string primaryGroupLabel;
        private readonly string secondaryGroupLabel;
        private readonly string expansionKey;

        public CompoundCard(RngPage page, RngSpot primary, Level.Mode mode, RngOption[] orderOptions, PatternCard.Binding orderBinding, PatternCard.Binding typeBinding, Func<Level.Mode, int, RngOption[]> typeOptionsFor, string primaryGroupLabel, string secondaryGroupLabel, string expansionKey) {
            this.page = page;
            this.primary = primary;
            this.mode = mode;
            this.orderBinding = orderBinding;
            this.typeBinding = typeBinding;
            this.orderOptions = orderOptions;
            this.typeOptionsFor = typeOptionsFor;
            this.primaryGroupLabel = primaryGroupLabel;
            this.secondaryGroupLabel = secondaryGroupLabel;
            this.expansionKey = expansionKey;
        }

        public float Build(RectTransform content, float y) {
            bool isConfigured = orderBinding.IsConfigured() || typeBinding.IsConfigured();
            y = RngCardUi.Begin(content, page.expanded, expansionKey, y, primary, isConfigured,
                page.Refresh, hint: primary.Hint);
            if (!page.expanded.Contains(expansionKey)) {
                return y;
            }

            int selectedOrder = orderBinding.Selected();
            if (selectedOrder >= orderOptions.Length) {
                selectedOrder = -1;
            }

            // the order group uses the per-roll selection idiom: arrows with pips and a
            // separate Random checkbox, since the game picks one order independently
            y = RngCardUi.AddGroupLabel(content, expansionKey + "_OrderLabel", primaryGroupLabel, y);
            GameObject orderRow = Ui.Row(content, "Card_" + expansionKey + "_OrderCycler", MenuTheme.RowBg, y, 40f);
            SequenceUi.AddChoiceControls(orderRow, "Order", orderOptions, selectedOrder, on => {
                orderBinding.Set(on ? -1 : 0);
                int pinnedType = typeBinding.Selected();
                if (on || (pinnedType >= 0 && !OrderContainsType(0, pinnedType))) {
                    typeBinding.Set(-1);
                }
                page.Refresh();
            }, direction => CycleOrder(direction));

            y += 40f;
            y = SequenceUi.BuildChoicePips(content, "Card_" + expansionKey + "_OrderPips", MenuTheme.RowBg, orderOptions, selectedOrder, y);

            y = RngCardUi.AddGroupLabel(content, expansionKey + "_TypeLabel", secondaryGroupLabel, y);
            if (selectedOrder < 0) {
                // no order pinned: the first attack cannot deviate from the game's own roll
                y = RngCardUi.AddRadioRow(content, expansionKey + "_Type", 0, "Random", -1, -1, SelectType, y);
            } else {
                RngOption[] typeOptions = typeOptionsFor(mode, selectedOrder);
                int selectedType = typeBinding.Selected();
                y = RngCardUi.AddRadioRow(content, expansionKey + "_Type", 0, "Random", -1, selectedType, SelectType, y);
                y = RngCardUi.AddRadioOptions(content, expansionKey + "_Type", typeOptions, selectedType, SelectType, y);
            }

            return y + Gap;
        }

        private void CycleOrder(int direction) {
            int count = orderOptions.Length;
            if (count == 0) {
                return;
            }
            int current = orderBinding.Selected();
            if (current >= count) {
                current = -1;
            }
            int next;
            if (current < 0) {
                next = direction > 0 ? 0 : count - 1;
            } else {
                next = ((current + direction) % count + count) % count;
            }
            orderBinding.Set(next);
            // a freshly chosen order that does not contain the pinned first attack resets
            // the first attack to random
            int selectedType = typeBinding.Selected();
            if (selectedType >= 0 && !OrderContainsType(next, selectedType)) {
                typeBinding.Set(-1);
            }
            page.Refresh();
        }

        private void SelectOrder(int index) {
            orderBinding.Set(index);
            // a freshly chosen order that does not contain the pinned first attack - and a
            // switch back to random - resets the first attack to random
            int selectedType = typeBinding.Selected();
            if (selectedType >= 0 && (index < 0 || !OrderContainsType(index, selectedType))) {
                typeBinding.Set(-1);
            }
            page.Refresh();
        }

        private void SelectType(int index) {
            typeBinding.Set(index);
            page.Refresh();
        }

        private bool OrderContainsType(int orderIndex, int typeValue) {
            RngOption[] typeOptions = typeOptionsFor(mode, orderIndex);
            foreach (RngOption option in typeOptions) {
                if (option.Value == typeValue && option.Selectable) {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Compound editor for a per-pass pattern pick paired with a once-per-fight walked
    /// index (the candy corn's turn driver): group 1 edits the pattern (cycler + plan
    /// steps), group 2 the initial index (cycler). The groups are independent - the index
    /// is deliberately not validated, so the vanilla fight-breaking state stays forceable.
    /// </summary>
    private sealed class IndexedPatternCard {
        private readonly RngPage page;
        private readonly Level.Mode mode;
        private readonly RngSpot primary;
        private readonly RngSpot secondary;
        private readonly string title;
        private readonly PatternCard.Binding primaryBinding;
        private readonly PatternCard.Binding secondaryBinding;
        private readonly IntSequenceBackend primaryBackend;
        private readonly IntSequenceBackend secondaryBackend;
        private readonly RngOption[] primaryOptions;
        private readonly RngOption[] secondaryOptions;
        private readonly string expansionKey;

        public IndexedPatternCard(RngPage page, RngSpot primary, RngSpot secondary, Level.Mode mode, string title,
            RngOption[] primaryOptions, RngOption[] secondaryOptions,
            PatternCard.Binding primaryBinding, PatternCard.Binding secondaryBinding,
            IntSequenceBackend primaryBackend, IntSequenceBackend secondaryBackend, string expansionKey) {
            this.page = page;
            this.primary = primary;
            this.secondary = secondary;
            this.mode = mode;
            this.title = title;
            this.primaryOptions = primaryOptions;
            this.secondaryOptions = secondaryOptions;
            this.primaryBinding = primaryBinding;
            this.secondaryBinding = secondaryBinding;
            this.primaryBackend = primaryBackend;
            this.secondaryBackend = secondaryBackend;
            this.expansionKey = expansionKey;
        }

        public float Build(RectTransform content, float y) {
            bool isConfigured = (primaryBackend != null && primaryBackend.IsConfigured())
                || (secondaryBackend != null && secondaryBackend.IsConfigured());
            y = RngCardUi.Begin(content, page.expanded, expansionKey, y, primary, isConfigured,
                page.Refresh,
                primaryBackend != null ? (Action)(() => SequenceUi.AppendChoiceStep(primaryBackend, primaryOptions, page.Refresh)) : null,
                title, primary.Hint);
            if (!page.expanded.Contains(expansionKey)) {
                return y;
            }
            if (!string.IsNullOrEmpty(secondary.Hint)) {
                y = RngCardUi.AddHintRow(content, expansionKey + "_Index", secondary.Hint, y);
            }

            y = RngCardUi.AddGroupLabel(content, expansionKey + "_PatternLabel", primary.CompoundPrimaryLabel ?? "Pattern String", y);
            y = SequenceUi.BuildChoiceStanding(content, "Card_" + expansionKey + "_Pattern", 0, primaryBackend, primaryOptions, page.Refresh, y, true);
            y = SequenceUi.BuildChoiceSteps(content, "Card_" + expansionKey + "_Pattern", 0, primaryBackend, primaryOptions, page.Refresh, y);

            y = RngCardUi.AddGroupLabel(content, expansionKey + "_IndexLabel", secondary.CompoundSecondaryLabel ?? "Initial Index", y);
            y = SequenceUi.BuildChoiceStanding(content, "Card_" + expansionKey + "_Index", 1, secondaryBackend, secondaryOptions, page.Refresh, y, false);

            return y + Gap;
        }
    }

    /// <summary>
    /// Compound sequence card for a per-event compound spot (the UFO pattern): each attack
    /// round rolls a fresh sequence and its start, and the card edits both with one
    /// collapsible block per round - the sequence as a cycler with pips, the start as a
    /// plain radio list. The + button appends further blocks; the last block carries the
    /// Repeat? flag, which governs both spots' loop so they stay in sync.
    /// </summary>
    private sealed class CompoundSequenceCard {
        private readonly RngPage page;
        private readonly RngSpot primary;
        private readonly RngSpot secondary;
        private readonly Level.Mode mode;
        private readonly IntSequenceBackend primaryBackend;
        private readonly IntSequenceBackend secondaryBackend;
        private readonly RngOption[] primaryOptions;
        private readonly Func<Level.Mode, int, RngOption[]> startOptionsFor;
        private readonly string expansionKey;

        public CompoundSequenceCard(RngPage page, RngSpot primary, RngSpot secondary, Level.Mode mode, IntSequenceBackend primaryBackend, IntSequenceBackend secondaryBackend, RngOption[] primaryOptions, Func<Level.Mode, int, RngOption[]> startOptionsFor, string expansionKey) {
            this.page = page;
            this.primary = primary;
            this.secondary = secondary;
            this.mode = mode;
            this.primaryBackend = primaryBackend;
            this.secondaryBackend = secondaryBackend;
            this.primaryOptions = primaryOptions;
            this.startOptionsFor = startOptionsFor;
            this.expansionKey = expansionKey;
        }

        public float Build(RectTransform content, float y) {
            bool isConfigured = primaryBackend.IsConfigured() || secondaryBackend.IsConfigured();
            y = RngCardUi.Begin(content, page.expanded, expansionKey, y, primary, isConfigured,
                page.Refresh, AppendBlock, hint: primary.Hint);
            if (!page.expanded.Contains(expansionKey)) {
                return y;
            }

            int blockCount = 1 + primaryBackend.GetSteps().Count;
            for (int block = 0; block < blockCount; block++) {
                y = BuildBlock(content, block, block == blockCount - 1, y);
            }

            return y + Gap;
        }

        /// <summary>One round: a collapsible block holding the pattern cycler and the
        /// starting-UFO radio list.</summary>
        private float BuildBlock(RectTransform content, int block, bool isLast, float y) {
            string blockKey = expansionKey + "_b" + block;
            bool expanded = page.expanded.Contains(blockKey);
            int primaryValue = BlockPrimaryValue(block);
            int secondaryValue = BlockSecondaryValue(block);
            bool primaryRandom = primaryValue < 0;
            int captured = block;

            Color background = block % 2 == 0 ? MenuTheme.RowBg : MenuTheme.RowBgAlt;
            string summary;
            if (primaryRandom) {
                summary = "Random";
            } else {
                string primaryLabel = primaryValue >= 0 && primaryValue < primaryOptions.Length ? primaryOptions[primaryValue].Label : "#" + (primaryValue + 1);
                summary = primaryLabel + " - " + SecondaryLabel(secondaryValue, primaryValue);
            }
            y = RngCardUi.BuildBlockHeader(content, blockKey, y, background, expanded,
                "Round " + (block + 1) + ": " + summary, primaryRandom, isLast,
                primaryBackend.GetLoop(),
                () => {
                    if (page.expanded.Contains(blockKey)) {
                        page.expanded.Remove(blockKey);
                    } else {
                        page.expanded.Add(blockKey);
                    }
                    page.Refresh();
                },
                on => {
                    primaryBackend.Write(PrimaryWritePin(), primaryBackend.GetSteps(), on);
                    secondaryBackend.Write(SecondaryWritePin(), secondaryBackend.GetSteps(), on);
                    page.Refresh();
                },
                block > 0, () => RemoveBlock(captured));
            if (!expanded) {
                return y;
            }

            // pattern part: the cycler with pips, exactly the per-roll selection idiom
            y = RngCardUi.AddGroupLabel(content, blockKey + "_PatternLabel", primary.CompoundPrimaryLabel ?? "Pattern", y);
            GameObject cyclerRow = Ui.Row(content, "Card_" + blockKey + "_Cycler", background, y, 40f);
            SequenceUi.AddChoiceControls(cyclerRow, "Pattern", primaryOptions, primaryValue,
                on => SetBlockPrimary(captured, on ? -1 : 0),
                direction => CycleBlockPrimary(captured, direction));

            y += 40f;
            y = SequenceUi.BuildChoicePips(content, "Card_" + blockKey + "_Pips", background, primaryOptions, primaryValue, y);

            // starting-UFO part: a plain radio list, locked to random while the pattern is
            y = RngCardUi.AddGroupLabel(content, blockKey + "_StartLabel", secondary.CompoundSecondaryLabel ?? "Start", y);
            if (primaryRandom) {
                y = RngCardUi.AddRadioRow(content, blockKey, 0, "Random", -1, -1, null, y);
            } else {
                RngOption[] startOptions = startOptionsFor(mode, primaryValue);
                y = RngCardUi.AddRadioRow(content, blockKey, 0, "Random", -1, secondaryValue, value => SetBlockSecondary(captured, value), y);
                y = RngCardUi.AddRadioOptions(content, blockKey, startOptions, secondaryValue, value => SetBlockSecondary(captured, value), y);
            }

            return y + 4f;
        }

        private void AppendBlock() {
            List<int> primarySteps = primaryBackend.GetSteps();
            int primarySeed = primarySteps.Count > 0 ? primarySteps[primarySteps.Count - 1] : primaryBackend.GetPin();
            if (primarySeed < 0 || primarySeed >= primaryOptions.Length) {
                primarySeed = 0;
            }
            primarySteps.Add(primarySeed);
            primaryBackend.Write(PrimaryWritePin(), primarySteps, primaryBackend.GetLoop());

            List<int> secondarySteps = secondaryBackend.GetSteps();
            int secondarySeed = secondarySteps.Count > 0 ? secondarySteps[secondarySteps.Count - 1] : secondaryBackend.GetPin();
            if (secondarySeed < 0 || secondarySeed >= startOptionsFor(mode, primarySeed).Length) {
                secondarySeed = -1;
            }
            secondarySteps.Add(secondarySeed);
            secondaryBackend.Write(SecondaryWritePin(), secondarySteps, secondaryBackend.GetLoop());
            page.Refresh();
        }

        private void RemoveBlock(int block) {
            if (block <= 0) {
                return;
            }
            int index = block - 1;
            List<int> primarySteps = primaryBackend.GetSteps();
            if (index < primarySteps.Count) {
                primarySteps.RemoveAt(index);
            }
            primaryBackend.Write(PrimaryWritePin(), primarySteps, primaryBackend.GetLoop());
            List<int> secondarySteps = secondaryBackend.GetSteps();
            if (index < secondarySteps.Count) {
                secondarySteps.RemoveAt(index);
            }
            secondaryBackend.Write(SecondaryWritePin(), secondarySteps, secondaryBackend.GetLoop());

            // blocks after the removed one shift down one, and so do their expand states
            int blockCount = 1 + primaryBackend.GetSteps().Count;
            for (int j = block + 1; j <= blockCount; j++) {
                string oldKey = expansionKey + "_b" + j;
                if (page.expanded.Contains(oldKey)) {
                    page.expanded.Remove(oldKey);
                    page.expanded.Add(expansionKey + "_b" + (j - 1));
                }
            }
            page.expanded.Remove(expansionKey + "_b" + blockCount);
            page.Refresh();
        }

        private void CycleBlockPrimary(int block, int direction) {
            int count = primaryOptions.Length;
            if (count == 0) {
                return;
            }
            if (block == 0) {
                int current = primaryBackend.GetPin();
                if (current >= count) {
                    current = -1;
                }
                int next = current < 0
                    ? (direction > 0 ? 0 : count - 1)
                    : ((current + direction) % count + count) % count;
                primaryBackend.Write(next, primaryBackend.GetSteps(), primaryBackend.GetLoop());
            } else {
                List<int> steps = primaryBackend.GetSteps();
                int index = block - 1;
                if (index >= steps.Count) {
                    return;
                }
                int current = steps[index];
                int next = current < 0 || current >= count
                    ? (direction > 0 ? 0 : count - 1)
                    : ((current + direction) % count + count) % count;
                steps[index] = next;
                primaryBackend.Write(PrimaryWritePin(), steps, primaryBackend.GetLoop());
            }
            ResetInvalidSecondary(block);
            page.Refresh();
        }

        private void SetBlockPrimary(int block, int value) {
            if (block == 0) {
                primaryBackend.Write(value < 0 ? (int?)null : value, primaryBackend.GetSteps(), primaryBackend.GetLoop());
            } else {
                List<int> steps = primaryBackend.GetSteps();
                int index = block - 1;
                if (index >= steps.Count) {
                    return;
                }
                steps[index] = value;
                primaryBackend.Write(PrimaryWritePin(), steps, primaryBackend.GetLoop());
            }
            ResetInvalidSecondary(block);
            page.Refresh();
        }

        private void SetBlockSecondary(int block, int value) {
            if (block == 0) {
                secondaryBackend.Write(value < 0 ? (int?)null : value, secondaryBackend.GetSteps(), secondaryBackend.GetLoop());
            } else {
                List<int> steps = secondaryBackend.GetSteps();
                int index = block - 1;
                while (steps.Count <= index) {
                    steps.Add(-1);
                }
                steps[index] = value;
                secondaryBackend.Write(SecondaryWritePin(), steps, secondaryBackend.GetLoop());
            }
            page.Refresh();
        }

        /// <summary>Switching a block's pattern can invalidate its pinned start (a shorter
        /// sequence); such a start falls back to random, mirroring the pitchfork rule.</summary>
        private void ResetInvalidSecondary(int block) {
            int primaryValue = BlockPrimaryValue(block);
            if (primaryValue < 0) {
                return;
            }
            int count = startOptionsFor(mode, primaryValue).Length;
            if (block == 0) {
                if (secondaryBackend.GetPin() >= count) {
                    secondaryBackend.Write(null, secondaryBackend.GetSteps(), secondaryBackend.GetLoop());
                }
            } else {
                List<int> steps = secondaryBackend.GetSteps();
                int index = block - 1;
                if (index < steps.Count && steps[index] >= count) {
                    steps[index] = -1;
                    secondaryBackend.Write(SecondaryWritePin(), steps, secondaryBackend.GetLoop());
                }
            }
        }

        private int BlockPrimaryValue(int block) {
            if (block == 0) {
                return primaryBackend.GetPin();
            }
            List<int> steps = primaryBackend.GetSteps();
            int index = block - 1;
            return index < steps.Count ? steps[index] : -1;
        }

        private int BlockSecondaryValue(int block) {
            if (block == 0) {
                return secondaryBackend.GetPin();
            }
            List<int> steps = secondaryBackend.GetSteps();
            int index = block - 1;
            return index < steps.Count ? steps[index] : -1;
        }

        private int? PrimaryWritePin() {
            return primaryBackend.HasPin() ? primaryBackend.GetPin() : (int?)null;
        }

        private int? SecondaryWritePin() {
            return secondaryBackend.HasPin() ? secondaryBackend.GetPin() : (int?)null;
        }

        private string SecondaryLabel(int secondaryValue, int primaryValue) {
            if (secondaryValue < 0) {
                return "Random";
            }
            RngOption[] startOptions = startOptionsFor(mode, primaryValue);
            return secondaryValue < startOptions.Length ? startOptions[secondaryValue].Label : "#" + (secondaryValue + 1);
        }
    }

    /// <summary>
    /// The Forms UI for one fight on one difficulty (advanced mode only): an on/off strip
    /// plus directly-editable form rows. Each form pins spot values across all phases of
    /// the fight (phases render as subdivisions inside the form); the drawn form (one
    /// weighted pick per fight, see RngState.GetDrawnForm) is authoritative for the whole
    /// fight - its pins apply and unpinned spots are naturally random, with spot configs
    /// from simple mode not leaking in. Forms can be enabled/disabled per row; disabled
    /// forms are excluded from the draw and from weight normalization. Weight editing
    /// keeps the lock + auto-normalize rules (impossible moves show the ghost region).
    /// </summary>
    private sealed class FormSetCard {
        private readonly RngPage page;
        private readonly string stageId;
        private readonly Level.Mode mode;
        private readonly string setKey;
        private readonly List<RngSpot> spots = new List<RngSpot>();
        private readonly Dictionary<RngSpot, RngOption[]> optionsCache = new Dictionary<RngSpot, RngOption[]>();
        private readonly List<FormRow> rows = new List<FormRow>();

        private sealed class FormRow {
            public int Index;
            public UiSliderField Slider;
            public Text NameLabel;
            public Text SummaryLabel;
        }

        public FormSetCard(RngPage page, string stageId, Level.Mode mode) {
            this.page = page;
            this.stageId = stageId;
            this.mode = mode;
            setKey = stageId + "@" + RngSpot.ModeKey(mode);

            foreach (RngSpot spot in RngSpots.All) {
                if (RngSpots.StageOf(spot.Id) != stageId || !spot.IsAvailable(mode)) {
                    continue;
                }
                RngOption[] options = spot.Options != null ? spot.Options(mode) : null;
                if (options != null && options.Length < 2) {
                    continue;
                }
                spots.Add(spot);
                optionsCache[spot] = options;
            }
        }

        public float Build(RectTransform content, float y) {
            RngFormSet set = RngProfiles.GetFormSet(stageId, mode);
            bool hasForms = set != null && set.Forms.Count > 0;

            y = BuildStrip(content, set, hasForms, y);

            if (!hasForms) {
                return y;
            }

            // rows live in their own container so the whole section can be grayed out and
            // locked while the set's toggle is off (the toggle itself stays on the strip)
            GameObject rowsGo = Ui.Create("FormsRows_" + setKey, content);
            RectTransform rowsRect = Ui.Rect(rowsGo);
            rowsRect.anchorMin = new Vector2(0f, 1f);
            rowsRect.anchorMax = new Vector2(1f, 1f);
            rowsRect.pivot = new Vector2(0.5f, 1f);
            rowsRect.anchoredPosition = new Vector2(0f, -y);
            rowsRect.sizeDelta = new Vector2(0f, 0f);
            RectTransform rows = rowsRect;

            float localY = 0f;
            this.rows.Clear();
            for (int i = 0; i < set.Forms.Count; i++) {
                localY = BuildFormRow(rowsRect, set, i, localY);
            }
            bool assignmentsStarted = false;
            for (int i = 0; i < set.Forms.Count; i++) {
                if (page.expandedForms.Contains(setKey + ":" + i)) {
                    if (!assignmentsStarted) {
                        localY += RngCardUi.Gap;
                        assignmentsStarted = true;
                    }
                    localY = BuildAssignments(rowsRect, set, i, localY);
                }
            }
            rowsRect.sizeDelta = new Vector2(0f, localY);

            CanvasGroup group = rowsGo.AddComponent<CanvasGroup>();
            bool setOn = set.Enabled;
            group.alpha = setOn ? 1f : 0.5f;
            group.interactable = setOn;

            return y + localY;
        }

        // ---- strip ----------------------------------------------------------

        private float BuildStrip(RectTransform content, RngFormSet set, bool hasForms, float y) {
            GameObject strip = Ui.Row(content, "FormsStrip_" + setKey, MenuTheme.CardBg, y, 50f);
            Text formsLabel = Ui.RowLabel(strip, "Forms", MenuTheme.FontSizeLabel, MenuTheme.Text, MenuTheme.Padding, 250f);

            bool setOn = set != null && set.Enabled;
            UiCheck toggle = UiCheck.Create(strip.transform, "Toggle", MenuTheme.CheckSize, setOn, on => {
                if (on) {
                    RngProfiles.GetOrCreateFormSet(stageId, mode);
                    RngFormSet current = RngProfiles.GetFormSet(stageId, mode);
                    if (current != null && current.Forms.Count == 0) {
                        // forms mode always offers at least one form to edit
                        RngProfiles.AddForm(stageId, mode, new RngForm());
                    }
                    RngProfiles.SetFormSetEnabled(stageId, mode, true);
                } else {
                    // collapse every expanded form of this set; they stay collapsed until
                    // the user manually re-expands them after toggling back on
                    page.CollapseForms(setKey + ":");
                    RngProfiles.SetFormSetEnabled(stageId, mode, false);
                }
                page.Refresh();
            });
            Ui.PlaceLeft(toggle.Root, MenuTheme.Padding + formsLabel.preferredWidth + 16f);

            float right = MenuTheme.Padding;
            if (hasForms) {
                GameObject copyToAll = BuildStripButton(strip, "CopyToAll", "Copy to all", 118f, ref right, () => {
                    RngProfiles.CopyFormSet(stageId, mode, new Level.Mode[] { Level.Mode.Easy, Level.Mode.Normal, Level.Mode.Hard });
                    page.Refresh();
                });
                SetStripButtonEnabled(copyToAll, setOn);
            }
            GameObject addForm = BuildStripButton(strip, "AddForm", "+ Add form", 114f, ref right, () => {
                RngProfiles.AddForm(stageId, mode, new RngForm());
                page.Refresh();
            });
            SetStripButtonEnabled(addForm, setOn);

            return y + 50f + Gap;
        }

        private GameObject BuildStripButton(GameObject strip, string name, string label, float width, ref float right, Action onClick) {
            GameObject button = Ui.TextButton(strip.transform, name, label, width, 36f, onClick, MenuTheme.FontSizeSmall);
            Ui.PlaceRight(button, right);
            right += width + 6f;
            return button;
        }

        private static void SetStripButtonEnabled(GameObject button, bool enabled) {
            Button component = button.GetComponent<Button>();
            if (component != null) {
                component.interactable = enabled;
            }
            Transform label = button.transform.Find("Label");
            if (label != null) {
                Text text = label.GetComponent<Text>();
                if (text != null) {
                    text.color = enabled ? MenuTheme.Text : MenuTheme.TextDim;
                }
            }
        }

        // ---- form rows ------------------------------------------------------

        private float BuildFormRow(RectTransform content, RngFormSet set, int index, float y) {
            RngForm form = set.Forms[index];
            int captured = index;
            float[] pct = ComputePct(set);
            bool isExpanded = page.expandedForms.Contains(setKey + ":" + index);
            string lockKey = "form:" + setKey + ":" + index;
            bool locked;
            page.lockStates.TryGetValue(lockKey, out locked);

            // the expanded form's row is highlighted so it is clear which one is open
            Color rowBackground = isExpanded
                ? MenuTheme.RowBgSelected
                : (index % 2 == 0 ? MenuTheme.RowBg : MenuTheme.RowBgAlt);
            GameObject row = Ui.Row(content, "FormRow_" + setKey + "_" + index, rowBackground, y, 62f);

            // per-form enable checkbox: disabled forms are kept but excluded from the draw
            UiCheck enabledCheck = UiCheck.Create(row.transform, "Enabled", MenuTheme.CheckSize, form.Enabled, on => {
                ToggleFormEnabled(set, captured, on);
            });
            Ui.PlaceLeft(enabledCheck.Root, 10f);

            // only one form may be expanded at a time: expanding this one collapses any other
            RngCardUi.AddExpandButton(row, isExpanded, () => {
                if (isExpanded) {
                    page.expandedForms.Remove(setKey + ":" + index);
                } else {
                    page.CollapseForms("");
                    page.expandedForms.Add(setKey + ":" + index);
                }
                page.Refresh();
            }, 32f, 44f, 15f);

            GameObject nameGo = Ui.Create("Name", row.transform);
            RectTransform nameRect = Ui.Rect(nameGo);
            nameRect.anchorMin = new Vector2(0f, 0.5f);
            nameRect.anchorMax = new Vector2(1f, 0.5f);
            nameRect.pivot = new Vector2(0f, 0.5f);
            nameRect.offsetMin = new Vector2(84f, 5f);
            nameRect.offsetMax = new Vector2(-490f, 30f);
            Text nameLabel = Ui.Label(nameGo, form.Name, MenuTheme.FontSizeLabel, MenuTheme.Text, TextAnchor.MiddleLeft);

            GameObject summaryGo = Ui.Create("Summary", row.transform);
            RectTransform summaryRect = Ui.Rect(summaryGo);
            summaryRect.anchorMin = new Vector2(0f, 0.5f);
            summaryRect.anchorMax = new Vector2(1f, 0.5f);
            summaryRect.pivot = new Vector2(0f, 0.5f);
            summaryRect.offsetMin = new Vector2(84f, -30f);
            summaryRect.offsetMax = new Vector2(-490f, -5f);
            Text summaryLabel = Ui.Label(summaryGo, Summarize(form), MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleLeft);

            FormRow rowState = new FormRow();
            rowState.Index = index;
            rowState.NameLabel = nameLabel;
            rowState.SummaryLabel = summaryLabel;
            rowState.Slider = UiSliderField.Create(
                row.transform, "Weight", 340f, 36f,
                0f, 100f, 1f, 5f, 2, pct[index],
                true,
                () => MinPct(set, captured),
                () => MaxPct(set, captured),
                drag => OnWeightDrag(set, captured, drag),
                () => CommitWeights(set),
                isLocked => {
                    page.lockStates[lockKey] = isLocked;
                });
            Ui.PlaceRight(rowState.Slider.Root, 124f);
            rowState.Slider.SetGrayed(!form.Enabled);

            GameObject copy = Ui.TextButton(row.transform, "Duplicate", "copy", 64f, 32f, () => DuplicateForm(set, index), MenuTheme.FontSizeSmall);
            Ui.PlaceRight(copy, 56f);

            GameObject delete = Ui.TextButton(row.transform, "Delete", "x", 32f, 32f, () => DeleteForm(set, index), MenuTheme.FontSizeSmall);
            Ui.PlaceRight(delete, 12f);

            if (!form.Enabled) {
                nameLabel.color = MenuTheme.TextDim;
            }

            rows.Add(rowState);
            return y + 62f + 2f;
        }

        private string Summarize(RngForm form) {
            if (form.Assignments.Count == 0) {
                return "no pins (fully natural)";
            }
            StringBuilder summary = new StringBuilder();
            int shown = 0;
            foreach (KeyValuePair<string, RngFormValue> pair in form.Assignments) {
                if (shown >= 4) {
                    summary.Append(" +").Append(form.Assignments.Count - shown).Append(" more");
                    break;
                }
                if (summary.Length > 0) {
                    summary.Append(" - ");
                }
                RngSpot spot = RngSpots.FindByStoredKey(pair.Key);
                if (spot == null) {
                    summary.Append(pair.Key);
                } else {
                    summary.Append(spot.Label).Append(" = ");
                    if (pair.Value.IsFloat) {
                        summary.Append(RngProfiles.IsRandomFloat(pair.Value.FloatValue) ? "Random" : pair.Value.FloatValue.ToString("0.00", CultureInfo.InvariantCulture));
                    } else {
                        RngOption[] options;
                        optionsCache.TryGetValue(spot, out options);
                        if (pair.Value.IntValue < 0) {
                            summary.Append("Random");
                        } else if (options != null && pair.Value.IntValue < options.Length) {
                            summary.Append(options[pair.Value.IntValue].Label);
                        } else {
                            summary.Append('#').Append(pair.Value.IntValue);
                        }
                    }
                }
                shown++;
            }
            return summary.ToString();
        }

        // ---- per-form assignment editor ------------------------------------

        private float BuildAssignments(RectTransform content, RngFormSet set, int formIndex, float y) {
            RngForm form = set.Forms[formIndex];

            GameObject head = Ui.Row(content, "FormEdit_" + setKey + "_" + formIndex, MenuTheme.CardBg, y, 24f);
            Ui.RowLabel(head, "Pins for this form (unset spots stay naturally random)", MenuTheme.FontSizeSmall, MenuTheme.TextDim, 28f, 0f);
            y += 24f;

            string lastPhase = null;
            for (int s = 0; s < spots.Count; s++) {
                RngSpot spot = spots[s];
                string spotKey = spot.Key(mode);
                RngOption[] options = optionsCache[spot];

                // phases are subdivisions of the form, not separate form sets
                if (spot.Group != lastPhase) {
                    GameObject phaseRow = Ui.Row(content, "FormEdit_" + setKey + "_" + formIndex + "_Phase" + spot.Group, MenuTheme.WindowBg, y, 32f);
                    Ui.RowLabel(phaseRow, spot.Group, MenuTheme.FontSizeSmall, MenuTheme.TextDim, 14f, 0f);
                    y += 32f + 2f;
                    lastPhase = spot.Group;
                }

                if (spot.CompoundSecondary && spot.UiFor(mode) != RngUi.Radio) {
                    continue; // edited inside its primary's compound card
                }

                string expansionKey = "form:" + setKey + ":" + formIndex + ":" + spot.Id;
                y = page.BuildSpotEditor(content, y, spot, options, expansionKey,
                    s => new PatternCard.FormBinding(stageId, mode, formIndex, s),
                    s => new FormIntBackend(stageId, mode, formIndex, s),
                    s => new FormFloatBackend(stageId, mode, formIndex, s));
            }

            return y + Gap;
        }

        // ---- weight math (enabled forms only; mirrors the old normalization) --

        private float[] ComputePct(RngFormSet set) {
            float[] pct = new float[set.Forms.Count];
            float total = 0f;
            int enabledCount = 0;
            foreach (RngForm form in set.Forms) {
                if (form.Enabled && form.Weight > 0f) {
                    total += form.Weight;
                    enabledCount++;
                }
            }
            for (int i = 0; i < set.Forms.Count; i++) {
                pct[i] = set.Forms[i].Enabled
                    ? (total > 0f ? set.Forms[i].Weight / total * 100f : (enabledCount > 0 ? 100f / enabledCount : 0f))
                    : 0f;
            }
            return pct;
        }

        private bool IsLocked(int index) {
            bool locked;
            page.lockStates.TryGetValue("form:" + setKey + ":" + index, out locked);
            return locked;
        }

        private float MinPct(RngFormSet set, int index) {
            float[] pct = ComputePct(set);
            for (int j = 0; j < set.Forms.Count; j++) {
                if (j != index && set.Forms[j].Enabled && !IsLocked(j) && pct[j] > 0.0001f) {
                    return 0f;
                }
            }
            return pct[index];
        }

        private float MaxPct(RngFormSet set, int index) {
            float[] pct = ComputePct(set);
            float sum = 0f;
            for (int j = 0; j < set.Forms.Count; j++) {
                if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                    sum += pct[j];
                }
            }
            return Mathf.Min(100f, pct[index] + sum);
        }

        private void OnWeightDrag(RngFormSet set, int index, float target) {
            float[] pct = ComputePct(set);
            target = Mathf.Clamp(target, MinPct(set, index), MaxPct(set, index));
            float delta = target - pct[index];
            if (Math.Abs(delta) < 0.0001f) {
                return;
            }

            float unlockedSum = 0f;
            for (int j = 0; j < set.Forms.Count; j++) {
                if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                    unlockedSum += pct[j];
                }
            }
            if (unlockedSum > 0.0001f) {
                float factor = (unlockedSum - delta) / unlockedSum;
                for (int j = 0; j < set.Forms.Count; j++) {
                    if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                        set.Forms[j].Weight = pct[j] * factor;
                    }
                }
            }
            set.Forms[index].Weight = target;
            FixDrift(set, index);
            SyncSliders(set);
        }

        /// <summary>Nudges the largest unlocked enabled row so the set sums to exactly 100%.</summary>
        private void FixDrift(RngFormSet set, int changedIndex) {
            float[] pct = ComputePct(set);
            float total = 0f;
            for (int i = 0; i < set.Forms.Count; i++) {
                total += pct[i];
            }
            float residual = 100f - total;
            if (Math.Abs(residual) < 0.005f) {
                return;
            }
            int best = changedIndex;
            float bestValue = -1f;
            for (int j = 0; j < set.Forms.Count; j++) {
                if (set.Forms[j].Enabled && !IsLocked(j) && j != changedIndex && pct[j] > bestValue) {
                    best = j;
                    bestValue = pct[j];
                }
            }
            if (best >= 0) {
                set.Forms[best].Weight = Mathf.Clamp(pct[best] + residual, 0f, 100f);
            }
        }

        /// <summary>Enabling takes an equal share from the unlocked enabled forms; disabling
        /// hands the row's share back to them proportionally.</summary>
        public void ToggleFormEnabled(RngFormSet set, int index, bool turnOn) {
            float[] pct = ComputePct(set);
            if (turnOn) {
                set.Forms[index].Enabled = true;
                float unlockedSum = 0f;
                int unlockedCount = 0;
                for (int j = 0; j < set.Forms.Count; j++) {
                    if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                        unlockedSum += pct[j];
                        unlockedCount++;
                    }
                }
                if (unlockedCount > 0) {
                    float share = unlockedSum / (unlockedCount + 1);
                    float factor = (unlockedSum - share) / unlockedSum;
                    for (int j = 0; j < set.Forms.Count; j++) {
                        if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                            set.Forms[j].Weight = pct[j] * factor;
                        }
                    }
                    set.Forms[index].Weight = share;
                } else {
                    float lockedSum = 0f;
                    for (int j = 0; j < set.Forms.Count; j++) {
                        if (j != index && set.Forms[j].Enabled && IsLocked(j)) {
                            lockedSum += pct[j];
                        }
                    }
                    set.Forms[index].Weight = Mathf.Max(0f, 100f - lockedSum);
                }
                FixDrift(set, index);
            } else {
                float unlockedSum = 0f;
                for (int j = 0; j < set.Forms.Count; j++) {
                    if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                        unlockedSum += pct[j];
                    }
                }
                if (unlockedSum > 0.0001f) {
                    float factor = (unlockedSum + pct[index]) / unlockedSum;
                    for (int j = 0; j < set.Forms.Count; j++) {
                        if (j != index && set.Forms[j].Enabled && !IsLocked(j)) {
                            set.Forms[j].Weight = pct[j] * factor;
                        }
                    }
                }
                set.Forms[index].Enabled = false;
                set.Forms[index].Weight = 0f;
                FixDrift(set, -1);
            }
            CommitWeights(set);
            page.Refresh();
        }

        private void SyncSliders(RngFormSet set) {
            float[] pct = ComputePct(set);
            foreach (FormRow row in rows) {
                if (row.Index < set.Forms.Count) {
                    row.Slider.SetValue(pct[row.Index]);
                }
            }
        }

        private void CommitWeights(RngFormSet set) {
            float[] pct = ComputePct(set);
            float[] weights = new float[set.Forms.Count];
            for (int i = 0; i < set.Forms.Count; i++) {
                weights[i] = pct[i];
            }
            RngProfiles.SetFormWeights(stageId, mode, weights);
            page.RefreshHeader();
        }

        public void DuplicateForm(RngFormSet set, int index) {
            float[] pct = ComputePct(set);
            RngForm source = set.Forms[index];
            RngForm copy = new RngForm();
            copy.Name = "Form " + (set.Forms.Count + 1);
            copy.Enabled = source.Enabled;
            foreach (KeyValuePair<string, RngFormValue> pair in source.Assignments) {
                copy.Assignments[pair.Key] = pair.Value;
            }
            foreach (KeyValuePair<string, RngFormSequence> pair in source.Sequences) {
                RngFormSequence sequenceCopy = new RngFormSequence();
                sequenceCopy.IntSteps.AddRange(pair.Value.IntSteps);
                sequenceCopy.FloatSteps.AddRange(pair.Value.FloatSteps);
                sequenceCopy.Loop = pair.Value.Loop;
                copy.Sequences[pair.Key] = sequenceCopy;
            }
            int newIndex = RngProfiles.AddForm(stageId, mode, copy);
            if (newIndex < 0) {
                return;
            }

            // split the source's share between the original and the duplicate
            float[] weights = new float[set.Forms.Count];
            for (int i = 0; i < set.Forms.Count; i++) {
                weights[i] = i == index || i == newIndex ? pct[index] * 0.5f : pct[i];
            }
            RngProfiles.SetFormWeights(stageId, mode, weights);
            page.Refresh();
        }

        public void DeleteForm(RngFormSet set, int index) {
            if (index < 0 || index >= set.Forms.Count) {
                return;
            }
            float[] pct = ComputePct(set);
            bool wasEnabled = set.Forms[index].Enabled;
            float removedShare = wasEnabled ? pct[index] : 0f;

            // drop the deleted row's own state first so reindexing below cannot collide with it
            page.expandedForms.Remove(setKey + ":" + index);
            page.lockStates.Remove("form:" + setKey + ":" + index);
            for (int k = index + 1; k < set.Forms.Count; k++) {
                if (page.expandedForms.Contains(setKey + ":" + k)) {
                    page.expandedForms.Remove(setKey + ":" + k);
                    page.expandedForms.Add(setKey + ":" + (k - 1));
                }
                string lockKeyK = "form:" + setKey + ":" + k;
                if (page.lockStates.ContainsKey(lockKeyK)) {
                    page.lockStates.Remove(lockKeyK);
                    page.lockStates["form:" + setKey + ":" + (k - 1)] = true;
                }
            }

            // enabled survivors keep their share; locked ones are fixed, unlocked ones absorb
            // the removed share. Disabled survivors carry no weight anyway.
            float unlockedSum = 0f;
            int unlockedCount = 0;
            for (int j = 0; j < set.Forms.Count; j++) {
                if (j == index || !set.Forms[j].Enabled) {
                    continue;
                }
                if (!IsLocked(j)) {
                    unlockedSum += pct[j];
                    unlockedCount++;
                }
            }

            float[] weights = new float[set.Forms.Count - 1];
            int write = 0;
            for (int j = 0; j < set.Forms.Count; j++) {
                if (j == index) {
                    continue;
                }
                if (!set.Forms[j].Enabled) {
                    weights[write] = 0f;
                } else if (IsLocked(j)) {
                    weights[write] = pct[j];
                } else {
                    weights[write] = unlockedSum > 0.0001f ? pct[j] / unlockedSum * (unlockedSum + removedShare) : removedShare / Mathf.Max(1, unlockedCount);
                }
                write++;
            }

            RngProfiles.DeleteForm(stageId, mode, index);
            if (weights.Length > 0) {
                RngProfiles.SetFormWeights(stageId, mode, weights);
            }
            page.Refresh();
        }
    }
}
