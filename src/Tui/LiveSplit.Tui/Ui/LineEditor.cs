using LiveSplit.Tui.Terminal;
using System;
using System.Globalization;
using System.Windows.Forms;

namespace LiveSplit.Tui.Ui;

/// <summary>A single line of editable text.</summary>
public sealed class LineEditor(string text = "")
{
    public string Text { get; private set; } = text ?? "";
    public int Position { get; private set; } = (text ?? "").Length;
    public bool Secret { get; init; }
    private bool replaceAll = !string.IsNullOrEmpty(text);

    public void Set(string text)
    {
        Text = text ?? "";
        Position = Text.Length;
        replaceAll = false;
    }

    public void Insert(string s)
    {
        s = s.Replace("\n", " ");
        if (replaceAll)
        {
            Text = "";
            Position = 0;
            replaceAll = false;
        }

        Text = Text.Insert(Position, s);
        Position += s.Length;
    }

    private int Previous(bool word)
    {
        int p = Position;
        if (word)
        {
            while (p > 0 && Text[p - 1] == ' ')
            {
                p--;
            }

            while (p > 0 && Text[p - 1] != ' ')
            {
                p--;
            }

            return p;
        }

        return p == 0 ? 0 : p - (p > 1 && char.IsLowSurrogate(Text[p - 1]) ? 2 : 1);
    }

    private int Next(bool word)
    {
        int p = Position;
        if (word)
        {
            while (p < Text.Length && Text[p] == ' ')
            {
                p++;
            }

            while (p < Text.Length && Text[p] != ' ')
            {
                p++;
            }

            return p;
        }

        return p == Text.Length ? p : p + StringInfo.GetNextTextElementLength(Text, p);
    }

    public bool OnKey(KeyInput key)
    {
        bool all = replaceAll;
        if (key.IsText)
        {
            Insert(key.Text);
            return true;
        }

        bool word = key.Ctrl || key.Alt;
        switch (key.Code)
        {
            case Keys.Back:
                int from = all ? 0 : Previous(word);
                int to = all ? Text.Length : Position;
                Text = Text.Remove(from, to - from);
                Position = from;
                break;
            case Keys.W when key.Ctrl:
                int start = Previous(true);
                Text = Text.Remove(start, Position - start);
                Position = start;
                break;
            case Keys.U when key.Ctrl:
                Text = Text[Position..];
                Position = 0;
                break;
            case Keys.Delete:
                Text = all ? "" : Text.Remove(Position, Next(word) - Position);
                Position = Math.Min(Position, Text.Length);
                break;
            case Keys.Left:
                Position = Previous(word);
                break;
            case Keys.Right:
                Position = Next(word);
                break;
            case Keys.Home:
            case Keys.A when key.Ctrl:
                Position = 0;
                break;
            case Keys.End:
            case Keys.E when key.Ctrl:
                Position = Text.Length;
                break;
            default:
                return false;
        }

        replaceAll = false;
        return true;
    }

    public void Draw(Canvas canvas, int x, int y, int width, bool focused = true)
    {
        string shown = Secret ? new string('•', Text.Length) : Text;
        canvas.Fill(x, y, width, 1, Theme.Input);
        // Scroll so the cursor stays visible.
        int offset = 0;
        while (TextWidth.Measure(shown[offset..Math.Max(offset, Position)]) > width - 1)
        {
            offset++;
        }

        canvas.Text(x, y, shown[offset..], focused && replaceAll ? Theme.Panel : Theme.Text, focused && replaceAll ? Theme.Accent : Theme.Input, 0, width);
        if (focused)
        {
            canvas.PlaceCursor(x + TextWidth.Measure(shown[offset..Position]), y);
        }
    }
}
