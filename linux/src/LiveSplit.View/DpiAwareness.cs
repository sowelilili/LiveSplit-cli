using LiveSplit.UI;
using System;
using System.Drawing;

namespace LiveSplit.View;

/// <summary>
/// All coordinates are independent of the monitor's scale on Linux; windows are rendered at the full pixel density by the platform
/// layer. As far as LiveSplit is concerned every monitor therefore has 96 DPI.
/// </summary>
public static class DpiAwareness
{
    public static bool IsProcessDpiAware => false;
    public static bool ReadEnabledSetting(string settingsPath) => true;
    public static bool Initialize(bool enabled) => false;
    public static int GetDpiForWindow(IntPtr windowHandle) => DpiScale.DefaultDpi;
    public static int GetDpiForPoint(Point screenPoint) => DpiScale.DefaultDpi;
}
