// Replaces LiveSplit.Core/LiveSplitCoreFactory.cs. The runtime finds liblivesplit_core.so / .dylib on its own.

using System.Runtime.InteropServices;

namespace LiveSplit;

public class LiveSplitCoreFactory
{
    /// <summary>
    /// Whether the native livesplit-core is there. Without it only LiveSplit's own .lss files can be opened.
    /// </summary>
    public static bool IsAvailable { get; } = NativeLibrary.TryLoad("livesplit_core", typeof(LiveSplitCoreFactory).Assembly, null, out _);

    public static void LoadLiveSplitCore() { }
}
