using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using System;
using System.Linq;
using System.Windows.Forms;
using Tessera;
using Style = Tessera.Style;

namespace LiveSplit.Tui.Native;

/// <summary>
/// The component opens a window with an input for the time of every split. A window on top would hide the timer and take
/// all of its keys, so the input is a part of the layout here. Only what belongs to a time goes to it.
/// </summary>
internal sealed class ManualTimeTile : TileBlock
{
    private const string Characters = "0123456789:.+-";
    private readonly RegularTimeFormatter format = new(TimeAccuracy.Hundredths);
    private string text = "";
    private bool wrong;

    private bool Asks(LiveSplitState state) => state?.CurrentPhase == TimerPhase.Running;

    public override void Update(Scene scene, int width)
    {
        HiddenBlock.Work(Component, scene, width);
        if (scene.State.CurrentPhase is TimerPhase.NotRunning or TimerPhase.Ended)
        {
            (text, wrong) = ("", false);
        }
    }

    public Form Form => Peek.Get<Form>(Component.Component, "GameTimeForm");

    public bool Press(LiveSplitState state, KeyInput key)
    {
        if (!Asks(state))
        {
            return false;
        }

        if (key.IsText && key.Text is { Length: 1 } typed && Characters.Contains(typed[0]))
        {
            text += typed;
        }
        else if (text.Length > 0 && key.Key == Keys.Back)
        {
            text = text[..^1];
        }
        else if (text.Length > 0 && key.Key == Keys.Escape)
        {
            text = "";
        }
        else if (text.Length > 0 && key.Key == Keys.Enter)
        {
            Submit();
            return true;
        }
        else
        {
            return false;
        }

        wrong = false;
        return true;
    }

    /// <summary>The component reads and adds up the times itself. It empties its input if that worked.</summary>
    private void Submit()
    {
        TextBoxBase input = Form?.Controls.OfType<TextBoxBase>().FirstOrDefault();
        if (input != null)
        {
            input.Text = text;
            input.PerformKeyPress('\r');
            text = input.Text;
            wrong = text.Length > 0;
            input.Text = "";
        }
    }

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        var name = new UI.SimpleLabel { Text = "Manual game time", AlternateText = ["Game time"] };
        bool segments = Peek.Get<bool>(Settings, "UseSegmentTimes");
        if (!Asks(state))
        {
            return new Face(name, state.CurrentPhase == TimerPhase.NotRunning ? TimeFormatConstants.DASH : format.Format(state.CurrentTime.GameTime), Color.Muted)
            {
                Note = state.CurrentPhase == TimerPhase.NotRunning ? new Remark(Color.Faint, "asks for a time in every split", "asks in every split") : default
            };
        }

        string what = segments ? "segment time" : "total time";
        return new Face(name, text.Length > 0 ? text + "▏" : "▏", wrong ? scene.Ui.Legible(Color.Bad, Color.Surface) : Color.Primary)
        {
            Aside = new Remark(Color.Faint, $"now {format.Format(state.CurrentTime.GameTime)}", format.Format(state.CurrentTime.GameTime)),
            Note = wrong ? new Remark(scene.Ui.Legible(Color.Bad, Color.Surface), "that isn't a time", "not a time")
                : text.Length > 0 ? new Remark(Color.Muted, "Enter splits") : new Remark(Color.Muted, $"type the {what}, then Enter", $"type the {what}", what)
        };
    }

    public override void Draw(Scene scene, int width, int height)
    {
        base.Draw(scene, width, height);
        if (height >= 4 && Asks(scene.State))
        {
            // Looks like the inputs everywhere else, so it's clear that something can be typed.
            scene.Ui.Tint(Padding - 1, 2, width - (Padding * 2) + 2, 1, Color.Primary, 0.12f);
        }
    }
}
