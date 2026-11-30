using System;
using System.Collections.Generic;
using BepInEx.CupheadDebugMod.Components;
using BepInEx.CupheadDebugMod.Config;
using BepInEx.CupheadDebugMod.Rng;
using Rewired.Integration.UnityUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>
/// Hosts the in-game debug menu: a persistent screen-space uGUI canvas toggled with a
/// hotkey. Existing IMGUI overlays (Info HUD, toasts) are unaffected.
/// </summary>
public class DebugMenuRoot : PluginComponent {
    private static DebugMenuRoot activeRoot;
    private GameObject root;
    private Canvas menuCanvas;
    public bool IsOpen => open;
    public static bool MenuIsOpen() => activeRoot != null && activeRoot.open;
    private RectTransform windowRect;
    private Rect lastPaintedRect;
    private RngPage page;
    private Text titleLabel;
    private Text profileLabel;
    private Text footerStatus;
    private Text footerHint;
    private GameObject profilePrev;
    private GameObject profileNext;
    private GameObject profileGo;
    private Button copyToCustomButton;
    private bool open;
    private bool menuPausedTimeScale;
    private float timeScaleBeforeMenu = 1f;
    private bool prevCursorVisible;
    private CursorLockMode prevCursorLock;
    private RewiredStandaloneInputModule rewiredModule;
    private readonly HashSet<string> collapsedStageGroups = new HashSet<string>(StringComparer.Ordinal);
    private readonly List<BossTab> bossTabs = new List<BossTab>();
    private BossTab globalsTab;
    private BossTab equipmentTab;
    private RectTransform sidebarViewportRect;
    private RectTransform sidebarListRect;
    private RectTransform sidebarTrackRect;
    private RectTransform sidebarThumbRect;
    private float sidebarScrollY;
    private bool sidebarThumbDrag;
    private float sidebarThumbGrabOffset;

    /// <summary>One selectable boss row in the sidebar; the selected one is highlighted.</summary>
    private sealed class BossTab {
        public string StageId;
        public float Y;
        public Image Highlight;
        public Text Label;
    }

    private void Awake() {
        activeRoot = this;
        HookHelper.ActiveSceneChanged(() => {
            if (open) {
                EnableMouseInput();
            }
        });
    }

    private void OnDestroy() {
        if (activeRoot == this) {
            activeRoot = null;
        }
        if (menuPausedTimeScale) {
            Time.timeScale = timeScaleBeforeMenu;
            menuPausedTimeScale = false;
        }
    }

    private void Open() {
        ApplyMenuTimeScale();
        RngProfiles.Initialize();
        EquipmentIcons.EnsureLoaded(() => {
            if (open && page != null && page.ShowingEquipment) {
                page.Refresh();
            }
        });
        EnsureUi();
        prevCursorVisible = Cursor.visible;
        prevCursorLock = Cursor.lockState;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        EnableMouseInput();
        // resize + rescale for the current screen (also covers resolutions changed while
        // the menu was closed); page.Refresh below rebuilds with the new content width
        UpdateCanvasScale();
        root.SetActive(true);
        page.Refresh();
        open = true;
        ApplyMenuTimeScale();
    }

    private void Close() {
        open = false;
        if (menuPausedTimeScale) {
            Time.timeScale = timeScaleBeforeMenu;
            menuPausedTimeScale = false;
        }
        UiTextEdit.Cancel();
        UiPasteBox.Cancel();
        UiTooltip.Hide();
        if (root != null) {
            root.SetActive(false);
        }
        Cursor.visible = prevCursorVisible;
        Cursor.lockState = prevCursorLock;
        RestoreMouseInput();
    }

    private void Update() {
        if (Settings.RngMenu.IsDownEx()) {
            if (open) {
                Close();
            } else {
                Open();
            }
            return;
        }
        if (open && Input.GetKeyDown(KeyCode.Escape)) {
            Close();
            return;
        }
        if (!open) {
            return;
        }
        ApplyMenuTimeScale();
        UiTextEdit.Tick();
        UiPasteBox.Tick();
        UiCaret.Tick();
        UiSliderField.Tick();
        TickSidebarScroll();
        UpdateCanvasScale();
    }

    private void LateUpdate() {
        if (open) {
            ApplyMenuTimeScale();
        }
    }

    private void ApplyMenuTimeScale() {
        if (Settings.PauseGameWhileMenuOpen.Value) {
            if (!menuPausedTimeScale) {
                timeScaleBeforeMenu = Time.timeScale;
                menuPausedTimeScale = true;
            }
            Time.timeScale = 0f;
        } else if (menuPausedTimeScale) {
            Time.timeScale = timeScaleBeforeMenu;
            menuPausedTimeScale = false;
        }
    }

    /// <summary>
    /// Recomputes the canvas scale and window placement from the actively painted scene -
    /// the main camera's pixel rect, the same source the IMGUI panels use in
    /// DebugInfo.GameAreaRect. CanvasScaler misses resolution changes the game drives
    /// itself on this engine version, and the painted area can letterbox inside the
    /// window, so both the scale and the window placement follow the camera.
    /// </summary>
    private void UpdateCanvasScale() {
        if (menuCanvas == null || windowRect == null) {
            return;
        }
        Camera cam = Camera.main;
        Rect painted = cam != null ? cam.pixelRect : new Rect(0f, 0f, Screen.width, Screen.height);
        if (painted.width <= 0f || painted.height <= 0f) {
            return;
        }
        if (painted == lastPaintedRect) {
            return;
        }
        lastPaintedRect = painted;

        // canvas units stay "1080p pixels" of the painted scene, so fonts and fixed
        // widgets scale with it
        menuCanvas.scaleFactor = painted.height / MenuTheme.ReferenceHeight;

        // the window keeps the same share of the painted area in both axes and hugs its
        // right edge, vertically centered in it
        float widthUnits = painted.width * MenuTheme.ReferenceHeight / painted.height;
        windowRect.sizeDelta = new Vector2(
            widthUnits * MenuTheme.WindowWidthFraction,
            MenuTheme.ReferenceHeight * MenuTheme.WindowHeightFraction);
        windowRect.anchoredPosition = new Vector2(
            (painted.xMax - Screen.width) / menuCanvas.scaleFactor - MenuTheme.Padding,
            (painted.center.y - Screen.height * 0.5f) / menuCanvas.scaleFactor);

        // sliders and other fixed-width controls are computed from the row width at build
        // time, so the page has to rebuild for the new content width
        if (page != null) {
            page.ContentWidth = windowRect.sizeDelta.x - MenuTheme.SidebarWidth;
            if (open) {
                page.Refresh();
            }
        }
    }

    private void EnableMouseInput() {
        rewiredModule = LevelSelectorFixer.FindInputModule();
        if (rewiredModule != null) {
            LevelSelectorFixer.ApplyMouseInput(true);
            return;
        }

        // Rare fallback: no game input module at all, provide a minimal one for the menu.
        if (FindObjectOfType<EventSystem>() == null) {
            GameObject eventSystem = new GameObject("DebugModEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            UnityEngine.Object.DontDestroyOnLoad(eventSystem);
        }
    }

    private void RestoreMouseInput() {
        rewiredModule = LevelSelectorFixer.FindInputModule();
        LevelSelectorFixer.ApplyMouseInput(false);
    }

    private void EnsureUi() {
        if (root != null) {
            return;
        }

        root = new GameObject("DebugModMenu", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        UnityEngine.Object.DontDestroyOnLoad(root);

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        menuCanvas = canvas;

        // Backdrop: swallows clicks so they cannot reach the game while the menu is open.
        GameObject backdrop = Ui.Create("Backdrop", root.transform);
        Ui.Stretch(backdrop);
        Image backdropImage = backdrop.AddComponent<Image>();
        backdropImage.color = MenuTheme.Backdrop;
        backdropImage.raycastTarget = true;

        GameObject window = Ui.Create("Window", root.transform);
        // right-aligned: the left side of the screen stays clear for the Info HUD panels;
        // UpdateCanvasScale sizes it as a fraction of the screen
        windowRect = Ui.Rect(window);
        windowRect.anchorMin = new Vector2(1f, 0.5f);
        windowRect.anchorMax = new Vector2(1f, 0.5f);
        windowRect.pivot = new Vector2(1f, 0.5f);
        windowRect.anchoredPosition = new Vector2(-MenuTheme.Padding, 0f);
        Ui.Panel(window, MenuTheme.WindowBg).raycastTarget = true;

        BuildHeader(window);
        BuildSidebar(window);
        BuildFooter(window);
        BuildContent(window);
        HighlightStage();
        UpdateCanvasScale();
    }

    private void BuildHeader(GameObject window) {
        GameObject header = Ui.Create("Header", window.transform);
        Ui.Band(header, 0f, MenuTheme.HeaderHeight);
        Ui.Panel(header, MenuTheme.HeaderBg);

        GameObject title = Ui.Create("Title", header.transform);
        RectTransform titleRect = Ui.Rect(title);
        titleRect.anchorMin = new Vector2(0f, 0.5f);
        titleRect.anchorMax = new Vector2(1f, 0.5f);
        titleRect.pivot = new Vector2(0f, 0.5f);
        titleRect.offsetMin = new Vector2(MenuTheme.Padding, 0f);
        titleRect.offsetMax = new Vector2(-530f, 0f);
        titleLabel = Ui.Label(title, "Cuphead DebugMod - Stages", MenuTheme.FontSizeTitle, MenuTheme.Accent, TextAnchor.MiddleLeft);

        GameObject prev = Ui.Create("ProfilePrev", header.transform);
        profilePrev = prev;
        RectTransform prevRect = Ui.Rect(prev);
        prevRect.anchorMin = new Vector2(1f, 0.5f);
        prevRect.anchorMax = new Vector2(1f, 0.5f);
        prevRect.pivot = new Vector2(1f, 0.5f);
        prevRect.anchoredPosition = new Vector2(-300f, 0f);
        prevRect.sizeDelta = new Vector2(MenuTheme.ControlSize, MenuTheme.ControlSize);
        Ui.MakeButton(prev, () => page.CycleProfile(-1), MenuTheme.ButtonBg);
        BuildHeaderArrow(prev.transform, UiIcons.TriangleLeft);

        GameObject next = Ui.Create("ProfileNext", header.transform);
        profileNext = next;
        RectTransform nextRect = Ui.Rect(next);
        nextRect.anchorMin = new Vector2(1f, 0.5f);
        nextRect.anchorMax = new Vector2(1f, 0.5f);
        nextRect.pivot = new Vector2(1f, 0.5f);
        nextRect.anchoredPosition = new Vector2(-56f, 0f);
        nextRect.sizeDelta = new Vector2(MenuTheme.ControlSize, MenuTheme.ControlSize);
        Ui.MakeButton(next, () => page.CycleProfile(1), MenuTheme.ButtonBg);
        BuildHeaderArrow(next.transform, UiIcons.TriangleRight);

        GameObject profileGo = Ui.Create("ProfileLabel", header.transform);
        this.profileGo = profileGo;
        RectTransform profileRect = Ui.Rect(profileGo);
        profileRect.anchorMin = new Vector2(1f, 0.5f);
        profileRect.anchorMax = new Vector2(1f, 0.5f);
        profileRect.pivot = new Vector2(1f, 0.5f);
        profileRect.anchoredPosition = new Vector2(-100f, 0f);
        profileRect.sizeDelta = new Vector2(190f, MenuTheme.ControlSize);
        profileLabel = Ui.Label(profileGo, "", MenuTheme.FontSizeLabel, MenuTheme.Text, TextAnchor.MiddleCenter);

        copyToCustomButton = Ui.TextButton(header.transform, "CopyToCustom", "Copy to Custom", 170f, MenuTheme.ControlSize, () => page.CopyToCustom(), MenuTheme.FontSizeSmall).GetComponent<Button>();
        RectTransform copyRect = Ui.Rect(copyToCustomButton.gameObject);
        copyRect.anchorMin = new Vector2(1f, 0.5f);
        copyRect.anchorMax = new Vector2(1f, 0.5f);
        copyRect.pivot = new Vector2(1f, 0.5f);
        copyRect.anchoredPosition = new Vector2(-344f, 0f);
        copyToCustomButton.gameObject.SetActive(false);

        GameObject close = Ui.Create("Close", header.transform);
        RectTransform closeRect = Ui.Rect(close);
        closeRect.anchorMin = new Vector2(1f, 0.5f);
        closeRect.anchorMax = new Vector2(1f, 0.5f);
        closeRect.pivot = new Vector2(1f, 0.5f);
        closeRect.anchoredPosition = new Vector2(-MenuTheme.Padding, 0f);
        closeRect.sizeDelta = new Vector2(MenuTheme.ControlSize, MenuTheme.ControlSize);
        Ui.MakeButton(close, () => Close(), MenuTheme.ButtonBg);
        GameObject closeLabel = Ui.Create("Label", close.transform);
        Ui.Stretch(closeLabel);
        Ui.Label(closeLabel, "X", MenuTheme.FontSizeButton, MenuTheme.Text, TextAnchor.MiddleCenter);
    }

    private void BuildHeaderArrow(Transform buttonTransform, Sprite sprite) {
        GameObject iconGo = Ui.Create("Icon", buttonTransform);
        RectTransform iconRect = Ui.Rect(iconGo);
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = Vector2.zero;
        iconRect.sizeDelta = new Vector2(10f, 10f);
        Image icon = iconGo.AddComponent<Image>();
        icon.sprite = sprite;
        icon.color = MenuTheme.Text;
        icon.raycastTarget = false;
        Button button = buttonTransform.GetComponent<Button>();
        if (button != null) {
            button.targetGraphic = icon;
        }
    }

    private void BuildSidebar(GameObject window) {
        GameObject sidebar = Ui.Create("Sidebar", window.transform);
        RectTransform sidebarRect = Ui.Rect(sidebar);
        sidebarRect.anchorMin = new Vector2(0f, 0f);
        sidebarRect.anchorMax = new Vector2(0f, 1f);
        sidebarRect.offsetMin = new Vector2(0f, MenuTheme.FooterHeight);
        sidebarRect.offsetMax = new Vector2(MenuTheme.SidebarWidth, -MenuTheme.HeaderHeight);
        Ui.Panel(sidebar, MenuTheme.SidebarBg);

        const float navTop = 4f;
        float navStep = MenuTheme.RowHeight + 4f;
        globalsTab = BuildUtilityButton(sidebar, "Globals", "Globals", navTop, SelectGlobals);
        equipmentTab = BuildUtilityButton(sidebar, "Equipment", "Equipment", navTop + navStep, SelectEquipment);
        float rngHeaderY = navTop + navStep * 2f;
        GameObject sectionTitle = Ui.Create("SectionTitle", sidebar.transform);
        Ui.Band(sectionTitle, rngHeaderY, 38f);
        Ui.Panel(sectionTitle, MenuTheme.SectionBg);
        GameObject sectionLabel = Ui.Create("Label", sectionTitle.transform);
        Ui.Stretch(sectionLabel);
        Ui.Label(sectionLabel, "Stages", MenuTheme.FontSizeLabel, MenuTheme.Text, TextAnchor.MiddleLeft);
        RectTransform sectionLabelRect = Ui.Rect(sectionLabel);
        sectionLabelRect.offsetMin = new Vector2(MenuTheme.Padding, 0f);

        // the stage list scrolls inside a masked viewport: with 15+ stages it no longer
        // fits the sidebar's height, so the wheel and a draggable thumb move the list
        GameObject viewport = Ui.Create("SidebarViewport", sidebar.transform);
        sidebarViewportRect = Ui.Rect(viewport);
        sidebarViewportRect.anchorMin = new Vector2(0f, 0f);
        sidebarViewportRect.anchorMax = new Vector2(1f, 1f);
        sidebarViewportRect.offsetMin = new Vector2(0f, 0f);
        sidebarViewportRect.offsetMax = new Vector2(-12f, -(rngHeaderY + 38f));
        viewport.AddComponent<RectMask2D>();

        GameObject list = Ui.Create("SidebarList", viewport.transform);
        sidebarListRect = Ui.Rect(list);
        sidebarListRect.anchorMin = new Vector2(0f, 1f);
        sidebarListRect.anchorMax = new Vector2(1f, 1f);
        sidebarListRect.pivot = new Vector2(0f, 1f);
        sidebarListRect.offsetMin = new Vector2(0f, 0f);
        sidebarListRect.offsetMax = new Vector2(0f, 0f);

        RebuildSidebarStages(list);

        // the scrollbar track hugs the sidebar's right edge, over the viewport
        GameObject track = Ui.Create("SidebarScrollTrack", sidebar.transform);
        sidebarTrackRect = Ui.Rect(track);
        sidebarTrackRect.anchorMin = new Vector2(1f, 0f);
        sidebarTrackRect.anchorMax = new Vector2(1f, 1f);
        sidebarTrackRect.pivot = new Vector2(1f, 0.5f);
        sidebarTrackRect.anchoredPosition = Vector2.zero;
        sidebarTrackRect.sizeDelta = new Vector2(10f, 0f);
        sidebarTrackRect.offsetMax = new Vector2(0f, -(rngHeaderY + 38f));
        Ui.Panel(track, MenuTheme.WindowBg);

        GameObject thumb = Ui.Create("Thumb", track.transform);
        sidebarThumbRect = Ui.Rect(thumb);
        sidebarThumbRect.anchorMin = new Vector2(0.5f, 1f);
        sidebarThumbRect.anchorMax = new Vector2(0.5f, 1f);
        sidebarThumbRect.pivot = new Vector2(0.5f, 1f);
        sidebarThumbRect.anchoredPosition = new Vector2(0f, 0f);
        sidebarThumbRect.sizeDelta = new Vector2(8f, 60f);
        Ui.Panel(thumb, MenuTheme.ButtonBg);
        ApplySidebarScroll();
    }

    private void RebuildSidebarStages(GameObject list) {
        for (int i = list.transform.childCount - 1; i >= 0; i--) {
            UnityEngine.Object.DestroyImmediate(list.transform.GetChild(i).gameObject);
        }
        bossTabs.Clear();

        float y = 4f;
        foreach (StageGroup group in StageCatalog.Groups) {
            bool expanded = !collapsedStageGroups.Contains(group.Label);
            BuildStageGroupHeader(list, group, y, expanded);
            y += 42f;
            if (!expanded) {
                continue;
            }
            foreach (StageDefinition stage in group.Stages) {
                BuildBossTab(list, stage.Id, stage.Label, y);
                y += MenuTheme.SidebarStageStep;
            }
        }

        sidebarListRect.sizeDelta = new Vector2(0f, y + 8f);
        float maxScroll = Mathf.Max(0f, sidebarListRect.rect.height - sidebarViewportRect.rect.height);
        sidebarScrollY = Mathf.Clamp(sidebarScrollY, 0f, maxScroll);
        ApplySidebarScroll();
        HighlightStage(scrollIntoView: false);
    }

    private void BuildStageGroupHeader(GameObject list, StageGroup group, float y, bool expanded) {
        GameObject row = Ui.Row(list.transform, "Group_" + group.Label, MenuTheme.SectionBg, y, 38f);
        Ui.MakeButton(row, () => ToggleStageGroup(group.Label), MenuTheme.SectionBg);

        GameObject iconGo = Ui.Create("Expand", row.transform);
        Ui.PlaceLeft(iconGo, 8f);
        RectTransform iconRect = Ui.Rect(iconGo);
        iconRect.sizeDelta = new Vector2(12f, 12f);
        Image icon = iconGo.AddComponent<Image>();
        icon.sprite = expanded ? UiIcons.TriangleDown : UiIcons.TriangleRight;
        icon.color = MenuTheme.Text;
        icon.raycastTarget = false;

        GameObject labelGo = Ui.Create("Label", row.transform);
        Ui.Stretch(labelGo);
        Ui.Label(labelGo, group.Label, MenuTheme.FontSizeButton, MenuTheme.Text, TextAnchor.MiddleLeft);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.offsetMin = new Vector2(28f, 0f);
        labelRect.offsetMax = new Vector2(-8f, 0f);
    }

    private void ToggleStageGroup(string groupLabel) {
        if (!collapsedStageGroups.Add(groupLabel)) {
            collapsedStageGroups.Remove(groupLabel);
        }
        RebuildSidebarStages(sidebarListRect.gameObject);
    }

    /// <summary>Scroll state for the sidebar stage list: the wheel moves it when the
    /// pointer is over the list, and the thumb can be grabbed and dragged.</summary>
    private void TickSidebarScroll() {
        if (sidebarListRect == null || sidebarViewportRect == null || sidebarThumbRect == null || sidebarTrackRect == null) {
            return;
        }

        float viewportHeight = sidebarViewportRect.rect.height;
        float contentHeight = sidebarListRect.rect.height;
        float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
        float trackHeight = sidebarTrackRect.rect.height;

        if (maxScroll > 0f && !sidebarThumbDrag && ContainsPoint(sidebarViewportRect, Input.mousePosition)) {
            sidebarScrollY = Mathf.Clamp(sidebarScrollY - Input.mouseScrollDelta.y * 48f, 0f, maxScroll);
            ApplySidebarScroll();
        }

        if (sidebarThumbDrag) {
            if (!Input.GetMouseButton(0)) {
                sidebarThumbDrag = false;
            } else {
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(sidebarTrackRect, Input.mousePosition, null, out local);
                float thumbHeight = ThumbHeight(viewportHeight, contentHeight, trackHeight);
                float pointerFromTop = trackHeight / 2f - local.y;
                float fromTop = Mathf.Clamp(pointerFromTop - sidebarThumbGrabOffset, 0f, trackHeight - thumbHeight);
                sidebarScrollY = maxScroll > 0f ? fromTop / Mathf.Max(1f, trackHeight - thumbHeight) * maxScroll : 0f;
                ApplySidebarScroll();
            }
        } else if (maxScroll > 0f && Input.GetMouseButtonDown(0) && ContainsPoint(sidebarThumbRect, Input.mousePosition)) {
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(sidebarTrackRect, Input.mousePosition, null, out local);
            float thumbHeight = ThumbHeight(viewportHeight, contentHeight, trackHeight);
            float thumbTop = sidebarScrollY / Mathf.Max(1f, maxScroll) * (trackHeight - thumbHeight);
            sidebarThumbGrabOffset = trackHeight / 2f - local.y - thumbTop;
            sidebarThumbDrag = true;
        }
    }

    private static float ThumbHeight(float viewportHeight, float contentHeight, float trackHeight) {
        if (contentHeight <= 0f) {
            return trackHeight;
        }
        return Mathf.Max(30f, trackHeight * Mathf.Clamp01(viewportHeight / contentHeight));
    }

    private void ApplySidebarScroll() {
        if (sidebarListRect == null || sidebarViewportRect == null || sidebarThumbRect == null || sidebarTrackRect == null) {
            return;
        }
        float viewportHeight = sidebarViewportRect.rect.height;
        float contentHeight = sidebarListRect.rect.height;
        float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
        float trackHeight = sidebarTrackRect.rect.height;
        float thumbHeight = ThumbHeight(viewportHeight, contentHeight, trackHeight);

        sidebarListRect.anchoredPosition = new Vector2(0f, sidebarScrollY);
        float thumbTop = maxScroll > 0f ? sidebarScrollY / maxScroll * (trackHeight - thumbHeight) : 0f;
        sidebarThumbRect.sizeDelta = new Vector2(8f, thumbHeight);
        sidebarThumbRect.anchoredPosition = new Vector2(0f, -thumbTop);
    }

    private static bool ContainsPoint(RectTransform rect, Vector2 screenPoint) {
        if (rect == null) {
            return false;
        }
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, null, out local);
        Rect area = rect.rect;
        return area.Contains(local);
    }

    private BossTab BuildUtilityButton(GameObject sidebar, string name, string label, float y, Action onClick) {
        BossTab tab = new BossTab();
        tab.StageId = null;

        GameObject row = Ui.Create(name, sidebar.transform);
        RectTransform rowRect = Ui.Rect(row);
        rowRect.anchorMin = new Vector2(0f, 1f);
        rowRect.anchorMax = new Vector2(1f, 1f);
        rowRect.pivot = new Vector2(0f, 1f);
        rowRect.anchoredPosition = new Vector2(0f, -y);
        rowRect.sizeDelta = new Vector2(0f, MenuTheme.RowHeight);
        Ui.MakeButton(row, onClick, MenuTheme.GlobalsButtonBg);

        GameObject highlightGo = Ui.Create("Highlight", row.transform);
        Ui.Stretch(highlightGo);
        tab.Highlight = Ui.Panel(highlightGo, MenuTheme.GlobalsButtonSelectedBg);
        RectTransform highlightRect = tab.Highlight.rectTransform;
        highlightRect.offsetMin = new Vector2(3f, 3f);
        highlightRect.offsetMax = new Vector2(-3f, -3f);

        GameObject labelGo = Ui.Create("Label", row.transform);
        Ui.Stretch(labelGo);
        tab.Label = Ui.Label(labelGo, label, MenuTheme.FontSizeLabel,
            MenuTheme.Text, TextAnchor.MiddleCenter);
        return tab;
    }

    private void BuildBossTab(GameObject sidebar, string stageId, string label, float y) {
        BossTab tab = new BossTab();
        tab.StageId = stageId;
        tab.Y = y;

        GameObject row = Ui.Create("Boss_" + stageId, sidebar.transform);
        RectTransform rowRect = Ui.Rect(row);
        rowRect.anchorMin = new Vector2(0f, 1f);
        rowRect.anchorMax = new Vector2(1f, 1f);
        rowRect.pivot = new Vector2(0f, 1f);
        rowRect.anchoredPosition = new Vector2(0f, -y);
        rowRect.sizeDelta = new Vector2(0f, MenuTheme.SidebarStageHeight);

        // the row's own image carries the hover tint; the highlight child paints the
        // selection on top of it (invisible until selected)
        GameObject highlightGo = Ui.Create("Highlight", row.transform);
        Ui.Stretch(highlightGo);
        tab.Highlight = Ui.Panel(highlightGo, MenuTheme.Accent);
        RectTransform highlightRect = tab.Highlight.rectTransform;
        highlightRect.offsetMin = new Vector2(3f, 3f);
        highlightRect.offsetMax = new Vector2(-3f, -3f);

        GameObject labelGo = Ui.Create("Label", row.transform);
        Ui.Stretch(labelGo);
        tab.Label = Ui.Label(labelGo, label, MenuTheme.FontSizeSidebarStage, MenuTheme.Text, TextAnchor.MiddleLeft);
        RectTransform labelRect = Ui.Rect(labelGo);
        labelRect.offsetMin = new Vector2(MenuTheme.Padding + 12f, 0f);

        string captured = stageId;
        Ui.MakeButton(row, () => SelectStage(captured), MenuTheme.ButtonBg);

        bossTabs.Add(tab);
    }

    private void SelectStage(string stageId) {
        if (page != null && page.SelectStage(stageId)) {
            HighlightStage();
        }
    }

    private void SelectGlobals() {
        if (page != null && page.SelectGlobals()) {
            HighlightStage();
        }
    }

    private void SelectEquipment() {
        if (page != null && page.SelectEquipment()) {
            HighlightStage();
        }
    }

    private static void PrepareDirectStageLoad() {
        PlayerData.inGame = true;
        PlayerManager.SetPlayerCanJoin(PlayerId.PlayerOne, true, false);
        PlayerManager.SetPlayerCanSwitch(PlayerId.PlayerOne, false);
        PlayerManager.ClearJoinPrompt();
        if (StartScreenAudio.Instance != null) {
            UnityEngine.Object.Destroy(StartScreenAudio.Instance.gameObject);
        }
        Level.ResetPreviousLevelInfo();
#if v1_3
        DLCManager.RefreshDLC();
#endif
    }

    private void LoadStage(string stageId, Level.Mode mode, StageLoadOptions options) {
        StageDefinition stage;
        if (!StageCatalog.TryGet(stageId, out stage)) {
            return;
        }
        Level.Mode loadMode = stage.FixedMode ?? mode;
        bool sameScene = stage.GameLevel.HasValue && Level.Current != null &&
            Level.Current.CurrentLevel == stage.GameLevel.Value;
        if (stage.DicePalace) {
            if (sameScene) {
                DicePalaceLoadOptions.ClearLoadedStats();
                if (stageId == RngSpots.DiceMainPage) {
                    DicePalaceMainLevelGameInfo.CleanUpRetry();
                }
            }
            if (options != null && options.DicePalace != null) {
                options.DicePalace.Apply(stageId == RngSpots.DiceMainPage);
            }
        } else {
            DicePalaceLoadOptions.ClearLast();
        }

        if (stage.GameLevel.HasValue) {
            Level.SetCurrentMode(loadMode);
            bool guardTiming = stage.GameLevel.Value == Levels.Tutorial ||
                stage.GameLevel.Value == Levels.ShmupTutorial ||
                stage.GameLevel.Value == Levels.House;
#if v1_3
            guardTiming = guardTiming || stage.GameLevel.Value == Levels.ChaliceTutorial ||
                stage.GameLevel.Value == Levels.ChessCastle;
#endif
            if (guardTiming) {
                StageLoadTiming.Request(stage.GameLevel.Value);
            } else {
                StageLoadTiming.Clear();
            }
        } else {
            StageLoadTiming.Clear();
        }
        if (stage.GameLevel == Levels.Mausoleum) {
            MausoleumLoadOverride.Request(loadMode);
        } else {
            MausoleumLoadOverride.Clear();
        }
        if (stage.OptionsKind == StageOptionsKind.DiceGate && options != null) {
            DiceGateLoadOverride.Request(options.DiceGate);
        } else {
            DiceGateLoadOverride.Clear();
        }
        if (stage.OptionsKind == StageOptionsKind.Scoreboard && options != null) {
            WinScreenLoadOverride.Request(options.Scoreboard, loadMode);
        } else {
            WinScreenLoadOverride.Clear();
        }

        PrepareDirectStageLoad();
        Close();
        if (stage.DicePalace && sameScene && stage.GameLevel.HasValue) {
            LoopLastScene.RunUnlooped(() => DicePalaceLoadOptions.LoadWithRetryTiming(stage.GameLevel.Value));
            return;
        }

        Scenes scene;
        if (stage.GameLevel.HasValue) {
            SceneLoader.SetCurrentLevel(stage.GameLevel.Value);
            scene = EnumUtils.Parse<Scenes>(LevelProperties.GetLevelScene(stage.GameLevel.Value));
        } else {
            scene = stage.Scene.Value;
        }
        LoopLastScene.RunUnlooped(() => {
            if (stage.OptionsKind == StageOptionsKind.Scoreboard) {
                SceneLoader.LoadScene(scene, SceneLoader.Transition.Fade, SceneLoader.Transition.Fade,
                    SceneLoader.Icon.None);
            } else {
                SceneLoader.LoadScene(scene, SceneLoader.Transition.Iris, SceneLoader.Transition.Iris,
                    SceneLoader.Icon.Hourglass);
            }
        });
    }

    private void HighlightStage(bool scrollIntoView = true) {
        if (page == null) {
            return;
        }
        bool globals = page.ShowingGlobals;
        bool equipment = page.ShowingEquipment;
        bool stage = !globals && !equipment;
        SetProfileControlsVisible(stage);
        titleLabel.text = globals
            ? "Cuphead DebugMod - Globals"
            : (equipment ? "Cuphead DebugMod - Equipment" : "Cuphead DebugMod - Stages");
        footerHint.text = globals
            ? "F7 close - global settings save automatically to the BepInEx config"
            : (equipment
                ? "Equipment changes apply to the selected player and save to the current save file"
                : "F7 close - edits save to BepInEx/config/Cuphead.DebugMod/rng_profiles.cfg");

        if (globalsTab != null) {
            globalsTab.Highlight.enabled = globals;
            globalsTab.Label.color = globals ? MenuTheme.WindowBg : MenuTheme.Text;
        }
        if (equipmentTab != null) {
            equipmentTab.Highlight.enabled = equipment;
            equipmentTab.Label.color = equipment ? MenuTheme.WindowBg : MenuTheme.Text;
        }

        string selected = page.SelectedStage;
        BossTab selectedTab = null;
        foreach (BossTab tab in bossTabs) {
            bool active = stage && tab.StageId == selected;
            tab.Highlight.enabled = active;
            tab.Label.color = active ? MenuTheme.WindowBg : MenuTheme.Text;
            if (active) {
                selectedTab = tab;
            }
        }
        if (scrollIntoView && stage && selectedTab != null && sidebarViewportRect != null && sidebarListRect != null) {
            float viewportHeight = sidebarViewportRect.rect.height;
            float maxScroll = Mathf.Max(0f, sidebarListRect.rect.height - viewportHeight);
            float rowBottom = selectedTab.Y + MenuTheme.SidebarStageHeight;
            if (selectedTab.Y < sidebarScrollY) {
                sidebarScrollY = selectedTab.Y;
            } else if (rowBottom > sidebarScrollY + viewportHeight) {
                sidebarScrollY = rowBottom - viewportHeight;
            }
            sidebarScrollY = Mathf.Clamp(sidebarScrollY, 0f, maxScroll);
            ApplySidebarScroll();
        }
    }

    private void SetProfileControlsVisible(bool visible) {
        if (profilePrev != null) {
            profilePrev.SetActive(visible);
        }
        if (profileNext != null) {
            profileNext.SetActive(visible);
        }
        if (profileGo != null) {
            profileGo.SetActive(visible);
        }
    }

    private void BuildFooter(GameObject window) {
        GameObject footer = Ui.Create("Footer", window.transform);
        RectTransform footerRect = Ui.Rect(footer);
        footerRect.anchorMin = new Vector2(0f, 0f);
        footerRect.anchorMax = new Vector2(1f, 0f);
        footerRect.pivot = new Vector2(0.5f, 0f);
        footerRect.anchoredPosition = Vector2.zero;
        footerRect.sizeDelta = new Vector2(0f, MenuTheme.FooterHeight);
        Ui.Panel(footer, MenuTheme.HeaderBg);

        GameObject hint = Ui.Create("Hint", footer.transform);
        RectTransform hintRect = Ui.Rect(hint);
        hintRect.anchorMin = new Vector2(0f, 0.5f);
        hintRect.anchorMax = new Vector2(1f, 0.5f);
        hintRect.pivot = new Vector2(0f, 0.5f);
        hintRect.offsetMin = new Vector2(MenuTheme.Padding, 0f);
        hintRect.offsetMax = new Vector2(-340f, 0f);
        footerHint = Ui.Label(hint, "F7 close - edits save to BepInEx/config/Cuphead.DebugMod/rng_profiles.cfg", MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleLeft);

        GameObject status = Ui.Create("Status", footer.transform);
        RectTransform statusRect = Ui.Rect(status);
        statusRect.anchorMin = new Vector2(1f, 0.5f);
        statusRect.anchorMax = new Vector2(1f, 0.5f);
        statusRect.pivot = new Vector2(1f, 0.5f);
        statusRect.anchoredPosition = new Vector2(-MenuTheme.Padding, 0f);
        statusRect.sizeDelta = new Vector2(320f, MenuTheme.FooterHeight);
        footerStatus = Ui.Label(status, "", MenuTheme.FontSizeSmall, MenuTheme.TextDim, TextAnchor.MiddleRight);
    }

    private void BuildContent(GameObject window) {
        GameObject tabs = Ui.Create("DifficultyTabs", window.transform);
        RectTransform tabsRect = Ui.Rect(tabs);
        tabsRect.anchorMin = new Vector2(0f, 1f);
        tabsRect.anchorMax = new Vector2(1f, 1f);
        tabsRect.pivot = new Vector2(0f, 1f);
        tabsRect.offsetMin = new Vector2(MenuTheme.SidebarWidth, -MenuTheme.HeaderHeight - MenuTheme.DifficultyTabsHeight);
        tabsRect.offsetMax = new Vector2(0f, -MenuTheme.HeaderHeight);
        Ui.Panel(tabs, MenuTheme.WindowBg);

        GameObject scroll = Ui.Create("Scroll", window.transform);
        RectTransform scrollRect = Ui.Rect(scroll);
        scrollRect.anchorMin = new Vector2(0f, 0f);
        scrollRect.anchorMax = new Vector2(1f, 1f);
        scrollRect.offsetMin = new Vector2(MenuTheme.SidebarWidth, MenuTheme.FooterHeight + MenuTheme.DifficultyTabsHeight);
        scrollRect.offsetMax = new Vector2(0f, -MenuTheme.HeaderHeight - MenuTheme.DifficultyTabsHeight);

        ScrollRect scrollRectComponent = scroll.AddComponent<ScrollRect>();
        scrollRectComponent.horizontal = false;
        scrollRectComponent.vertical = true;
        scrollRectComponent.movementType = ScrollRect.MovementType.Clamped;
        scrollRectComponent.scrollSensitivity = 30f;

        GameObject viewport = Ui.Create("Viewport", scroll.transform);
        Ui.Stretch(viewport);
        Image viewportImage = viewport.AddComponent<Image>();
        viewportImage.color = MenuTheme.WindowBg;
        viewportImage.raycastTarget = true;
        viewport.AddComponent<RectMask2D>();

        GameObject content = Ui.Create("Content", viewport.transform);
        RectTransform contentRect = Ui.Rect(content);
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;

        scrollRectComponent.viewport = viewport.GetComponent<RectTransform>();
        scrollRectComponent.content = contentRect;

        page = new RngPage(contentRect, tabsRect, profileLabel, footerStatus, copyToCustomButton, LoadStage);
    }
}
