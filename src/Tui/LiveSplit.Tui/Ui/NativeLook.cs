using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;

namespace LiveSplit.Tui.Ui;

/// <summary>What the line at the bottom says. Hints are a key and what it does.</summary>
public sealed record StatusLine(string Symbol, string Text, Rgb Color, IReadOnlyList<(string text, Rgb color)> Parts, IReadOnlyList<(string key, string what)> Hints);

/// <summary>
/// Draws the timer in a way that is made for terminals, instead of following the layout's own looks. It needs Tessera,
/// which is why the rest of the program only knows this interface.
/// </summary>
public interface INativeView : IDisposable
{
    /// <summary>Something is on its way to where it belongs, so another frame is needed soon.</summary>
    bool Moving { get; }

    /// <summary>Takes the colors of the windows from the palette. They may have changed since the last frame.</summary>
    void UpdateTheme(Session session);

    /// <summary>Without a status, everything belongs to the layout. The reserved columns on the right are left to someone else. The areas of the components are noted in the classic view.</summary>
    void Draw(Canvas canvas, Session session, Rendering.LayoutView classic, StatusLine status, int reserved = 0);

    /// <summary>Returns whether there was something to click on.</summary>
    bool Click(int x, int y);

    /// <summary>Some components have an input. Returns whether the key was for one of them.</summary>
    bool Press(Session session, KeyInput key);

    /// <summary>Whether a component's window isn't needed, as what it asks for is a part of the layout.</summary>
    bool Embeds(Session session, System.Windows.Forms.Form form);

    /// <summary>For pictures and tests: every frame takes this long from now on.</summary>
    void SetStep(float seconds);
}

public static class NativeLook
{
    /// <summary>Returns null if it isn't available, and why.</summary>
    public static INativeView Create(out string problem)
    {
#if TESSERA
        try
        {
            problem = null;
            return new Native.NativeView();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or System.IO.FileNotFoundException)
        {
            Options.Log.Error(ex);
            problem = "The native theme isn't available, as Tessera's library could not be loaded.";
            return null;
        }
#else
        problem = "The native theme isn't available, as LiveSplit was built without Tessera.";
        return null;
#endif
    }
}
