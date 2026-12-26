// Replaces LiveSplit.Core/UI/Components/ComponentManager.cs, which only differs in how it treats paths:
// there are no backslashes here, and downloaded auto splitters go to a folder the user can write to.

using LiveSplit.Model;
using LiveSplit.Options;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LiveSplit.UI.Components;

public class ComponentManager
{
    public const string PATH_COMPONENTS = "Components/";

    /// <summary>Where settings and downloaded auto splitters are kept.</summary>
    public static string BasePath { get; set; }

    /// <summary>Where the components that come with LiveSplit are.</summary>
    public static string ProgramPath { get; set; } = AppContext.BaseDirectory;

    public static IDictionary<string, IComponentFactory> ComponentFactories { get => field ??= LoadAllFactories<IComponentFactory>(); protected set; }
    public static IDictionary<string, IRaceProviderFactory> RaceProviderFactories { get; set; } = new Dictionary<string, IRaceProviderFactory>();

    public static ILayoutComponent LoadLayoutComponent(string path, LiveSplitState state)
    {
        IComponent component;
        if (string.IsNullOrEmpty(path))
        {
            component = new SeparatorComponent();
        }
        else if (ComponentFactories.TryGetValue(path, out IComponentFactory factory))
        {
            component = factory.Create(state);
        }
        else
        {
            // Third party components are Windows only. Keep them in the layout, so saving it doesn't lose anything.
            Log.Warning($"The component \"{path}\" isn't available. It is kept in the layout, but not shown.");
            component = new MissingComponent(path);
        }

        return new LayoutComponent(path, component);
    }

    static ComponentManager()
    {
        // Components are in a folder of their own, but native libraries are next to the program.
        System.Runtime.Loader.AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) => LoadNative(name);
    }

    private static IntPtr LoadNative(string name)
    {
        foreach (string file in new[] { $"lib{name}.so", $"lib{name}.dylib" })
        {
            if (System.Runtime.InteropServices.NativeLibrary.TryLoad(Path.Combine(ProgramPath, file), out IntPtr handle))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>Whether WebAssembly auto splitters can run.</summary>
    public static bool HasAutoSplittingRuntime { get => field = field || LoadNative("asr_capi") != IntPtr.Zero; }

    public static IDictionary<string, T> LoadAllFactories<T>()
    {
        var factories = new Dictionary<string, T>();
        foreach (string root in new[] { ProgramPath, BasePath }.Where(x => !string.IsNullOrEmpty(x)).Distinct())
        {
            string path = Path.GetFullPath(Path.Combine(root, PATH_COMPONENTS));
            if (!Directory.Exists(path))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(path, "*.dll"))
            {
                if (LoadFactory<T>(file) is { } factory)
                {
                    factories.TryAdd(Path.GetFileName(file), factory);
                }
            }
        }

        if (factories.Count == 0)
        {
            Log.Error("No components were found!");
        }

        return factories;
    }

    public static T LoadFactory<T>(string path)
    {
        try
        {
            var attribute = (ComponentFactoryAttribute)Attribute.GetCustomAttribute(Assembly.LoadFrom(path), typeof(ComponentFactoryAttribute));
            if (attribute != null && typeof(T).IsAssignableFrom(attribute.ComponentFactoryClassType))
            {
                return (T)Activator.CreateInstance(attribute.ComponentFactoryClassType);
            }
        }
        catch (Exception ex)
        {
            Log.Warning($"\"{Path.GetFileName(path)}\" could not be loaded: {ex.InnerException?.Message ?? ex.Message}");
        }

        return default;
    }
}

/// <summary>Stands in for a component that can't be loaded and preserves its settings.</summary>
public class MissingComponent(string path) : LogicComponent
{
    private string settings = "";

    public override string ComponentName => Path.GetFileNameWithoutExtension(path);
    public override void SetSettings(System.Xml.XmlNode node) => settings = node?.InnerXml ?? "";
    public override System.Xml.XmlNode GetSettings(System.Xml.XmlDocument document)
    {
        System.Xml.XmlElement element = document.CreateElement("Settings");
        element.InnerXml = settings;
        return element;
    }

    public override System.Windows.Forms.Control GetSettingsControl(LayoutMode mode) => null;
    public override void Update(IInvalidator invalidator, LiveSplitState state, float width, float height, LayoutMode mode) { }
    public override void Dispose() { }
}
