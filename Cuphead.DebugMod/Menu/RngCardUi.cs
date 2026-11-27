using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using BepInEx.CupheadDebugMod.Rng;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>
/// Shared building blocks for RNG cards. Card implementations only describe their body;
/// headers, hints, radio lists and expandable plan blocks stay visually identical here.
/// </summary>
internal static class RngCardUi {
    public const float Gap = 6f;

    /// <summary>Builds the common card header and hint. The returned y is ready for the
    /// card body, or already past the collapsed card when it is closed.</summary>
    public static float Begin(RectTransform content, HashSet<string> expanded, string key, float y,
        RngSpot spot, bool isConfigured, Action refresh, Action addStep = null,
        string title = null, string hint = null) {
        bool isExpanded = expanded.Contains(key);
        BuildCardHeader(content, key, y, spot, isExpanded, isConfigured, () => {
            if (isExpanded) {
                expanded.Remove(key);
            } else {
                expanded.Add(key);
            }
            refresh();
        }, addStep, title);

        y += MenuTheme.RowHeight;
        if (!isExpanded) {
            return y + Gap;
        }
        if (!string.IsNullOrEmpty(hint)) {
            y = AddHintRow(content, key, hint, y);
        }
        return y;
    }

    public static GameObject BuildCardHeader(RectTransform content, string key, float y,
        RngSpot spot, bool isExpanded, bool isConfigured, Action toggleExpand,
        Action addStep, string titleOverride = null) {
        GameObject header = Ui.Row(content, "Card_" + key, MenuTheme.CardBg, y, MenuTheme.RowHeight);
        AddExpandButton(header, isExpanded, toggleExpand, MenuTheme.ControlSize, 6f);

        float badgeRight = MenuTheme.Padding;
        float badgeWidth = AddSpotBadge(header, spot, badgeRight);
        float labelRight = badgeRight + badgeWidth + 8f;
        if (addStep != null) {
            labelRight += MenuTheme.ControlSize + 10f;
            SequenceUi.AddHeaderPlusButton(header, addStep, badgeRight + badgeWidth + 8f);
        }

        GameObject labelGo = Ui.Create("Label", header.transform);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.anchorMin = new Vector2(0f, 0.5f);
        labelRect.anchorMax = new Vector2(1f, 0.5f);
        labelRect.pivot = new Vector2(0f, 0.5f);
        labelRect.offsetMin = new Vector2(40f, 0f);
        labelRect.offsetMax = new Vector2(-labelRight, 0f);
        Ui.Label(labelGo, (titleOverride ?? spot.Label) + RandomSuffix(isConfigured),
            MenuTheme.FontSizeLabel, isConfigured ? MenuTheme.Text : MenuTheme.TextDim,
            TextAnchor.MiddleLeft);
        return header;
    }

    public static GameObject AddExpandButton(GameObject row, bool isExpanded, Action onClick,
        float size = 28f, float leftOffset = 6f, float yOffset = 0f) {
        GameObject button = Ui.TextButton(row.transform, "Expand", isExpanded ? "-" : "+",
            size, size, onClick, MenuTheme.FontSizeButton);
        Ui.PlaceLeft(button, leftOffset);
        Ui.Rect(button).anchoredPosition = new Vector2(leftOffset, yOffset);
        return button;
    }

    /// <summary>Header for one expandable plan/round block, including the optional
    /// Repeat checkbox and remove button.</summary>
    public static float BuildBlockHeader(RectTransform content, string key, float y,
        Color background, bool isExpanded, string summary, bool dimSummary, bool isLast,
        bool loop, Action toggleExpand, Action<bool> toggleLoop, bool canRemove, Action remove) {
        GameObject header = Ui.Row(content, "Card_" + key + "_Head", background, y, 34f);
        AddExpandButton(header, isExpanded, toggleExpand);

        GameObject summaryGo = Ui.Create("Summary", header.transform);
        RectTransform summaryRect = Ui.Rect(summaryGo);
        summaryRect.anchorMin = new Vector2(0f, 0.5f);
        summaryRect.anchorMax = new Vector2(1f, 0.5f);
        summaryRect.pivot = new Vector2(0f, 0.5f);
        summaryRect.offsetMin = new Vector2(40f, 0f);
        summaryRect.offsetMax = new Vector2(isLast ? -180f : -40f, 0f);
        Ui.Label(summaryGo, summary, MenuTheme.FontSizeSmall,
            dimSummary ? MenuTheme.TextDim : MenuTheme.Text, TextAnchor.MiddleLeft);

        if (isLast) {
            SequenceUi.AddLoopCheckbox(header, loop, toggleLoop);
        }
        if (canRemove) {
            SequenceUi.AddRemoveButton(header, remove, 28f, 10f);
        }
        return y + 34f + 2f;
    }

    public static float AddGroupLabel(RectTransform content, string key, string label, float y) {
        GameObject row = Ui.Row(content, "Group_" + key, MenuTheme.CardBg, y, 30f);
        Ui.RowLabel(row, label, MenuTheme.FontSizeSmall, MenuTheme.TextDim, 40f, 0f);
        return y + 30f;
    }

    public static float AddHintRow(RectTransform content, string key, string hint, float y) {
        GameObject row = Ui.Row(content, "Card_" + key + "_Hint", MenuTheme.CardBg, y, 30f);
        Text text = Ui.RowLabel(row, hint, MenuTheme.FontSizeSmall, MenuTheme.TextDim, 40f, 12f);
        float height = Mathf.Max(30f, text.preferredHeight + 12f);
        Ui.Rect(row).sizeDelta = new Vector2(0f, height);
        return y + height;
    }

    public static float AddRadioRow(RectTransform content, string key, int rowIndex,
        string label, int value, int selected, Action<int> onSelect, float y,
        bool selectable = true) {
        return AddRadioRowCore(content, key, rowIndex, null, null, label, value,
            selected, onSelect, y, selectable);
    }

    public static float AddRadioOptions(RectTransform content, string key, RngOption[] options,
        int selected, Action<int> onSelect, float y, bool useOptionValues = true) {
        float[] widths = MeasureColumnWidths(content, options);
        for (int i = 0; i < options.Length; i++) {
            RngOption option = options[i];
            int value = useOptionValues ? option.Value : i;
            y = AddRadioRowCore(content, key, i + 1, option.Columns, widths,
                option.Label, value, selected, onSelect, y, option.Selectable);
        }
        return y;
    }

    public static float AddRadioRowCore(RectTransform content, string key, int rowIndex,
        string[] columns, float[] columnWidths, string label, int value, int selected,
        Action<int> onSelect, float y, bool selectable) {
        GameObject row = Ui.Row(content, "Card_" + key + "_Opt" + rowIndex,
            rowIndex % 2 == 0 ? MenuTheme.RowBg : MenuTheme.RowBgAlt, y, 40f);
        int captured = value;
        UiCheck check = UiCheck.Create(row.transform, "Select", MenuTheme.CheckSize,
            selected == value, on => {
                if (onSelect != null) {
                    onSelect(on ? captured : -1);
                }
            });
        if (!selectable) {
            check.SetInteractable(false);
        }
        Ui.PlaceLeft(check.Root, 12f);

        GameObject labelGo = Ui.Create("OptLabel", row.transform);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.anchorMin = new Vector2(0f, 0.5f);
        labelRect.anchorMax = new Vector2(1f, 0.5f);
        labelRect.pivot = new Vector2(0f, 0.5f);
        labelRect.offsetMin = new Vector2(46f, 0f);
        labelRect.offsetMax = new Vector2(-MenuTheme.Padding, 0f);

        Color color = selectable ? MenuTheme.Text : MenuTheme.TextDim;
        if (columns != null && columnWidths != null && columns.Length > 1) {
            float x = 0f;
            for (int c = 0; c < columns.Length; c++) {
                float width = c < columnWidths.Length ? columnWidths[c] : 60f;
                GameObject columnGo = Ui.Create("Col" + c, labelGo.transform);
                RectTransform columnRect = Ui.Rect(columnGo);
                columnRect.anchorMin = new Vector2(0f, 0.5f);
                columnRect.anchorMax = new Vector2(0f, 0.5f);
                columnRect.pivot = new Vector2(0.5f, 0.5f);
                columnRect.sizeDelta = new Vector2(width, labelRect.rect.height);
                columnRect.anchoredPosition = new Vector2(x + width / 2f, 0f);
                Ui.Label(columnGo, columns[c], MenuTheme.FontSizeLabel, color, TextAnchor.MiddleCenter);
                x += width;

                if (c < columns.Length - 1) {
                    GameObject separatorGo = Ui.Create("Sep" + c, labelGo.transform);
                    RectTransform separatorRect = Ui.Rect(separatorGo);
                    separatorRect.anchorMin = new Vector2(0f, 0.5f);
                    separatorRect.anchorMax = new Vector2(0f, 0.5f);
                    separatorRect.pivot = new Vector2(0.5f, 0.5f);
                    separatorRect.sizeDelta = new Vector2(MenuTheme.RadioSeparatorWidth, labelRect.rect.height);
                    separatorRect.anchoredPosition = new Vector2(x + MenuTheme.RadioSeparatorWidth / 2f, 0f);
                    Ui.Label(separatorGo, "/", MenuTheme.FontSizeLabel, MenuTheme.TextDim, TextAnchor.MiddleCenter);
                    x += MenuTheme.RadioSeparatorWidth;
                }
            }
        } else {
            Ui.Label(labelGo, label, MenuTheme.FontSizeLabel, color, TextAnchor.MiddleLeft);
        }
        return y + 40f + 2f;
    }

    public static float[] MeasureColumnWidths(RectTransform content, RngOption[] options) {
        int count = 0;
        foreach (RngOption option in options) {
            if (option.Columns != null) {
                count = option.Columns.Length;
                break;
            }
        }
        if (count == 0) {
            return null;
        }

        GameObject measurerGo = Ui.Create("ColumnMeasure", content);
        Text measurer = Ui.Label(measurerGo, string.Empty, MenuTheme.FontSizeLabel,
            Color.white, TextAnchor.MiddleLeft);
        measurer.horizontalOverflow = HorizontalWrapMode.Overflow;
        float[] widths = new float[count];
        foreach (RngOption option in options) {
            if (option.Columns == null) {
                continue;
            }
            for (int c = 0; c < count && c < option.Columns.Length; c++) {
                measurer.text = option.Columns[c];
                widths[c] = Mathf.Max(widths[c], measurer.preferredWidth);
            }
        }
        UnityEngine.Object.DestroyImmediate(measurerGo);
        for (int c = 0; c < count; c++) {
            widths[c] += 8f;
        }
        return widths;
    }

    public static float AddSpotBadge(GameObject row, RngSpot spot, float rightOffset) {
        RngBadgeKind kind = spot.Badge ?? (
            spot.Shape == RngShape.StartPool ? RngBadgeKind.Start
            : spot.PerEvent ? RngBadgeKind.PerAttack
            : RngBadgeKind.Once);
        string hint;
        Color background;
        Sprite icon;
        switch (kind) {
            case RngBadgeKind.Start:
                hint = "Random start position - the game rolls where a fixed cycle begins, then repeats it in order.";
                background = MenuTheme.BadgeStart;
                icon = UiIcons.StartMark;
                break;
            case RngBadgeKind.Order:
                hint = "The game picks one attack order once per fight and then walks it. Pin an order, and optionally which attack comes first inside it.";
                background = MenuTheme.BadgeOrder;
                icon = UiIcons.OrderList;
                break;
            case RngBadgeKind.CyclePerRound:
                hint = "A start position inside a fixed cycle, re-rolled on every round of this attack - each round then plays the cycle from there. The single-attack picks (die badge) have no such cycle behind them.";
                background = MenuTheme.BadgeCycle;
                icon = UiIcons.CycleRefresh;
                break;
            case RngBadgeKind.Sequence:
                hint = "Every attack round rolls a fresh sequence and its start, then walks it in order. Each block below pins one whole round.";
                background = MenuTheme.BadgeSequence;
                icon = UiIcons.Shuffle;
                break;
            case RngBadgeKind.Restricted:
                hint = "Only some entries can be the starting one - the game's roll can never land on the grayed-out ones.";
                background = MenuTheme.BadgeRestricted;
                icon = UiIcons.LockClosed;
                break;
            case RngBadgeKind.IndexedPattern:
                hint = "Every pass re-rolls which pattern governs the turns, while the position inside it is picked once and then walked.";
                background = MenuTheme.BadgeIndexedPattern;
                icon = UiIcons.IndexedPattern;
                break;
            case RngBadgeKind.PerAttack:
                hint = "Rolled independently every time this attack fires. A plan of steps can be forced before natural randomness resumes.";
                background = MenuTheme.BadgePerAttack;
                icon = UiIcons.Dice;
                break;
            default:
                hint = "Decided once per fight.";
                background = MenuTheme.BadgeOnce;
                icon = UiIcons.Gem;
                break;
        }

        GameObject badge = Ui.Create("Badge", row.transform);
        RectTransform badgeRect = Ui.Rect(badge);
        badgeRect.anchorMin = new Vector2(1f, 0.5f);
        badgeRect.anchorMax = new Vector2(1f, 0.5f);
        badgeRect.pivot = new Vector2(1f, 0.5f);
        badgeRect.anchoredPosition = new Vector2(-rightOffset, 0f);
        badgeRect.sizeDelta = new Vector2(MenuTheme.BadgeSize, MenuTheme.BadgeSize);
        Image panel = Ui.Panel(badge, background);
        panel.raycastTarget = true;
        UiTooltip tooltip = badge.AddComponent<UiTooltip>();
        tooltip.HintText = hint;

        GameObject iconGo = Ui.Create("Icon", badge.transform);
        RectTransform iconRect = Ui.Rect(iconGo);
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        float iconSize = MenuTheme.BadgeSize - 8f;
        iconRect.sizeDelta = new Vector2(iconSize, iconSize);
        Image iconImage = iconGo.AddComponent<Image>();
        iconImage.sprite = icon;
        iconImage.color = MenuTheme.Text;
        iconImage.raycastTarget = false;
        return MenuTheme.BadgeSize;
    }

    private static string RandomSuffix(bool isConfigured) {
        return isConfigured ? "" : "  (Random)";
    }
}
