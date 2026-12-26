using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System.Collections.Generic;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// Shows one component. There is one of these for as long as its component exists, so it can remember things. What the
/// component works out is reused wherever possible, only the looks are different.
/// </summary>
internal abstract class NativeBlock
{
    /// <summary>Null if this is made of several components.</summary>
    public ILayoutComponent Component { get; private init; }

    /// <summary>What has the lowest number goes first if there isn't enough space for everything.</summary>
    public virtual int Keep => 50;

    /// <summary>Looks fine with more space than it asked for, so columns next to each other can end together.</summary>
    public virtual bool Stretches => false;

    protected Color Surface(Scene scene) => scene.Surface(Peek.Raw(Component?.Component, "Settings"));

    /// <summary>Lets the component do its work. Happens once per frame.</summary>
    public virtual void Update(Scene scene, int width) => LayoutView.Run(Component.Component, scene.State, width, 1);

    /// <summary>
    /// The heights that make sense, beginning with the smallest one. Those with a lower rank get their space earlier.
    /// </summary>
    public abstract IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width);

    /// <summary>Draws to the current view, which has this size.</summary>
    public abstract void Draw(Scene scene, int width, int height);

    public static NativeBlock Create(ILayoutComponent component)
    {
        switch (component.Component)
        {
            // Tones separate things here, not lines.
            case SeparatorComponent:
                return new HiddenBlock { Component = component };
            case LogicComponent when component.Component.GetType().Name == "CollectorComponent":
                return new TheRunTile { Component = component };
            case LogicComponent when component.Component.GetType().Name == "ManualGameTimeComponent":
                return new ManualTimeTile { Component = component };
            // The video opens in a window of its own and sounds have nothing to show.
            case LogicComponent or ControlComponent:
                return new HiddenBlock { Component = component, Updates = true };
        }

        return component.Component.GetType().Name switch
        {
            "BlankSpace" => new HiddenBlock { Component = component },
            "Title" => new TitleBlock { Component = component },
            "SplitsComponent" => new SplitsBlock { Component = component },
            "Timer" or "DetailedTimer" => new TimerBlock { Component = component },
            "RunPrediction" => new PredictionBlock { Component = component },
            "GraphCompositeComponent" => new GraphBlock { Component = component },
            "PreviousSegment" => new PreviousSegmentTile { Component = component },
            "PossibleTimeSave" => new PossibleSaveTile { Component = component },
            "SumOfBestComponent" => new SumOfBestTile { Component = component },
            "DeltaComponent" => new DeltaTile { Component = component },
            "ComparisonTime" => new ComparisonTimeTile { Component = component },
            "CurrentComparison" => new CurrentComparisonTile { Component = component },
            "TotalPlaytimeComponent" => new PlaytimeTile { Component = component },
            "CounterComponent" => new CounterTile { Component = component },
            "TextComponent" => new TextTile { Component = component },
            "WorldRecordComponent" => new WorldRecordTile { Component = component },
            "HotkeyIndicator" => new HotkeyTile { Component = component },
            _ when TileBlock.LabelsOf(component.Component).name != null => new TileBlock { Component = component },
            _ => new ClassicBlock { Component = component }
        };
    }
}

/// <summary>Has nothing to show, but may have something to do.</summary>
internal sealed class HiddenBlock : NativeBlock
{
    public bool Updates { get; init; }

    public override void Update(Scene scene, int width)
    {
        if (Updates)
        {
            Work(Component, scene, width);
        }
    }

    public static void Work(ILayoutComponent component, Scene scene, int width) => component.Component.Update(LayoutView.Ignore, scene.State, width, 0, LayoutMode.Vertical);

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width) => [];
    public override void Draw(Scene scene, int width, int height) { }
}
