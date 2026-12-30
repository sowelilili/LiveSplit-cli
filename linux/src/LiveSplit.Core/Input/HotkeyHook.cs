using System.Windows.Forms;
using System.Windows.Input;

namespace LiveSplit.Model.Input;

/// <summary>
/// On Windows this withholds hotkeys from other programs ("Deactivate hotkeys for other programs"). Neither Wayland nor /dev/input
/// offers that without taking the whole keyboard away from the desktop, so the option has no effect here.
/// </summary>
public sealed class HotkeyHook
{
    public static HotkeyHook Instance { get; } = new();
    public void RegisterHotKey(ModifierKeys modifier, Keys key) { }
    public void UnregisterAllHotkeys() { }
}
