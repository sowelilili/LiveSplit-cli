using LiveSplitLinux.Input;
using System.Collections.Generic;
using System.Windows.Forms;

namespace LiveSplit.Model.Input;

/// <summary>Linux counterpart of the Windows keyboard hook of the same name.</summary>
public class LowLevelKeyboardHook
{
    private readonly HashSet<Keys> registered = [];
    public event KeyEventHandler KeyPressed;

    public LowLevelKeyboardHook()
    {
        GlobalKeyboard.KeyPressed += OnKey;
        GlobalKeyboard.Start();
    }

    private void OnKey(Keys key)
    {
        bool wanted;
        lock (registered)
        {
            wanted = registered.Contains(key);
        }

        if (wanted)
        {
            KeyPressed?.Invoke(this, new KeyEventArgs(key));
        }
    }

    public void RegisterHotKey(Keys key)
    {
        lock (registered)
        {
            registered.Add(key);
        }
    }

    public void UnregisterAllHotkeys()
    {
        lock (registered)
        {
            registered.Clear();
        }
    }

    public void Poll() => GlobalKeyboard.Poll();
}
