using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>A blinking caret drawn independently of the text glyphs.</summary>
internal sealed class UiCaret {
    private static readonly List<UiCaret> Live = new List<UiCaret>();

    private readonly GameObject root;
    private readonly Image image;
    private readonly RectTransform rect;
    private bool editing;
    private float blinkElapsed;

    private UiCaret(GameObject root) {
        this.root = root;
        rect = root.GetComponent<RectTransform>();
        image = root.GetComponent<Image>();
        image.raycastTarget = false;
        image.enabled = false;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(MenuTheme.CaretWidth, 20f);
        SetEditing(false);
        Live.Add(this);
    }

    public static UiCaret Create(Transform parent, string name) {
        GameObject go = Ui.Create(name, parent);
        Image image = go.AddComponent<Image>();
        image.color = MenuTheme.CaretColor;
        return new UiCaret(go);
    }

    public void SetEditing(bool value) {
        if (editing == value) {
            return;
        }
        editing = value;
        blinkElapsed = 0f;
        if (image != null) {
            image.enabled = value;
        }
    }

    public void ResetBlink() {
        blinkElapsed = 0f;
        if (editing && image != null) {
            image.enabled = true;
        }
    }

    public void PositionCentered(float x, float y, float height) {
        if (rect != null) {
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(MenuTheme.CaretWidth, height);
        }
    }

    public void PositionSingleLine(Text text, string value, int caretIndex) {
        if (text == null || rect == null) {
            return;
        }
        float fullWidth = MeasureText(text, value);
        string prefix = value.Substring(0, Math.Max(0, Math.Min(caretIndex, value.Length)));
        float prefixWidth = MeasureText(text, prefix);
        float width = text.rectTransform.rect.width;
        float start;
        if (text.alignment == TextAnchor.MiddleRight || text.alignment == TextAnchor.UpperRight ||
            text.alignment == TextAnchor.LowerRight) {
            start = width - fullWidth;
        } else if (text.alignment == TextAnchor.MiddleCenter || text.alignment == TextAnchor.UpperCenter ||
                   text.alignment == TextAnchor.LowerCenter) {
            start = (width - fullWidth) * 0.5f;
        } else {
            start = 0f;
        }
        PositionCentered(start + prefixWidth - width * 0.5f, 0f, LineHeight(text));
    }

    public void PositionMultiline(Text text, UiTextBuffer buffer) {
        if (text == null || rect == null || buffer == null) {
            return;
        }
        int line;
        int column;
        int lineStart;
        buffer.GetLineAndColumn(out line, out column, out lineStart);
        int lineEnd = buffer.LineEnd(lineStart);
        string lineText = buffer.Text.Substring(lineStart, lineEnd - lineStart);
        float prefixWidth = MeasureText(text, lineText.Substring(0, Math.Max(0, Math.Min(column, lineText.Length))));
        float width = text.rectTransform.rect.width;
        float height = text.rectTransform.rect.height;
        float lineHeight = MultilineLineHeight(text, buffer.LineCount);
        float x = prefixWidth - width * 0.5f;
        float y = height * 0.5f - line * lineHeight - lineHeight * 0.5f;
        PositionCentered(x, y, lineHeight);
    }

    public static float MeasureText(Text text, string value) {
        if (text == null || text.font == null) {
            return (value ?? string.Empty).Length * 8f;
        }
        TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(10000f, 10000f));
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        TextGenerator generator = new TextGenerator();
        return generator.GetPreferredWidth(value ?? string.Empty, settings);
    }

    public static float LineHeight(Text text) {
        if (text == null || text.font == null) {
            return 20f;
        }
        TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(10000f, 10000f));
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        TextGenerator generator = new TextGenerator();
        float measuredHeight = generator.GetPreferredHeight("Ag", settings);
        return Mathf.Max(Mathf.Max(text.fontSize * Mathf.Max(1f, text.lineSpacing), measuredHeight), 1f);
    }

    public static float MultilineLineHeight(Text text, int lineCount) {
        if (text != null && lineCount > 0 && text.preferredHeight > 1f) {
            return Mathf.Max(1f, text.preferredHeight / lineCount);
        }
        return LineHeight(text);
    }

    public static void Tick() {
        for (int i = Live.Count - 1; i >= 0; i--) {
            UiCaret caret = Live[i];
            if (caret.root == null) {
                Live.RemoveAt(i);
                continue;
            }
            if (!caret.editing) {
                continue;
            }
            caret.blinkElapsed += Time.unscaledDeltaTime;
            if (caret.blinkElapsed >= MenuTheme.CaretBlinkInterval) {
                caret.blinkElapsed = 0f;
                if (caret.image != null) {
                    caret.image.enabled = !caret.image.enabled;
                }
            }
        }
    }
}
