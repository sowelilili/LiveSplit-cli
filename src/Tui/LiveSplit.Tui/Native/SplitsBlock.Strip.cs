using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>The splits next to each other, for layouts that are only a few lines high.</summary>
internal sealed partial class SplitsBlock
{
    /// <summary>The current one is wider than the others, as there's more to say about it.</summary>
    private const int SplitWidth = 15, CurrentWidth = 32;

    public void DrawStrip(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        ui.Card(0, 0, width, height, Surface(scene), height >= 5 ? Shape.Soft : Shape.Sharp);
        int pad = height >= 5 ? 1 : 0, inside = height - (pad * 2), inner = width - (Padding * 2);
        bool active = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused, heading = inside >= 7;
        int y = pad;
        if (inside >= 3)
        {
            if (heading)
            {
                Prepare(scene, 3, width);
                DrawHeading(scene, y++, width);
            }

            DrawRun(scene, Padding + 1, y++, inner - 2, false);
            y += inside >= 6 ? 1 : 0;
        }

        int count = Math.Max(2, ((inner - (active ? CurrentWidth : 0)) / SplitWidth) + (active ? 1 : 0));
        // With less than three, LiveSplit would rather show the next one than the current one.
        int asked = Math.Max(3, count);
        Prepare(scene, IsSections ? asked : Math.Min(asked, state.Run.Count), width);
        // A section may have more of them than were asked for.
        List<Row> rows = RowsOf(state, out bool gap);
        int current = rows.FindIndex(r => r.Active);
        while (rows.Count > count)
        {
            rows.RemoveAt(current > 0 ? 0 : rows.Count - 2);
            current = rows.FindIndex(r => r.Active);
        }

        if (current >= 0 && inner < CurrentWidth + SplitWidth)
        {
            // No space for any other.
            (rows, current) = ([rows[current]], 0);
        }

        int each = Math.Min((inner - (current >= 0 ? CurrentWidth : 0)) / Math.Max(1, rows.Count - (current >= 0 ? 1 : 0)), 26), wide = Math.Min(inner, current >= 0 ? Math.Min(inner - (each * (rows.Count - 1)), 60) : 0);
        int x = Padding, area = height - pad - y;
        // A line that nothing is in would only look like a mistake.
        int most = area >= 5 ? 5 : Math.Min(area, 3);
        (y, area) = (y + (area > 5 ? (area - most) / 2 : 0), most);
        ui.PushId("strip");
        if (current >= 0)
        {
            int left = x + (current * each);
            float at = ui.Anim("x", left, Slide);
            // Its surface reaches to the edge of the card, so the text has all of the lines.
            int shown = (int)MathF.Round(at);
            Color surface = HeroSurface(scene);
            ui.Card(shown, y, wide, area, surface, Shape.Sharp);
            for (int i = 0; i < area; i++)
            {
                ui.Text(shown, y + i, "▌", Color.Primary);
            }

            DrawPlace(scene, rows[current], shown + 2, y, wide - 3, area, surface);
        }

        float flash = ui.Flash("done", state.CurrentSplitIndex, 0.9f);
        for (int i = 0; i < rows.Count; i++)
        {
            if (i == current)
            {
                x += wide;
                continue;
            }

            int left = (int)MathF.Round(ui.AnimFrom(KeyOf(rows[i].Index), x + 2, x, Slide));
            if (rows[i].Index == state.CurrentSplitIndex - 1 && flash > 0)
            {
                ui.Tint(left, y, each, area, OutcomeOf(scene, rows[i].Index, Color.Surface), flash * 0.4f);
            }

            DrawPlace(scene, rows[i], left + 1, y, each - 2, area, Color.Surface);
            x += each;
            if (gap && i == rows.Count - 2 && rows[^1].Index - rows[i].Index > 1)
            {
                // Next to the time, as names tend to need all of their line.
                ui.Text(x - 2, y + area - (area >= 5 ? 2 : 1), "…", Color.Faint);
            }
        }

        ui.PopId();
    }

    /// <summary>The name, how it went, and the time. With more lines also the segment and the icon.</summary>
    private void DrawPlace(Scene scene, Row row, int x, int y, int width, int height, Color surface)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        if (width < 3)
        {
            return;
        }

        bool past = row.Index < state.CurrentSplitIndex, best = past && IsBest(state, row.Index);
        Color text = row.Active ? ui.Legible(Color.OnPrimaryContainer, surface) : past ? Color.Muted : Color.Text, quiet = row.Active ? text : Color.Muted;
        string[] values = [.. CellsOf(row).Select(c => c?.Text ?? "").Where(v => v.Length > 0)];
        SimpleLabel[] labels = [.. CellsOf(row).Where(c => !string.IsNullOrEmpty(c?.Text))];
        int lines = Math.Min(height, row.Active ? 2 : 3), end = y + height;
        bool icon = height >= 5 && Peek.Get<bool>(row.Source, "DisplayIcon") && scene.HasPicture(row.Split.Icon);
        // The current one has some space at the side.
        if (row.Active && !icon && height is 2 or 3 && width >= 36 && Peek.Get<bool>(row.Source, "DisplayIcon") && scene.HasPicture(row.Split.Icon))
        {
            scene.DrawPicture(row.Split.Icon, x, y, 4, 2);
            (x, width) = (x + 5, width - 5);
        }

        if (icon)
        {
            scene.DrawPicture(row.Split.Icon, x, y, 4, 2);
            y += 2;
        }

        int star = best && height > 1 ? 2 : 0;
        if (star > 0)
        {
            ui.Text(x, y, "★", scene.Gold(surface));
        }

        Color ColorOf(int i)
        {
            bool late = values[i].StartsWith('+'), delta = late || values[i].StartsWith(TimeFormatters.TimeFormatConstants.MINUS);
            return row.Active && delta ? (late ? scene.Behind(surface) : scene.Ahead(surface)) : scene.Tone(labels[i].ForeColor, quiet, surface);
        }

        SimpleLabel name = Peek.Get<SimpleLabel>(row.Source, "NameLabel");
        string title = name == null ? "" : LayoutView.TextOf(name, Math.Max(1, width - star));
        if (row.Active)
        {
            // The times are on the right, like everywhere else.
            int right = x + width;
            for (int i = values.Length - 1; i >= 0 && right - ui.TextWidth(values[i]) > x + 8; i--)
            {
                int used = ui.TextWidth(values[i]);
                ui.Text(right - used, y, values[i], ColorOf(i), Style.Bold);
                right -= used + 2;
            }

            ui.Text(x, y, LayoutView.TextOf(name, Math.Max(1, right - x)), scene.Tone(name.ForeColor, text, surface), Style.Bold, Math.Max(1, right - x));
            if (y + 1 < end)
            {
                DrawSegment(scene, x, y + 1, width, surface);
            }

            if (y + 2 < end)
            {
                Color faint = ui.Mix(text, surface, 0.4f);
                ui.Text(x, y + 2, $"{row.Index + 1} of {state.Run.Count}", faint);
                if (width < 46 && row.Split.BestSegmentTime[state.CurrentTimingMethod] is { } record)
                {
                    ui.Text(x, y + 2, $"★ {segmentFormat.Format(record)}", scene.Gold(surface), Style.Right, width);
                }
            }

            return;
        }

        ui.Text(x + star, y, title, scene.Tone(name?.ForeColor ?? System.Drawing.Color.White, text, surface), row.Header ? Style.Bold : 0, Math.Max(1, width - star));
        if (++y < end && values.Length > 0)
        {
            // The time of a split that's still to come has the first line for itself.
            ui.Text(x, y, values[^1], ColorOf(values.Length - 1), row.Index == state.Run.Count - 1 ? Style.Bold : 0, width);
            int from = x + ui.TextWidth(values[^1]) + 2;
            for (int i = values.Length - 2; i >= 0 && from + ui.TextWidth(values[i]) <= x + width; i--)
            {
                from += ui.Text(from, y, values[i], ColorOf(i), Style.Bold) + 2;
            }
        }

        if (++y < end && !row.Header)
        {
            DrawDetails(scene, row.Index, x, y, width);
        }
    }
}
