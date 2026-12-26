using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.UI;
using System.Collections.Generic;
using System.Drawing;
using Tessera;
using Color = Tessera.Color;

namespace LiveSplit.Tui.Native;

/// <summary>
/// Whatever has no renderer of its own looks like it always did, just on a surface of the palette. Its colors were
/// chosen for another background, so those that couldn't be read are moved.
/// </summary>
internal sealed class ClassicBlock : NativeBlock
{
    private readonly Dictionary<(Rgb fg, Rgb bg), Rgb> legible = [];
    private LayoutView.Block block;
    private Tessera.Cell[] cells = [];

    public override int Keep => 30;

    public override void Update(Scene scene, int width) => block = LayoutView.CreateBlock(Component, scene.State, width, LayoutMode.Vertical);

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        if (block is { Rows: > 0 })
        {
            yield return (System.Math.Max(1, block.MinRows), 0);
            yield return (block.Rows, 42);
        }
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        Rgb surface = new(ui.Resolve(Color.Surface));
        var canvas = new Canvas(width, height);
        canvas.Fill(surface);
        block.Draw(canvas);
        if (cells.Length < width * height)
        {
            cells = new Tessera.Cell[width * height];
        }

        if (legible.Count > 1000)
        {
            legible.Clear();
        }

        for (int i = 0; i < width * height; i++)
        {
            Terminal.Cell from = canvas.Cells[i];
            Rgb bg = from.Bg.IsDefault ? surface : from.Bg, fg = from.Fg.IsDefault ? new Rgb(ui.Resolve(Color.Text)) : from.Fg;
            if (!legible.TryGetValue((fg, bg), out Rgb readable))
            {
                legible[(fg, bg)] = readable = new Rgb(ui.Resolve(ui.Legible(Color.Rgb(fg.Value), Color.Rgb(bg.Value), 3)));
            }

            ref Tessera.Cell to = ref cells[i];
            to = default;
            if (from.Glyph != null)
            {
                to.Text = from.Glyph;
                to.Width = (byte)System.Math.Clamp(TextWidth.Of(from.Glyph), 1, 2);
            }

            (to.Fg, to.Bg, to.Style) = ((uint)readable.Value, (uint)bg.Value, (ushort)from.Style);
        }

        ui.Blit(0, 0, width, height, cells);
    }
}
