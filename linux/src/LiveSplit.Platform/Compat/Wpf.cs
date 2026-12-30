namespace System.Windows.Input
{
    [Flags] public enum ModifierKeys { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }
}
namespace System.Windows
{
    public static class Clipboard { public static void SetText(string text) => Forms.Clipboard.SetText(text); }
}
namespace Microsoft.WindowsAPICodePack.Taskbar
{
    public enum TaskbarProgressBarState { NoProgress, Indeterminate, Normal, Error = 4, Paused = 8 }
    /// <summary>There is no common taskbar progress protocol on Linux.</summary>
    public sealed class TaskbarManager
    {
        public static TaskbarManager Instance { get; } = new();
        public void SetProgressState(TaskbarProgressBarState state) { }
        public void SetProgressValue(int value, int maximum) { }
    }
}
