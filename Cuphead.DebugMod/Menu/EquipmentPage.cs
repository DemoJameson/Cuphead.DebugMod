using System;
using UnityEngine;
using UnityEngine.UI;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>The four-quadrant equipment editor for one player at a time.</summary>
internal sealed class EquipmentPage {
    private readonly RectTransform content;
    private readonly float contentWidth;
    private readonly PlayerId player;
    private readonly Action refresh;

    public EquipmentPage(RectTransform content, float contentWidth, PlayerId player, Action refresh) {
        this.content = content;
        this.contentWidth = contentWidth;
        this.player = player;
        this.refresh = refresh;
    }

    public float Build() {
        EquipmentIcons.EnsureLoaded();

        float height = MenuTheme.EquipmentViewHeight - 12f;
        float padding = MenuTheme.Padding;
        float gap = MenuTheme.EquipmentQuadrantGap;
        float quadrantWidth = (contentWidth - padding * 2f - gap) * 0.5f;
        float quadrantHeight = (height - padding * 2f - gap) * 0.5f;
        PlayerData.PlayerLoadouts.PlayerLoadout loadout = PlayerData.Data != null
            ? PlayerData.Data.Loadouts.GetPlayerLoadout(player)
            : null;

        RectTransform weapon1 = CreateQuadrant("Weapon1", padding, padding,
            quadrantWidth, quadrantHeight, "Weapon 1");
        BuildWeapons(weapon1, true, loadout);

        float rightX = padding + quadrantWidth + gap;
        RectTransform weapon2 = CreateQuadrant("Weapon2", rightX, padding,
            quadrantWidth, quadrantHeight, "Weapon 2");
        BuildWeapons(weapon2, false, loadout);

        float bottomY = padding + quadrantHeight + gap;
        RectTransform super = CreateQuadrant("Super", padding, bottomY,
            quadrantWidth, quadrantHeight, "Super");
        BuildSupers(super, loadout);

        RectTransform charm = CreateQuadrant("Charm", rightX, bottomY,
            quadrantWidth, quadrantHeight, "Charm");
        BuildCharms(charm, loadout);

        return height;
    }

    private RectTransform CreateQuadrant(string name, float x, float y, float width, float height, string label) {
        GameObject go = Ui.Create("Equipment_" + name, content);
        RectTransform rect = Ui.Rect(go);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        Ui.Panel(go, MenuTheme.CardBg);

        GameObject header = Ui.Row(go.transform, "Header", MenuTheme.SectionBg, 0f,
            MenuTheme.EquipmentHeaderHeight);
        Ui.RowLabel(header, label, MenuTheme.FontSizeButton, MenuTheme.Text,
            MenuTheme.EquipmentQuadrantPadding, MenuTheme.EquipmentQuadrantPadding);
        return rect;
    }

    private void BuildWeapons(RectTransform quadrant, bool primary, PlayerData.PlayerLoadouts.PlayerLoadout loadout) {
        Weapon selected = loadout != null
            ? (primary ? loadout.primaryWeapon : loadout.secondaryWeapon)
            : Weapon.None;
        BuildIconRows(quadrant, EquipmentCatalog.Weapons, EquipmentCatalog.WeaponColumns,
            EquipmentCatalog.WeaponName, EquipmentIcons.GetWeapon,
            value => value == selected,
            value => SetWeapon(primary, value),
            primary ? "Weapon1" : "Weapon2", selected == Weapon.None);
    }

    private void BuildSupers(RectTransform quadrant, PlayerData.PlayerLoadouts.PlayerLoadout loadout) {
        Super selected = loadout != null ? loadout.super : Super.None;
        BuildIconRows(quadrant, EquipmentCatalog.Supers, EquipmentCatalog.Supers.Length,
            EquipmentCatalog.SuperName, EquipmentIcons.GetSuper,
            value => value == selected,
            value => SetSuper(value), "Super", selected == Super.None);
    }

    private void BuildCharms(RectTransform quadrant, PlayerData.PlayerLoadouts.PlayerLoadout loadout) {
#if v1_3
        Charm selected = loadout != null && (loadout.charm == Charm.charm_curse || loadout.charm == Charm.charm_EX)
            ? Charm.charm_curse
            : (loadout != null ? loadout.charm : Charm.None);
#else
        Charm selected = loadout != null ? loadout.charm : Charm.None;
#endif
        BuildIconRows(quadrant, EquipmentCatalog.Charms, EquipmentCatalog.CharmColumns,
            EquipmentCatalog.CharmName, EquipmentIcons.GetCharm,
            value => value == selected,
            value => SetCharm(value), "Charm", selected == Charm.None);
    }

    private void BuildIconRows<T>(RectTransform quadrant, T[] values, int columns,
        Func<T, string> name, Func<T, Sprite> icon, Func<T, bool> selected,
        Action<T> choose, string groupName, bool noneSelected) {
        int rows = (values.Length + columns - 1) / columns;
        float width = quadrant.sizeDelta.x;
        float height = quadrant.sizeDelta.y;
        float padding = MenuTheme.EquipmentQuadrantPadding;
        float gap = MenuTheme.EquipmentButtonGap;
        float bodyTop = MenuTheme.EquipmentHeaderHeight + MenuTheme.EquipmentBodyGap;
        float rowGap = MenuTheme.EquipmentRowGap;
        float noneGap = MenuTheme.EquipmentNoneGap;
        float noneHeight = MenuTheme.EquipmentNoneHeight;
        float sizeByWidth = (width - padding * 2f - (columns - 1) * gap) / columns;
        float sizeByHeight = (height - bodyTop - padding - noneHeight - noneGap -
            (rows - 1) * rowGap) / rows;
        float size = Mathf.Clamp(Mathf.Min(sizeByWidth, sizeByHeight),
            32f, MenuTheme.EquipmentButtonMaxSize);

        for (int row = 0; row < rows; row++) {
            int start = row * columns;
            int count = Mathf.Min(columns, values.Length - start);
            float rowWidth = count * size + (count - 1) * gap;
            float x = (width - rowWidth) * 0.5f;
            float y = bodyTop + row * (size + rowGap);
            for (int column = 0; column < count; column++) {
                T value = values[start + column];
                CreateIconButton(quadrant, groupName + "_" + value, x, y, size,
                    name(value), icon(value), selected(value), () => choose(value));
                x += size + gap;
            }
        }

        float rowsBottom = bodyTop + rows * size + (rows - 1) * rowGap;
        CreateNoneButton(quadrant, groupName, (width - MenuTheme.EquipmentNoneWidth) * 0.5f,
            rowsBottom + noneGap, noneSelected);
    }

    private void CreateIconButton(RectTransform parent, string name, float x, float y, float size,
        string label, Sprite sprite, bool isSelected, Action onClick) {
        GameObject go = Ui.Create(name, parent);
        RectTransform rect = Ui.Rect(go);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(size, size);
        Ui.MakeButton(go, onClick, MenuTheme.ButtonBg);
        SetSelected(go, isSelected);

        GameObject iconGo = Ui.Create("Icon", go.transform);
        Ui.Stretch(iconGo);
        RectTransform iconRect = Ui.Rect(iconGo);
        float inset = Mathf.Min(10f, size * 0.15f);
        iconRect.offsetMin = new Vector2(inset, inset);
        iconRect.offsetMax = new Vector2(-inset, -inset);
        if (sprite != null) {
            Image icon = iconGo.AddComponent<Image>();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.color = Color.white;
            icon.raycastTarget = false;
        } else {
            Ui.Label(iconGo, label, MenuTheme.FontSizeTiny, MenuTheme.Text, TextAnchor.MiddleCenter);
        }
    }

    private void CreateNoneButton(RectTransform parent, string name, float x, float y, bool isSelected) {
        GameObject button = Ui.TextButton(parent, name + "_None", "None",
            MenuTheme.EquipmentNoneWidth, MenuTheme.EquipmentNoneHeight,
            () => SetNone(name), MenuTheme.FontSizeButton);
        RectTransform rect = Ui.Rect(button);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        SetSelected(button, isSelected);
    }

    private static void SetSelected(GameObject button, bool selected) {
        Image image = button.GetComponent<Image>();
        if (image != null) {
            image.color = selected ? MenuTheme.RowBgSelected : MenuTheme.ButtonBg;
        }
        Button component = button.GetComponent<Button>();
        if (component != null) {
            ColorBlock colors = component.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            colors.colorMultiplier = 1f;
            component.colors = colors;
        }
    }

    private void SetWeapon(bool primary, Weapon weapon) {
        if (PlayerData.Data == null || !PlayerData.Initialized) {
            return;
        }
        PlayerData.PlayerLoadouts.PlayerLoadout loadout = PlayerData.Data.Loadouts.GetPlayerLoadout(player);
        if (primary) {
            loadout.primaryWeapon = weapon;
        } else {
            loadout.secondaryWeapon = weapon;
        }
        PlayerData.SaveCurrentFile();
        refresh();
    }

    private void SetSuper(Super super) {
        if (PlayerData.Data == null || !PlayerData.Initialized) {
            return;
        }
        PlayerData.Data.Loadouts.GetPlayerLoadout(player).super = super;
        PlayerData.SaveCurrentFile();
        refresh();
    }

    private void SetCharm(Charm charm) {
        if (PlayerData.Data == null || !PlayerData.Initialized) {
            return;
        }
        PlayerData.Data.Loadouts.GetPlayerLoadout(player).charm = charm;
        PlayerData.SaveCurrentFile();
        refresh();
    }

    private void SetNone(string groupName) {
        if (groupName == "Weapon1") {
            SetWeapon(true, Weapon.None);
        } else if (groupName == "Weapon2") {
            SetWeapon(false, Weapon.None);
        } else if (groupName == "Super") {
            SetSuper(Super.None);
        } else if (groupName == "Charm") {
            SetCharm(Charm.None);
        }
    }
}
