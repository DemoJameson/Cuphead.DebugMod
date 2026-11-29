using UnityEngine;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>
/// Caret-aware keyboard editing for numeric value boxes. Keys are polled directly from
/// Input so editing works regardless of how the game's event system is configured.
/// </summary>
internal static class UiTextEdit {
    private static UiSliderField owner;
    private static UiTextBuffer buffer;

    public static bool IsEditing {
        get { return owner != null; }
    }

    public static UiSliderField Owner {
        get { return owner; }
    }

    public static void Begin(UiSliderField field, string initial, Vector2? screenPoint = null) {
        if (owner == field) {
            if (screenPoint.HasValue) {
                buffer.MoveTo(field.CaretIndexAtScreenPoint(buffer.Text, screenPoint.Value));
                RefreshEdit(true);
            }
            return;
        }
        if (owner != null) {
            Commit();
        }
        owner = field;
        buffer = new UiTextBuffer(initial, 8, false);
        if (screenPoint.HasValue) {
            buffer.MoveTo(field.CaretIndexAtScreenPoint(buffer.Text, screenPoint.Value));
        }
        owner.BeginBoxEdit();
        RefreshEdit(true);
    }

    public static void Cancel() {
        if (owner == null) {
            return;
        }
        UiSliderField field = owner;
        owner = null;
        buffer = null;
        field.EndBoxEdit(false);
    }

    public static void Tick() {
        if (owner == null) {
            return;
        }
        if (owner.Root == null) {
            owner = null;
            buffer = null;
            return;
        }

        bool changed = false;
        if (Input.GetKeyDown(KeyCode.LeftArrow)) {
            buffer.MoveLeft();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.RightArrow)) {
            buffer.MoveRight();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Home)) {
            if (Input.GetKey(KeyCode.LeftControl)) {
                buffer.MoveToDocumentStart();
            } else {
                buffer.MoveToLineStart();
            }
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.End)) {
            if (Input.GetKey(KeyCode.LeftControl)) {
                buffer.MoveToDocumentEnd();
            } else {
                buffer.MoveToLineEnd();
            }
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Backspace)) {
            buffer.Backspace();
            changed = true;
        }
        if (Input.GetKeyDown(KeyCode.Delete)) {
            buffer.Delete();
            changed = true;
        }

        string typed = Input.inputString;
        for (int i = 0; i < typed.Length; i++) {
            char c = typed[i];
            if (c == '\n' || c == '\r') {
                Commit();
                return;
            }
            if (c == '\b') {
                continue;
            }
            if ((char.IsDigit(c) || c == '.') &&
                !(c == '.' && buffer.Text.IndexOf('.') >= 0)) {
                buffer.Insert(c.ToString());
                changed = true;
            }
        }

        if (Input.GetKeyDown(KeyCode.Escape)) {
            Cancel();
            return;
        }
        if (Input.GetMouseButtonDown(0) && !owner.BoxContainsScreen(Input.mousePosition)) {
            Commit();
            return;
        }

        RefreshEdit(changed);
    }

    private static void RefreshEdit(bool resetBlink) {
        if (owner == null || buffer == null) {
            return;
        }
        owner.SetBoxText(buffer.Text);
        owner.SetEditCaret(buffer.Text, buffer.CaretIndex, true);
        if (resetBlink) {
            owner.ResetCaretBlink();
        }
    }

    private static void Commit() {
        UiSliderField field = owner;
        string value = buffer.Text;
        owner = null;
        buffer = null;
        field.EndBoxEdit(true, value);
    }
}
