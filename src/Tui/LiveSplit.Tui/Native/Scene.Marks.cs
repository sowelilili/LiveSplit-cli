using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>Small pictures of numbers, one line high.</summary>
internal sealed partial class Scene
{
    /// <summary>Not up to the top, where they would touch the text above.</summary>
    private static readonly string[] levels = ["▁", "▂", "▃", "▄", "▅", "▆"];
    private readonly List<(System.Drawing.Rectangle area, Action action)> targets = [];

    /// <summary>What happens when this part of the current view is clicked.</summary>
    public void OnClick(int x, int y, int width, int height, Action action)
        => targets.Add((new System.Drawing.Rectangle(origin.X + x, origin.Y + y, width, height), action));

    public bool Click(int x, int y)
    {
        Action action = targets.LastOrDefault(t => t.area.Contains(x, y)).action;
        action?.Invoke();
        return action != null;
    }

    /// <summary>
    /// A number line with nothing in the middle. Faster is on the left, as it has the minus. The range is where the value
    /// has been before, and the mark is something worth comparing it to.
    /// </summary>
    public void Balance(int x, int y, int width, double value, double scale, Color color, (double low, double high)? range = null, double? mark = null)
    {
        // An odd width has a real middle.
        width -= 1 - (width & 1);
        if (width < 5)
        {
            return;
        }

        int half = width / 2;
        double Cells(double v) => Math.Clamp(v / scale, -1, 1) * half;
        double end = Cells(value), low = Cells(range?.low ?? 0), high = Cells(range?.high ?? 0);
        for (int i = -half; i <= half; i++)
        {
            // Both sides begin next to the middle, so a cell covers what's between it and the one before.
            float Covered(double to) => i == 0 || Math.Sign(to) != Math.Sign(i) ? 0 : (float)Math.Clamp(Math.Abs(to) - Math.Abs(i) + 1, 0, 1);
            Color c = ui.Mix(Color.SurfaceHighest, i < 0 ? Ahead(Color.Surface) : Behind(Color.Surface), 0.3f * Math.Max(Covered(low), Covered(high)));
            c = ui.Mix(c, color, Covered(end));
            ui.Text(x + half + i, y, "▄", c);
        }

        if (mark is { } m)
        {
            int at = (int)Math.Round(Cells(m));
            Color gold = Gold(Color.Surface);
            ui.Text(x + half + (at == 0 ? -1 : at), y, "▄", end < 0 && at >= end ? ui.Mix(gold, Color.Text, 0.6f) : gold);
        }

        ui.Text(x + half, y, "┃", Color.Muted);
    }

    /// <summary>
    /// One bar per value. They share the width, so with many of them a column stands for the largest of several. Nothing
    /// at all is a thin line.
    /// </summary>
    public void Skyline(int x, int y, int width, IReadOnlyList<double> values, Func<int, Color> color, double scale = 0)
    {
        int n = values.Count;
        double max = scale > 0 ? scale : values.DefaultIfEmpty().Max();
        bool gaps = width >= n * 3;
        for (int c = 0; c < width && n > 0; c++)
        {
            int first = c * n / width, last = Math.Max(first, ((c + 1) * n / width) - 1);
            if (gaps && (c + 1) * n / width != first && c < width - 1)
            {
                continue;
            }

            int largest = first;
            for (int i = first; i <= last; i++)
            {
                largest = values[i] > values[largest] ? i : largest;
            }

            double v = max > 0 ? Math.Clamp(values[largest] / max, 0, 1) : 0;
            ui.Text(x + c, y, v <= 0 ? "▁" : levels[Math.Clamp((int)Math.Ceiling(v * levels.Length) - 1, 0, levels.Length - 1)], v <= 0 ? Color.SurfaceHighest : color(largest));
        }
    }

    // ---- Colors ----

    /// <summary>A color of the settings, if someone has chosen it. White is what all of them are otherwise.</summary>
    public Color? Chosen(object settings, string flag, string name, Color on, int usual = 0xffffff)
    {
        if (!Rendering.Peek.Get<bool>(settings, flag))
        {
            return null;
        }

        System.Drawing.Color c = Rendering.Peek.Get<System.Drawing.Color>(settings, name);
        return c.A == 0 || (c.ToArgb() & 0xffffff) == usual ? null : ui.Legible(Color.Rgb(c.R, c.G, c.B), on);
    }

    // ---- The components ----

    /// <summary>What a component works out in a method, which may well be a private one.</summary>
    public static object Ask(object target, string method, params object[] arguments)
        => target == null ? null : methods.GetOrAdd((target.GetType(), method, arguments.Length), static key =>
            key.Item1.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(m => m.Name == key.Item2 && m.GetParameters().Length == key.Item3))?.Invoke(target, arguments);

    private static readonly ConcurrentDictionary<(Type, string, int), MethodInfo> methods = new();
}
