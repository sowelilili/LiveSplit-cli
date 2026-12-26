using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>Something short on the right, in as many words as there is space for. The longest variant comes first.</summary>
internal readonly record struct Remark(Color Color, params string[] Variants)
{
    public string Fitting(Tessera.Ui ui, int width) => Variants?.FirstOrDefault(x => !string.IsNullOrEmpty(x) && ui.TextWidth(x) <= width) ?? "";
}

/// <summary>What a tile shows. If there isn't enough space, everything but the value goes, beginning with the picture.</summary>
internal sealed record Face(SimpleLabel Name, string Value, Color ValueColor)
{
    public Color NameColor { get; init; } = Color.Muted;

    /// <summary>What someone wrote themselves is shown the way they wrote it.</summary>
    public bool Verbatim { get; init; }

    /// <summary>Next to the name.</summary>
    public Remark Aside { get; init; }

    /// <summary>Next to the value.</summary>
    public Remark Note { get; init; }

    /// <summary>The line at the bottom, drawn to this x, y and width.</summary>
    public Action<int, int, int> Picture { get; init; }
}

/// <summary>
/// A name and a value, which is what most of the small components are. Those that know more than that say so in
/// <see cref="Describe"/>. All of them look alike and share rows with each other.
/// </summary>
internal class TileBlock : NativeBlock
{
    protected const int Padding = 3;
    private static int created;

    /// <summary>For what moves, as there can be several of the same kind.</summary>
    protected string Id { get; } = "tile" + Interlocked.Increment(ref created);

    public override int Keep => 40;

    /// <summary>Has a picture, which takes another row.</summary>
    public virtual bool HasPicture(Scene scene, int width) => false;

    protected object Settings => Peek.Raw(Component.Component, "Settings");

    public static (SimpleLabel name, SimpleLabel value) LabelsOf(IComponent component)
        => Peek.Raw(component, "InternalComponent") is InfoTextComponent info ? (info.NameLabel, info.ValueLabel)
            : (Peek.Get<SimpleLabel>(component, "CounterNameLabel"), Peek.Get<SimpleLabel>(component, "CounterValueLabel"));

    /// <summary>"Possible Time Save" becomes "Possible time save". Abbreviations and names in brackets stay as they are.</summary>
    public static string Sentence(string text)
    {
        string[] words = (text ?? "").Split(' ');
        bool inBrackets = false;
        for (int i = 1; i < words.Length; i++)
        {
            inBrackets |= words[i].StartsWith('(');
            if (!inBrackets && words[i].Length > 1 && char.IsUpper(words[i][0]) && words[i].Skip(1).All(char.IsLower))
            {
                words[i] = words[i].ToLowerInvariant();
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>The one from the settings, or otherwise the one of the run.</summary>
    protected string Comparison(LiveSplitState state)
    {
        string name = Peek.Get<string>(Settings, "Comparison");
        return name != null && name != "Current Comparison" && state.Run.Comparisons.Contains(name) ? name : state.CurrentComparison;
    }

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width) => [(1, 0), (4, 45)];

    /// <summary>What the component itself says, in the colors that were chosen for it.</summary>
    protected Face Plain(Scene scene)
    {
        (SimpleLabel name, SimpleLabel value) = LabelsOf(Component.Component);
        return new Face(name, value.Text ?? "", scene.Chosen(Settings, "OverrideTimeColor", "TimeColor", Color.Surface) ?? scene.Tone(value.ForeColor, scene.Text, Color.Surface))
        {
            NameColor = scene.Chosen(Settings, "OverrideTextColor", "TextColor", Color.Surface) ?? Color.Muted
        };
    }

    protected virtual Face Describe(Scene scene, int width) => Plain(scene);

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        bool tall = height >= 4;
        ui.Card(0, 0, width, height, Surface(scene), tall ? Shape.Soft : Shape.Sharp);
        int x = Padding, inner = Math.Max(1, width - (Padding * 2));
        Face face = Describe(scene, inner);
        string Name(int space)
        {
            string text = LayoutView.TextOf(face.Name, space);
            return face.Verbatim ? text : Sentence(text);
        }

        if (tall)
        {
            string name = Name(inner), aside = face.Aside.Fitting(ui, inner - ui.TextWidth(name) - 2), note = face.Note.Fitting(ui, inner - ui.TextWidth(face.Value) - 2);
            ui.Text(x, 1, name, face.NameColor, w: inner);
            ui.Text(x, 1, aside, face.Aside.Color, Style.Right, inner);
            ui.Text(x, 2, face.Value, face.ValueColor, Style.Bold, inner);
            ui.Text(x, 2, note, face.Note.Color, Style.Right, inner);
            if (height >= 5)
            {
                face.Picture?.Invoke(x, 3, inner);
            }

            return;
        }

        int used = Math.Min(ui.TextWidth(face.Value), inner), space = inner - used - 2;
        ui.Text(x + inner - used, 0, face.Value, face.ValueColor, Style.Bold, used);
        if (space > 2)
        {
            string name = Name(space);
            int taken = ui.Text(x, 0, name, face.NameColor, w: space);
            string remark = face.Note.Fitting(ui, space - taken - 2);
            remark = remark.Length > 0 ? remark : face.Aside.Fitting(ui, space - taken - 2);
            ui.Text(x, 0, remark, face.Note.Variants?.Contains(remark) == true ? face.Note.Color : face.Aside.Color, Style.Right, space);
        }
    }
}

/// <summary>Several tiles next to each other, in as many rows as it takes.</summary>
internal sealed class TileRow : NativeBlock
{
    public List<TileBlock> Tiles { get; } = [];
    public override int Keep => 40;

    private int Columns(int width) => Math.Clamp(width / (width < 72 ? 24 : 26), 1, Tiles.Count);

    public override void Update(Scene scene, int width) { }

    /// <summary>How high every row of tiles is if there's enough space for the pictures.</summary>
    private int[] Heights(Scene scene, int width)
    {
        int columns = Columns(width);
        return [.. Tiles.Chunk(columns).Select(row => row.Any(t => t.HasPicture(scene, (width / row.Length) - 6)) ? 5 : 4)];
    }

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        int[] heights = Heights(scene, width);
        for (int i = 1; i <= heights.Length; i++)
        {
            yield return (i, i == 1 ? 0 : 25);
        }

        yield return (heights.Length * 4, 45);
        yield return (heights.Sum(), 49);
    }

    public override void Draw(Scene scene, int width, int height)
    {
        int columns = Columns(width), y = 0;
        int[] heights = Heights(scene, width);
        if (height < heights.Sum())
        {
            Array.Fill(heights, height >= heights.Length * 4 ? 4 : 1);
        }

        for (int r = 0; r < heights.Length && y < height; r++)
        {
            // The last row may have less to show, which then gets all of its width.
            TileBlock[] row = [.. Tiles.Skip(r * columns).Take(columns)];
            for (int i = 0; i < row.Length; i++)
            {
                int gaps = row.Length - 1, left = i * (width - gaps) / row.Length, right = (i + 1) * (width - gaps) / row.Length, rows = heights[r];
                TileBlock tile = row[i];
                scene.Place(tile.Component, left + i, y, right - left, rows, () => tile.Draw(scene, right - left, rows));
            }

            y += heights[r];
        }
    }
}
