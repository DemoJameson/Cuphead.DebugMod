using System;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>Caret-aware text state shared by the numeric and multiline menu editors.</summary>
internal sealed class UiTextBuffer {
    private readonly int maxCharacters;
    private readonly bool multiline;
    private string text;
    private int caretIndex;
    private int? preferredColumn;

    public UiTextBuffer(string initial, int maxCharacters, bool multiline) {
        this.maxCharacters = Math.Max(0, maxCharacters);
        this.multiline = multiline;
        text = initial ?? string.Empty;
        if (!this.multiline) {
            int newline = text.IndexOf('\n');
            if (newline >= 0) {
                text = text.Substring(0, newline);
            }
        }
        if (text.Length > this.maxCharacters) {
            text = text.Substring(0, this.maxCharacters);
        }
        caretIndex = text.Length;
    }

    public string Text {
        get { return text; }
    }

    public int CaretIndex {
        get { return caretIndex; }
    }

    public int Length {
        get { return text.Length; }
    }

    public void MoveTo(int index) {
        caretIndex = Math.Max(0, Math.Min(text.Length, index));
        preferredColumn = null;
    }

    public void Insert(string value) {
        if (string.IsNullOrEmpty(value) || caretIndex >= maxCharacters) {
            return;
        }
        string normalized = value.Replace("\r\n", "\n").Replace('\r', '\n');
        int inserted = 0;
        for (int i = 0; i < normalized.Length && text.Length < maxCharacters; i++) {
            char c = normalized[i];
            if (c == '\n' && !multiline) {
                continue;
            }
            text = text.Insert(caretIndex, c.ToString());
            caretIndex++;
            inserted++;
        }
        if (inserted > 0) {
            preferredColumn = null;
        }
    }

    public void Backspace() {
        if (caretIndex <= 0) {
            return;
        }
        text = text.Remove(caretIndex - 1, 1);
        caretIndex--;
        preferredColumn = null;
    }

    public void Delete() {
        if (caretIndex >= text.Length) {
            return;
        }
        text = text.Remove(caretIndex, 1);
        preferredColumn = null;
    }

    public void MoveLeft() {
        if (caretIndex > 0) {
            caretIndex--;
        }
        preferredColumn = null;
    }

    public void MoveRight() {
        if (caretIndex < text.Length) {
            caretIndex++;
        }
        preferredColumn = null;
    }

    public void MoveVertical(int direction) {
        if (!multiline || direction == 0) {
            return;
        }
        int line;
        int column;
        int lineStart;
        GetLineAndColumn(out line, out column, out lineStart);
        int desiredColumn = preferredColumn ?? column;
        int targetLine = line + direction;
        if (targetLine < 0 || targetLine > LineCount - 1) {
            return;
        }
        int targetStart = LineStart(targetLine);
        int targetEnd = LineEnd(targetStart);
        caretIndex = targetStart + Math.Min(desiredColumn, targetEnd - targetStart);
        preferredColumn = desiredColumn;
    }

    public void MoveToLineStart() {
        int line;
        int column;
        int lineStart;
        GetLineAndColumn(out line, out column, out lineStart);
        caretIndex = lineStart;
        preferredColumn = null;
    }

    public void MoveToLineEnd() {
        int line;
        int column;
        int lineStart;
        GetLineAndColumn(out line, out column, out lineStart);
        caretIndex = LineEnd(lineStart);
        preferredColumn = null;
    }

    public void MoveToDocumentStart() {
        caretIndex = 0;
        preferredColumn = null;
    }

    public void MoveToDocumentEnd() {
        caretIndex = text.Length;
        preferredColumn = null;
    }

    public void GetLineAndColumn(out int line, out int column, out int lineStart) {
        line = 0;
        lineStart = 0;
        for (int i = 0; i < caretIndex; i++) {
            if (text[i] == '\n') {
                line++;
                lineStart = i + 1;
            }
        }
        column = caretIndex - lineStart;
    }

    public int CaretLine {
        get {
            int line;
            int column;
            int lineStart;
            GetLineAndColumn(out line, out column, out lineStart);
            return line;
        }
    }

    public int LineCount {
        get {
            int count = 1;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    count++;
                }
            }
            return count;
        }
    }

    public int LineStart(int line) {
        if (line <= 0) {
            return 0;
        }
        int current = 0;
        for (int i = 0; i < text.Length; i++) {
            if (text[i] == '\n') {
                current++;
                if (current == line) {
                    return i + 1;
                }
            }
        }
        return text.Length;
    }

    public int LineEnd(int lineStart) {
        int end = text.IndexOf('\n', lineStart);
        return end < 0 ? text.Length : end;
    }
}
