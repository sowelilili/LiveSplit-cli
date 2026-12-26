using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// Arranges the components of a layout and draws them with Tessera, which doesn't own the terminal here: its cells are
/// copied to the canvas everything else is drawn to as well.
/// </summary>
public sealed class NativeView : INativeView
{
    /// <summary>From here on, the splits get a column of their own.</summary>
    private const int WideColumns = 100;
    private const int MostStripRows = 20;

    private readonly Tessera.Ui ui = Tessera.Ui.Headless(80, 24);
    private readonly Scene scene;
    private readonly ConditionalWeakTable<ILayoutComponent, NativeBlock> blocks = [];
    private readonly Dictionary<(UInt128 text, byte length), string> glyphs = [];
    private readonly string[] ascii = [.. Enumerable.Range(0, 128).Select(x => ((char)x).ToString())];

    public NativeView()
    {
        scene = new Scene(ui);
        if (ui.PaletteSource == "built-in")
        {
            // Nobody asked the terminal yet whether it's dark.
            ui.PaletteSeed(0x8b9cf9, Rgb.TerminalBackground.Luminance < 0.5);
            ui.PaletteSettle();
        }
    }

    /// <summary>Whether there may be something in the layout that isn't one of its components.</summary>
    private bool fills;
    private readonly ConditionalWeakTable<LiveSplitState, HistoryBlock> histories = [];

    public bool Moving => ui.Moving || scene.Moving;
    public void SetStep(float seconds) => ui.Step(seconds);
    public void Dispose() => ui.Dispose();
    public bool Click(int x, int y) => scene.Click(x, y);

    private IEnumerable<ManualTimeTile> Inputs(Session session) => session.Layout.LayoutComponents.ToArray().Select(BlockFor).OfType<ManualTimeTile>();
    public bool Press(Session session, KeyInput key) => Inputs(session).Any(x => x.Press(session.State, key));
    public bool Embeds(Session session, System.Windows.Forms.Form form) => Inputs(session).Any(x => x.Form == form);

    public void UpdateTheme(Session session)
    {
        Rgb Of(Color c) => new(ui.Resolve(c));
        scene.State = session.State;
        Theme.Current = new ThemeColors
        {
            Panel = Of(Color.SurfaceHigh),
            PanelAlt = Of(Color.SurfaceHighest),
            Input = Of(Color.SurfaceHighest),
            Border = Of(Color.Line),
            Text = Of(Color.Text),
            Soft = Of(ui.Mix(Color.Text, Color.Muted, 0.4f)),
            MenuText = Of(ui.Mix(Color.Text, Color.Muted, 0.4f)),
            Muted = Of(Color.Muted),
            Faint = Of(Color.Faint),
            Accent = Of(Color.Primary),
            Selection = Of(Color.PrimaryContainer),
            Good = Of(ui.Legible(Color.Good, Color.SurfaceHigh)),
            Warning = Of(ui.Legible(Color.Warning, Color.SurfaceHigh)),
            Bad = Of(ui.Legible(Color.Bad, Color.SurfaceHigh)),
            Gold = Of(scene.Gold(Color.SurfaceHigh)),
            Loss = Of(ui.Mix(Color.Bad, Color.SurfaceHigh, 0.45f)),
            Backdrop = Of(Color.Background),
            Frameless = true
        };
    }

    public void Draw(Canvas canvas, Session session, LayoutView classic, StatusLine status, int reserved = 0)
    {
        if (canvas.Width == 0 || canvas.Height == 0)
        {
            return;
        }

        ui.Resize(canvas.Width, canvas.Height);
        ui.Begin(0);
        UpdateTheme(session);
        scene.Session = session;
        scene.Begin(session.State, classic, canvas.Bounds.Location);
        fills = reserved == 0 && status != null;
        DrawLayout(session, canvas.Width - reserved, canvas.Height - (status != null ? 1 : 0));
        if (status != null)
        {
            DrawStatus(status, canvas.Width, canvas.Height - 1);
        }

        ui.End();
        Copy(canvas);
    }

    // ---- Arrangement ----

    private NativeBlock BlockFor(ILayoutComponent component) => blocks.GetValue(component, static x => NativeBlock.Create(x));

    private HistoryBlock HistoryFor(Session session) => histories.GetValue(session.State, static x => new HistoryBlock(x));

    private void DrawLayout(Session session, int width, int height)
    {
        List<NativeBlock> all = [.. session.Layout.LayoutComponents.ToArray().Select(BlockFor)];
        foreach (NativeBlock block in all)
        {
            scene.Guard(block.Component, () => block.Update(scene, width));
        }

        all.RemoveAll(x => x is HiddenBlock);
        int margin = width >= 64 ? 1 : 0;
        if (session.Layout.Mode == UI.LayoutMode.Horizontal && height <= MostStripRows && width >= 60)
        {
            scene.Centered = false;
            DrawStrip(all, margin, width - (margin * 2), height);
            return;
        }

        List<NativeBlock> first = [.. all.Where(x => x is TitleBlock or SplitsBlock)], rest = [.. all.Except(first)];
        scene.Centered = false;
        if (width >= WideColumns && first.Any(x => x is SplitsBlock) && rest.Count > 0)
        {
            int gap = width >= 160 ? 2 : 1, left = Math.Min((width - (margin * 2) - gap) * 54 / 100, 110), right = width - (margin * 2) - gap - left;
            // The history goes to where nothing else needs the space.
            if (fills)
            {
                (rest.Any(x => x.Stretches) ? first : rest).Add(HistoryFor(session));
            }

            (List<NativeBlock> parts, int[] rows) a = Fit(first, left, height), b = Fit(rest, right, height);
            // Both end at the same height if one of them can be stretched.
            int bottom = Math.Max(a.rows.Sum(), b.rows.Sum());
            Stretch(a.parts, a.rows, bottom);
            Stretch(b.parts, b.rows, bottom);
            DrawColumn(a.parts, a.rows, margin, 0, left);
            DrawColumn(b.parts, b.rows, margin + left + gap, 0, right);
            return;
        }

        if (fills && first.Any(x => x is SplitsBlock))
        {
            all.Add(HistoryFor(session));
        }

        // Without a list, lines wouldn't become clearer by being longer.
        bool centered = !all.Any(x => x is SplitsBlock);
        int inner = centered ? Math.Min(width - (margin * 2), 120) : width - (margin * 2);
        scene.Centered = centered;
        (List<NativeBlock> column, int[] heights) = Fit(all, inner, height);
        DrawColumn(column, heights, (width - inner) / 2, centered ? (height - heights.Sum()) / 2 : 0, inner);
    }

    /// <summary>
    /// A horizontal layout: the timer on the right, the splits next to each other, and what's left between them. All of
    /// it is as high as the terminal. With more lines than this, there's enough space for the usual arrangement.
    /// </summary>
    private void DrawStrip(List<NativeBlock> all, int x, int width, int height)
    {
        List<NativeBlock> timers = [.. all.OfType<TimerBlock>()], main = [.. all.Where(b => b is TitleBlock or SplitsBlock)], rest = [.. all.Except(timers).Except(main)];
        int end = x + width;
        void Column(List<NativeBlock> column, int wide)
        {
            end -= wide;
            (List<NativeBlock> parts, int[] rows) = Fit(column, wide, height);
            if (height < 10 && rows.Contains(1))
            {
                // Either all of them are cards or none is.
                (parts, rows) = Fit([.. column.Where(b => b is not GraphBlock)], wide, Math.Min(height - 2, column.Count));
            }

            int used = rows.Sum(), offset = 0;
            if (used <= height - 2 && rows.All(r => r < 4))
            {
                // Single lines are on a surface together.
                ui.Card(end, 0, wide, height, Color.Surface);
                offset = 1;
            }
            else
            {
                Stretch(parts, rows, height);
            }

            DrawColumn(parts, rows, end, offset, wide);
            end--;
        }

        // Of several timers, only the first one has a place here.
        if (timers.FirstOrDefault() is TimerBlock timer)
        {
            int wide = timer.WidthFor(scene, height, main.Count + rest.Count > 0 ? Math.Min(width * 2 / 5, 70) : width);
            end -= wide;
            scene.Place(timer.Component, end, 0, wide, height, () => timer.Draw(scene, wide, height));
            end--;
        }

        bool splits = main.Any(b => b is SplitsBlock), below = false;
        if (rest.Count > 0)
        {
            int wide = splits ? Math.Clamp(width / 5, 28, 44) : main.Count > 0 ? (end - x) * 2 / 3 : end - x;
            below = splits && end - x - wide < 56;
            if (!below)
            {
                Column(rest, wide);
            }
        }

        int inner = end - x, y = 0, bottom = height;
        if (below && height >= 7)
        {
            // Only the most important ones fit into a line below the splits.
            bottom--;
            (List<NativeBlock> parts, int[] rows) = Fit([.. rest.OfType<TileBlock>().Take(Math.Max(1, inner / 26))], inner, 1);
            DrawColumn(parts, rows, x, bottom, inner);
        }

        foreach (NativeBlock block in main.OrderBy(b => b is SplitsBlock))
        {
            int rows = block is SplitsBlock ? bottom - y : !splits ? Math.Min(5, height) : height >= 10 ? 2 : height >= 6 ? 1 : 0;
            if (rows > 0)
            {
                scene.Place(block.Component, x, y, inner, rows, () =>
                {
                    if (block is SplitsBlock list)
                    {
                        list.DrawStrip(scene, inner, rows);
                    }
                    else
                    {
                        block.Draw(scene, inner, rows);
                    }
                });
                y += rows;
            }
        }
    }

    private (List<NativeBlock> parts, int[] rows) Fit(List<NativeBlock> column, int width, int height)
    {
        // Short facts that follow each other share a row.
        var parts = new List<NativeBlock>();
        foreach (NativeBlock block in column)
        {
            if (block is TileBlock tile)
            {
                if (parts.LastOrDefault() is not TileRow)
                {
                    parts.Add(new TileRow());
                }

                ((TileRow)parts[^1]).Tiles.Add(tile);
            }
            else
            {
                parts.Add(block);
            }
        }

        return (parts, Arrange([.. parts.Select(p => (p.Keep, p.Sizes(scene, width).ToArray()))], height));
    }

    private static void Stretch(List<NativeBlock> parts, int[] rows, int height)
    {
        int last = Enumerable.Range(0, parts.Count).LastOrDefault(i => parts[i].Stretches && rows[i] > 0, -1);
        if (last >= 0)
        {
            rows[last] += height - rows.Sum();
        }
    }

    private void DrawColumn(List<NativeBlock> parts, int[] rows, int x, int y, int width)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            if (rows[i] > 0)
            {
                NativeBlock part = parts[i];
                int height = rows[i];
                scene.Place(part.Component, x, y, width, height, () => part.Draw(scene, width, height));
                y += height;
            }
        }
    }

    /// <summary>
    /// Everything begins with as little as it needs. If that's too much, the least important things go. What's left is
    /// handed out in the order of the ranks.
    /// </summary>
    internal static int[] Arrange((int keep, (int rows, int rank)[] sizes)[] parts, int available)
    {
        int[] rows = [.. parts.Select(p => p.sizes.Length == 0 ? 0 : p.sizes[0].rows)];
        bool[] dropped = new bool[parts.Length];
        while (rows.Sum() > available && rows.Count(r => r > 0) > 1)
        {
            int least = Enumerable.Range(0, parts.Length).Where(i => rows[i] > 0).MinBy(i => (parts[i].keep, -i));
            rows[least] = 0;
            dropped[least] = true;
        }

        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = Math.Min(rows[i], available);
        }

        int total = rows.Sum();
        foreach ((int part, int wanted, _) in parts.SelectMany((p, i) => p.sizes.Skip(1).Select(s => (part: i, s.rows, s.rank))).OrderBy(x => x.rank))
        {
            if (!dropped[part] && wanted > rows[part] && total + wanted - rows[part] <= available)
            {
                total += wanted - rows[part];
                rows[part] = wanted;
            }
        }

        return rows;
    }

    // ---- Status line ----

    private void DrawStatus(StatusLine status, int width, int y)
    {
        ui.Fill(0, y, width, 1, Color.SurfaceLow);
        Color Of(Rgb c) => ui.Legible(Color.Rgb(c.Value), Color.SurfaceLow);
        int x = 2, right = width - 1;
        x += ui.Text(x, y, status.Symbol, Of(status.Color)) + 1;
        x += ui.Text(x, y, status.Text, Of(status.Color), Tessera.Style.Bold) + 3;
        foreach ((string text, Rgb color) in status.Parts.Reverse())
        {
            int needed = ui.TextWidth(text) + 2;
            if (right - needed > x)
            {
                right -= needed;
                ui.Text(right + 1, y, text, Of(color));
            }
        }

        // The menu has everything, so its key comes before any other.
        List<(string key, string what)> hints = [.. status.Hints];
        int Width((string key, string what) h) => ui.TextWidth(h.key) + ui.TextWidth(h.what) + 5;
        while (hints.Count > 1 && hints.Sum(Width) - 2 > right - x)
        {
            hints.RemoveAt(hints.FindLastIndex(h => h.key != "M"));
        }

        ui.Hints(x, y, right - x, string.Join('\n', hints.Select(h => $"{h.key} {h.what}")));
    }

    // ---- To the canvas ----

    private void Copy(Canvas canvas)
    {
        ReadOnlySpan<Tessera.Cell> cells = ui.Cells(out int width, out int height);
        for (int y = 0; y < Math.Min(height, canvas.Height); y++)
        {
            for (int x = 0; x < Math.Min(width, canvas.Width); x++)
            {
                ref readonly Tessera.Cell from = ref cells[(y * width) + x];
                ref Terminal.Cell to = ref canvas[x, y];
                // Both sides mark the second half of a wide character, just differently.
                to.Glyph = from.Width == 0 ? null : GlyphOf(from);
                to.Fg = new Rgb((int)from.Fg);
                to.Bg = new Rgb((int)from.Bg);
                to.Style = (Terminal.Style)(byte)from.Style;
            }
        }
    }

    /// <summary>The same few characters come again and again, so they are only made once.</summary>
    private string GlyphOf(in Tessera.Cell cell)
    {
        ReadOnlySpan<byte> bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<Tessera.Cell>(in cell))[..16];
        int length = Math.Min((int)cell.Length, 16);
        if (length == 1 && bytes[0] < 128)
        {
            return ascii[bytes[0]];
        }

        var key = (System.Runtime.InteropServices.MemoryMarshal.Read<UInt128>(bytes), (byte)length);
        if (!glyphs.TryGetValue(key, out string glyph))
        {
            if (glyphs.Count > 4096)
            {
                glyphs.Clear();
            }

            glyphs[key] = glyph = length == 0 ? " " : Encoding.UTF8.GetString(bytes[..length]);
        }

        return glyph;
    }
}
