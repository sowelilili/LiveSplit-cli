using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LiveSplit.Tui.Ui;

/// <summary>
/// What windows are made of, in both looks. Classic has lines and capitals. The native one only has tones, and shows keys
/// as something that can be pressed.
/// </summary>
public static partial class Look
{
    private static bool Native => Theme.Current.Frameless;

    public static string Heading(string text) => Native ? text : text.ToUpperInvariant();

    /// <summary>Between two things. A free line is enough in the native look.</summary>
    public static void Rule(Canvas c, int x, int y, int width)
    {
        if (!Native)
        {
            c.HLine(x, y, width, Theme.Border);
        }
    }

    // ---- Keys ----

    [GeneratedRegex(@"^(Ctrl\+\S+|Alt\+\S+|F\d+|Tab|Esc|Enter|Space|Delete|[←→↑↓]+|#)$")]
    private static partial Regex KeyName();

    private static IEnumerable<(string key, string text)> Parse(string hint) => hint.Split(" · ").Select(part =>
    {
        string[] words = part.Split(' ', 2);
        return words.Length == 2 && KeyName().IsMatch(words[0]) ? (words[0], words[1]) : ("", part);
    });

    private static int Width((string key, string text) h) => (h.key.Length > 0 ? TextWidth.Measure(h.key) + 3 : 0) + TextWidth.Measure(h.text);

    /// <summary>The keys of a window, ending on the right. The first ones go if there isn't enough space, as the way out is the last.</summary>
    public static void Hints(Canvas c, int right, int y, int width, string hint)
    {
        List<(string key, string text)> hints = [.. Parse(hint)];
        while (hints.Count > 1 && hints.Sum(Width) + ((hints.Count - 1) * 2) > width)
        {
            hints.RemoveAt(0);
        }

        int x = Math.Max(right - width, right - hints.Sum(Width) - ((hints.Count - 1) * 2));
        foreach ((string key, string text) in hints)
        {
            x += Key(c, x, y, key, text) + 2;
        }
    }

    public static int Key(Canvas c, int x, int y, string key, string text)
    {
        int start = x;
        if (key.Length > 0)
        {
            x += c.Text(x, y, $" {key} ", Theme.Accent, Theme.PanelAlt, Style.Bold) + 1;
        }

        return x + c.Text(x, y, text, Theme.Muted) - start;
    }
}
