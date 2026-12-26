using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Tessera;
using Color = Tessera.Color;

namespace LiveSplit.Tui.Native;

/// <summary>Game, category and attempts. Not on a surface, as it's the heading of everything else.</summary>
internal sealed class TitleBlock : NativeBlock
{
    public override int Keep => 60;

    private T Get<T>(string name) => Peek.Get<T>(Component.Component, name);
    private object Settings => Peek.Raw(Component.Component, "Settings");

    private Image Icon(Scene scene)
        => Peek.Get<bool>(Settings, "DisplayGameIcon") && scene.HasPicture(scene.State.Run.GameIcon) ? scene.State.Run.GameIcon : null;

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        SimpleLabel[] labels = [Get<SimpleLabel>("GameNameLabel"), Get<SimpleLabel>("CategoryNameLabel")];
        int lines = labels.Count(x => !string.IsNullOrEmpty(x.Text));
        if (lines == 0 && Icon(scene) == null)
        {
            yield break;
        }

        yield return (1, 0);
        if (lines > 1)
        {
            yield return (2, 20);
        }

        yield return (Icon(scene) != null ? 5 : lines + 1, 48);
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        int left = 2, right = width - 2, picture = height > 2 ? height - 1 : height;
        if (Icon(scene) is { } icon && height > 1)
        {
            scene.DrawPicture(icon, left, 0, picture * 2, picture);
            left += (picture * 2) + 2;
        }

        SimpleLabel game = Get<SimpleLabel>("GameNameLabel"), category = Get<SimpleLabel>("CategoryNameLabel");
        bool two = !string.IsNullOrEmpty(game.Text) && !string.IsNullOrEmpty(category.Text);
        // Above a card there's half an empty line already, which is why the space goes to the bottom.
        int y = height > 2 ? (picture - (two ? 2 : 1)) / 2 : 0;
        string count = Peek.Get<bool>(Settings, "ShowCount") ? Get<SimpleLabel>("AttemptCountLabel").Text ?? "" : "";
        if (count.Length > 0)
        {
            const string word = "attempts";
            if (height > 1 && two)
            {
                int wide = System.Math.Max(count.Length, word.Length);
                ui.Text(right - wide, y, count, Color.Text, Style.Bold | Style.Right, wide);
                ui.Text(right - wide, y + 1, word, Color.Faint, Style.Right, wide);
                right -= wide + 3;
            }
            else
            {
                ui.Text(right - count.Length, y, count, Color.Muted, Style.Bold);
                right -= count.Length + 2;
            }
        }

        int space = right - left;
        if (!two)
        {
            Name(scene, string.IsNullOrEmpty(game.Text) ? category : game, left, y, space);
        }
        else if (height > 1)
        {
            Name(scene, game, left, y, space);
            ui.Text(left, y + 1, LayoutView.TextOf(category, space), Color.Muted, w: space);
        }
        else
        {
            int used = Name(scene, game, left, y, space);
            if (space - used > 6)
            {
                ui.Text(left + used + 2, y, LayoutView.TextOf(category, space - used - 2), Color.Muted, w: space - used - 2);
            }
        }
    }

    private int Name(Scene scene, SimpleLabel label, int x, int y, int space)
        => space < 1 ? 0
            : scene.Chosen(Settings, "OverrideTitleColor", "TitleColor", Color.Background) is { } own ? scene.Ui.Text(x, y, LayoutView.TextOf(label, space), own, Style.Bold, space)
            : scene.Ui.Gradient(x, y, LayoutView.TextOf(label, space), Color.Primary, Color.Tertiary, Style.Bold, space);
}
