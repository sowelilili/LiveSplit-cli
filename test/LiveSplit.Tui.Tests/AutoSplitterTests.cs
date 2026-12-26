using LiveSplit.Model;
using LiveSplit.UI.Components;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml;
using Xunit;

namespace LiveSplit.Tui.Tests;

public class AutoSplitterTests
{
    // Calls timer_start in its first update, and timer_split in the fifth.
    private const string Module = "AGFzbQEAAAABBAFgAAACJQIDZW52C3RpbWVyX3N0YXJ0AAADZW52C3RpbWVyX3NwbGl0AAADAgEABQMBAAEGBgF/AUEACwcTAgZtZW1vcnkCAAZ1cGRhdGUAAgofAR0AIwBBAWokACMAQQFGBEAQAAsjAEEFRgRAEAELCw==";

    [Fact]
    public void WebAssemblyAutoSplittersRun()
    {
        if (!NativeLibrary.TryLoad("asr_capi", typeof(Session).Assembly, null, out _))
        {
            return; // See build-native.sh
        }

        using var h = new Harness(TestData.Save(TestData.CreateRun()));
        string path = Path.Combine(h.Folder, "test.wasm");
        File.WriteAllBytes(path, Convert.FromBase64String(Module));
        ILayoutComponent component = ComponentManager.LoadLayoutComponent("LiveSplit.AutoSplittingRuntime.dll", h.State);
        h.Session.Layout.LayoutComponents.Add(component);

        var document = new XmlDocument();
        document.LoadXml($"<Settings><Version>1.0</Version><ScriptPath>{path}</ScriptPath></Settings>");
        component.Component.SetSettings(document.DocumentElement);
        for (int i = 0; i < 100 && h.State.CurrentSplitIndex < 1; i++)
        {
            Thread.Sleep(20);
            h.App.RunPending();
        }

        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        Assert.Equal(1, h.State.CurrentSplitIndex);
    }
}
