using LiveSplit.View;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace LiveSplitLinux.Tests;

/// <summary>Runs steps one after the other on the message loop of the real program, including while a modal dialog is open.</summary>
internal sealed class Driver
{
    private readonly Queue<(string name, Action action, Func<bool> ready, long timeout)> steps = [];
    private readonly string shots;
    private int settle;
    private long waitingSince;
    public string Shots => shots;
    public TimerForm Form { get; }
    public List<string> Failures { get; } = [];
    public int Checks { get; private set; }

    public Driver(TimerForm form, string shotDirectory)
    {
        Form = form;
        shots = shotDirectory;
        Application.ThreadException += (_, e) => Fail("unhandled exception: " + e.Exception);
    }

    public void Do(string name, Action action) => steps.Enqueue((name, action, null, 0));
    public void WaitFor(string name, Func<bool> ready, int milliseconds = 5000) => steps.Enqueue((name, null, ready, milliseconds));

    public void Check(bool ok, string what)
    {
        Checks++;
        if (!ok)
        {
            Fail(what);
        }
    }

    public void Equal<T>(T expected, T actual, string what) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: expected {expected}, got {actual}");
    private void Fail(string what) { Failures.Add(what); Console.WriteLine("  FAIL " + what); }

    public static WindowHost Top => WindowHost.All.LastOrDefault();
    public static Form Dialog => Application.ActiveModal;
    public static T Find<T>(Control root, string name) where T : Control => root.DescendantsAndSelf().OfType<T>().First(c => c.Name == name);

    /// <summary>A field or property of the program that is not public.</summary>
    public static T Get<T>(object o, string name)
    {
        for (Type t = o.GetType(); t != null; t = t.BaseType)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            if (t.GetField(name, all) is { } f)
            {
                return (T)f.GetValue(o);
            }

            if (t.GetProperty(name, all) is { } p)
            {
                return (T)p.GetValue(o);
            }
        }

        throw new MissingMemberException(o.GetType().Name, name);
    }

    public static void Click(Control c, int x = -1, int y = -1, MouseButtons button = MouseButtons.Left, int clicks = 1)
    {
        Point o = c.OriginInRoot();
        var p = new Point(o.X + (x < 0 ? c.Width / 2 : x), o.Y + (y < 0 ? c.Height / 2 : y));
        WindowHost host = c.FindHost();
        host.MouseMoved(p);
        for (int i = 1; i <= clicks; i++)
        {
            host.MouseButton(p, button, true, i);
            if (!host.Closed)
            {
                host.MouseButton(p, button, false, i);
            }
        }
    }

    public static void Key(Keys key)
    {
        WindowHost h = Dialog?.Host ?? Top;
        h.KeyDown(key);
        if (!h.Closed)
        {
            h.KeyUp(key);
        }
    }

    public static void Type(string text)
    {
        foreach (char c in text)
        {
            Key(char.IsLetterOrDigit(c) ? (Keys)char.ToUpperInvariant(c) : c == '.' ? Keys.OemPeriod : c == ':' ? Keys.OemSemicolon | Keys.Shift : Keys.Space);
            (Dialog?.Host ?? Top).TextInput(c.ToString());
        }
    }

    public void Shot(string name)
    {
        Do("screenshot " + name, () =>
        {
            int n = 0;
            foreach (WindowHost h in WindowHost.All.OrderBy(h => h.Root == Form ? 0 : 1).Skip(Dialog == null || Dialog == Form ? 0 : 1).Reverse())
            {
                h.Paint();
                using var b = new Bitmap(1, 1) { Pixels = h.Capture() };
                b.Save(Path.Combine(shots, name + (n++ == 0 ? "" : "-" + n) + ".png"));
            }
        });
    }

    public void Frame()
    {
        if (++settle < 6)
        {
            return;
        }

        if (steps.Count == 0)
        {
            Automation.Exit();
            return;
        }

        (string name, Action action, Func<bool> ready, long timeout) = steps.Peek();
        if (ready != null)
        {
            waitingSince = waitingSince == 0 ? Environment.TickCount64 : waitingSince;
            bool done = ready();
            if (!done && Environment.TickCount64 - waitingSince < timeout)
            {
                return;
            }

            waitingSince = 0;
            steps.Dequeue();
            Check(done, name);
            settle = 0;
            return;
        }

        steps.Dequeue();
        settle = 0;
        Console.WriteLine("- " + name);
        // Posted, so that actions which open a modal dialog do not block this method.
        Application.Post(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Fail($"{name}: {e}");
            }
        });
    }
}
