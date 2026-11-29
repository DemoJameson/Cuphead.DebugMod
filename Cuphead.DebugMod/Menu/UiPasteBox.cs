using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>
/// Caret-aware multiline paste box for platform rows. Only digits and newlines survive;
/// the buffer persists per box key across menu rebuilds.
/// </summary>
internal static class UiPasteBox {
    private const int MaxCharacters = 4000;

    private static readonly Dictionary<string, string> buffers = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> caretPositions = new Dictionary<string, int>(StringComparer.Ordinal);

    private static string activeKey;
    private static UiTextBuffer editBuffer;
    private static Text activeText;
    private static Image activeBackground;
    private static Image activeFrame;
    private static RectTransform activeContent;
    private static ScrollRect activeScroll;
    private static UiCaret activeCaret;
    private static int autoScrolledLine = -1;

    public static bool IsEditing {
        get { return activeKey != null; }
    }

    public static string Buffer(string key) {
        string value;
        return buffers.TryGetValue(key, out value) ? value : "";
    }

    public static string DisplayText(string key) {
        string value = Buffer(key);
        if (activeKey == key) {
            return value;
        }
        return value.Length == 0 ? "click, then type or Ctrl+V" : value;
    }

    public static void Register(string key, Text text, Image background, Image frame,
        ScrollRect scroll, UiCaret caret) {
        if (activeKey != key) {
            return;
        }
        activeText = text;
        activeBackground = background;
        activeFrame = frame;
        activeContent = scroll != null ? scroll.content : null;
        activeScroll = scroll;
        activeCaret = caret;
        if (activeBackground != null) {
            activeBackground.color = new Color(0.34f, 0.30f, 0.16f);
        }
        if (activeFrame != null) {
            activeFrame.color = MenuTheme.Accent;
        }
        if (activeCaret != null) {
            activeCaret.SetEditing(true);
        }
        RefreshText(false);
    }

    public static void ResizeBuffer(string key, RectTransform content, float viewportHeight) {
        Text text = content.GetComponent<Text>();
        if (text == null) {
            return;
        }
        Vector2 size = content.sizeDelta;
        size.y = Mathf.Max(viewportHeight, text.preferredHeight);
        content.sizeDelta = size;
        if (activeKey == key) {
            RefreshText(false);
        }
    }

    public static void Begin(string key, Text text, Image background, Image frame,
        ScrollRect scroll, UiCaret caret, Vector2? screenPoint = null) {
        if (activeKey == key) {
            activeText = text;
            activeBackground = background;
            activeFrame = frame;
            activeContent = scroll != null ? scroll.content : null;
            activeScroll = scroll;
            activeCaret = caret;
            if (screenPoint.HasValue) {
                editBuffer.MoveTo(CaretIndexAtScreenPoint(screenPoint.Value));
            }
            RefreshText(true);
            return;
        }
        if (activeKey != null) {
            EndEdit();
        }
        activeKey = key;
        editBuffer = new UiTextBuffer(Buffer(key), MaxCharacters, true);
        int remembered;
        if (caretPositions.TryGetValue(key, out remembered)) {
            editBuffer.MoveTo(remembered);
        }
        activeText = text;
        activeBackground = background;
        activeFrame = frame;
        activeContent = scroll != null ? scroll.content : null;
        activeScroll = scroll;
        activeCaret = caret;
        autoScrolledLine = -1;
        if (screenPoint.HasValue) {
            editBuffer.MoveTo(CaretIndexAtScreenPoint(screenPoint.Value));
        }
        if (activeBackground != null) {
            activeBackground.color = new Color(0.34f, 0.30f, 0.16f);
        }
        if (activeFrame != null) {
            activeFrame.color = MenuTheme.Accent;
        }
        if (activeCaret != null) {
            activeCaret.SetEditing(true);
            activeCaret.ResetBlink();
        }
        RefreshText(false);
    }

    public static void Cancel() {
        if (activeKey != null) {
            EndEdit();
        }
    }

    public static void Tick() {
        if (activeKey == null) {
            return;
        }
        if (editBuffer == null || activeText == null || activeContent == null) {
            ClearActive();
            return;
        }

        bool changed = false;
        if (Input.GetKeyDown(KeyCode.LeftArrow)) {
            editBuffer.MoveLeft();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.RightArrow)) {
            editBuffer.MoveRight();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.UpArrow)) {
            editBuffer.MoveVertical(-1);
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.DownArrow)) {
            editBuffer.MoveVertical(1);
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Home)) {
            if (Input.GetKey(KeyCode.LeftControl)) {
                editBuffer.MoveToDocumentStart();
            } else {
                editBuffer.MoveToLineStart();
            }
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.End)) {
            if (Input.GetKey(KeyCode.LeftControl)) {
                editBuffer.MoveToDocumentEnd();
            } else {
                editBuffer.MoveToLineEnd();
            }
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Backspace)) {
            editBuffer.Backspace();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Delete)) {
            editBuffer.Delete();
            changed = true;
        }

        string typed = Input.inputString;
        for (int i = 0; i < typed.Length; i++) {
            char c = typed[i];
            if (c == '\b') {
                continue;
            }
            if (c == '\n' || c == '\r') {
                InsertNewline();
                changed = true;
            } else if (char.IsDigit(c)) {
                editBuffer.Insert(c.ToString());
                changed = true;
            }
        }

        if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.V)) {
            InsertSanitized(GUIUtility.systemCopyBuffer);
            changed = true;
        }

        if (Input.mouseScrollDelta.y != 0f && activeScroll != null && ContainsScreen(Input.mousePosition)) {
            activeScroll.verticalNormalizedPosition = Mathf.Clamp01(
                activeScroll.verticalNormalizedPosition + Input.mouseScrollDelta.y * 0.12f);
        }

        if (Input.GetKeyDown(KeyCode.Escape)) {
            EndEdit();
            return;
        }
        if (Input.GetMouseButtonDown(0) && !ContainsScreen(Input.mousePosition)) {
            EndEdit();
            return;
        }

        RefreshText(changed);
    }

    private static void InsertSanitized(string value) {
        if (string.IsNullOrEmpty(value)) {
            return;
        }
        string normalized = value.Replace("\r\n", "\n").Replace('\r', '\n');
        StringBuilder clean = new StringBuilder();
        for (int i = 0; i < normalized.Length; i++) {
            char c = normalized[i];
            if (char.IsDigit(c)) {
                clean.Append(c);
            } else if (c == '\n' && clean.Length > 0 && clean[clean.Length - 1] != '\n') {
                clean.Append('\n');
            }
        }
        editBuffer.Insert(clean.ToString());
    }

    private static void InsertNewline() {
        int caret = editBuffer.CaretIndex;
        if (editBuffer.Length > 0 && (caret == 0 || editBuffer.Text[caret - 1] != '\n')) {
            editBuffer.Insert("\n");
        }
    }

    private static int CaretIndexAtScreenPoint(Vector2 screenPoint) {
        if (activeText == null || editBuffer == null) {
            return editBuffer == null ? 0 : editBuffer.Length;
        }
        RectTransform viewport = activeScroll != null ? activeScroll.viewport : activeText.rectTransform;
        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screenPoint, null, out local)) {
            return editBuffer.Length;
        }
        float viewportHeight = viewport.rect.height;
        float viewportWidth = viewport.rect.width;
        float maxScroll = activeScroll != null
            ? Mathf.Max(0f, activeContent.rect.height - viewportHeight)
            : 0f;
        float scrollOffset = activeScroll != null
            ? (1f - activeScroll.verticalNormalizedPosition) * maxScroll
            : 0f;
        float yFromTop = viewportHeight * 0.5f - local.y + scrollOffset;
        float lineHeight = UiCaret.MultilineLineHeight(activeText, editBuffer.LineCount);
        int line = (int)Mathf.Clamp(Mathf.FloorToInt(yFromTop / lineHeight), 0, editBuffer.LineCount - 1);
        int lineStart = editBuffer.LineStart(line);
        int lineEnd = editBuffer.LineEnd(lineStart);
        string lineText = editBuffer.Text.Substring(lineStart, lineEnd - lineStart);
        float target = local.x + viewportWidth * 0.5f;
        int best = 0;
        float bestDistance = Mathf.Abs(UiCaret.MeasureText(activeText, string.Empty) - target);
        for (int i = 1; i <= lineText.Length; i++) {
            float distance = Mathf.Abs(UiCaret.MeasureText(activeText, lineText.Substring(0, i)) - target);
            if (distance < bestDistance) {
                bestDistance = distance;
                best = i;
            }
        }
        return lineStart + best;
    }

    private static void EndEdit() {
        if (activeKey != null && editBuffer != null) {
            buffers[activeKey] = editBuffer.Text;
            caretPositions[activeKey] = editBuffer.CaretIndex;
        }
        if (activeBackground != null) {
            activeBackground.color = MenuTheme.ButtonBg;
        }
        if (activeFrame != null) {
            activeFrame.color = MenuTheme.Outline;
        }
        if (activeCaret != null) {
            activeCaret.SetEditing(false);
        }
        if (activeText != null) {
            string value = Buffer(activeKey);
            activeText.text = value.Length == 0 ? "click, then type or Ctrl+V" : value;
        }
        ClearActive();
    }

    private static void ClearActive() {
        activeKey = null;
        editBuffer = null;
        activeText = null;
        activeBackground = null;
        activeFrame = null;
        activeContent = null;
        activeScroll = null;
        activeCaret = null;
        autoScrolledLine = -1;
    }

    private static void RefreshText(bool resetBlink) {
        if (activeText == null || activeKey == null || activeContent == null || editBuffer == null) {
            return;
        }
        activeText.text = editBuffer.Text;
        float minHeight = activeScroll != null && activeScroll.viewport != null
            ? activeScroll.viewport.rect.height
            : 0f;
        Vector2 size = activeContent.sizeDelta;
        size.y = Mathf.Max(minHeight, activeText.preferredHeight);
        activeContent.sizeDelta = size;

        if (activeCaret != null) {
            activeCaret.SetEditing(true);
            activeCaret.PositionMultiline(activeText, editBuffer);
            if (resetBlink) {
                activeCaret.ResetBlink();
            }
        }

        int line = editBuffer.CaretLine;
        if (activeScroll != null && line != autoScrolledLine) {
            ScrollCaretIntoView(line);
            autoScrolledLine = line;
        }
    }

    private static void ScrollCaretIntoView(int line) {
        if (activeScroll == null || activeScroll.viewport == null || activeContent == null || activeText == null) {
            return;
        }
        float viewportHeight = activeScroll.viewport.rect.height;
        float contentHeight = activeContent.rect.height;
        float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
        float lineHeight = UiCaret.MultilineLineHeight(activeText, editBuffer.LineCount);
        float caretTop = line * lineHeight;
        float caretBottom = caretTop + lineHeight;
        float offset = (1f - activeScroll.verticalNormalizedPosition) * maxScroll;
        float target = offset;
        if (caretTop < offset) {
            target = caretTop;
        } else if (caretBottom > offset + viewportHeight) {
            target = caretBottom - viewportHeight;
        }
        target = Mathf.Clamp(target, 0f, maxScroll);
        if (Mathf.Abs(target - offset) > 0.5f) {
            activeScroll.verticalNormalizedPosition = maxScroll > 0f ? 1f - target / maxScroll : 1f;
        }
    }

    private static bool ContainsScreen(Vector2 screenPoint) {
        if (activeScroll == null || activeScroll.gameObject == null) {
            return false;
        }
        RectTransform boxRect = activeScroll.GetComponent<RectTransform>();
        if (boxRect == null) {
            return false;
        }
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(boxRect, screenPoint, null, out local);
        Rect rect = boxRect.rect;
        return rect.Contains(local);
    }
}
