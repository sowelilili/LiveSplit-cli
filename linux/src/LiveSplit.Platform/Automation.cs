using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

[assembly: InternalsVisibleTo("LiveSplit.Linux.Tests")]

namespace LiveSplitLinux
{
    /// <summary>Hooks for driving the program without a user: rendering to files and the tests.</summary>
    public static class Automation
    {
        /// <summary>Calls <paramref name="frame"/> on every pass through the message loop.</summary>
        public static void OnFrame(Action frame) => System.Windows.Forms.Application.FrameHook = frame;
        /// <summary>The pixels last painted to a window, before the window's opacity is applied.</summary>
        public static Bitmap Capture(Form form)
        {
            form.Host.Paint();
            return new Bitmap(1, 1) { Pixels = form.Host.Capture() };
        }
        public static string Renderer => Gpu.Description;
        public static string VideoDriver => SDL.SDL3.SDL_GetCurrentVideoDriver();
        public static void Exit() => System.Windows.Forms.Application.Exit();
    }
}
