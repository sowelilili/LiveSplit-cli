using LiveSplit.Model;
using LiveSplit.Options;
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Xml;

namespace LiveSplit.UI.Components;

/// <summary>Stands in for components of a layout that this build does not have, so that the rest of the layout still loads.</summary>
internal static class LinuxComponentFallback
{
    // Components known under another file name but with the same settings.
    private static readonly Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LiveSplit.DetailedTimeSave.dll"] = "LiveSplit.DetailedTimer.dll",
    };

    public static IComponent Create(string path, LiveSplitState state)
    {
        if (aliases.TryGetValue(path, out string known) && ComponentManager.ComponentFactories.TryGetValue(known, out IComponentFactory factory))
        {
            Log.Info($"{path} is not available, using {known}.");
            return factory.Create(state);
        }

        Log.Error($"The component {path} is not available on Linux and will not do anything.");
        return new UnavailableComponent(path);
    }

    /// <summary>Invisible; keeps the settings so that saving the layout does not lose them.</summary>
    private sealed class UnavailableComponent(string path) : LogicComponent
    {
        private XmlNode settings;
        public override string ComponentName => System.IO.Path.GetFileNameWithoutExtension(path) + " (unavailable)";

        public override Control GetSettingsControl(LayoutMode mode) => new Label
        {
            Text = path + " is not available on Linux. Its settings are preserved.",
            Size = new System.Drawing.Size(450, 60)
        };

        public override XmlNode GetSettings(XmlDocument document)
            => settings == null ? document.CreateElement("Settings") : document.ImportNode(settings, true);

        public override void SetSettings(XmlNode node) => settings = node;
        public override void Update(IInvalidator invalidator, LiveSplitState state, float width, float height, LayoutMode mode) { }
        public override void Dispose() { }
    }
}
