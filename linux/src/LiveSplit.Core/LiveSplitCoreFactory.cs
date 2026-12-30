using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LiveSplit;

public class LiveSplitCoreFactory
{
    private static IntPtr handle;

    public static void LoadLiveSplitCore()
    {
        if (handle != IntPtr.Zero)
        {
            return;
        }

        handle = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "liblivesplit_core.so"));
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, _, _) => name.Contains("livesplit_core") ? handle : IntPtr.Zero);
    }
}
