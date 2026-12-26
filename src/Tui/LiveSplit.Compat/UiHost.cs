using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveSplit.Compat;

/// <summary>
/// The backend shows message boxes, asks for files and opens its own little dialogs. All of that ends up here,
/// so whichever frontend is active can present it in its own way.
/// </summary>
public interface IUiHost
{
    bool IsUiThread { get; }
    void Post(Action action);
    void Send(Action action);
    DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon);
    string PickFile(FileDialog dialog, bool save);
    string PickFolder(string initial);
    Color? PickColor(Color initial);
    Font PickFont(Font initial);
    DialogResult ShowDialog(Form form);
    void Show(Form form);
    void Close(Form form);
    void CopyText(string text);
    void CopyImage(Image image);
    void OpenUrl(string url);
}

public static class UiHost
{
    public static IUiHost Current { get; set; } = new HeadlessHost();

    /// <summary>Runs on the UI thread and hands the result back, no matter where it is called from.</summary>
    public static T Ask<T>(Func<IUiHost, T> question)
    {
        IUiHost host = Current;
        if (host.IsUiThread)
        {
            return question(host);
        }

        T result = default;
        host.Send(() => result = question(host));
        return result;
    }
}

/// <summary>Used by tests and whenever there is no terminal: never blocks, always answers with the safe option.</summary>
public class HeadlessHost : IUiHost
{
    public bool IsUiThread => true;
    public void Post(Action action) => action();
    public void Send(Action action) => action();
    public DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        => buttons switch
        {
            MessageBoxButtons.OK => DialogResult.OK,
            MessageBoxButtons.YesNo => DialogResult.No,
            _ => DialogResult.Cancel
        };
    public string PickFile(FileDialog dialog, bool save) => null;
    public string PickFolder(string initial) => null;
    public Color? PickColor(Color initial) => null;
    public Font PickFont(Font initial) => null;
    public DialogResult ShowDialog(Form form) => DialogResult.Cancel;
    public void Show(Form form) { }
    public void Close(Form form) { }
    public void CopyText(string text) { }
    public void CopyImage(Image image) { }
    public void OpenUrl(string url) { }
}
