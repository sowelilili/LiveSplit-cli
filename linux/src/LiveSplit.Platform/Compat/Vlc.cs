using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AxAXVLC
{
    /// <summary>
    /// The interface of VLC's ActiveX control, implemented with libvlc. Frames are decoded into memory and drawn with the rest of the window.
    /// </summary>
    public sealed unsafe class AxVLCPlugin2 : AxHost, ISupportInitialize
    {
        private const string Lib = "libvlc.so.5";
        [DllImport(Lib)] private static extern IntPtr libvlc_new(int argc, [In] string[] argv);
        [DllImport(Lib)] private static extern IntPtr libvlc_media_new_location(IntPtr vlc, [MarshalAs(UnmanagedType.LPUTF8Str)] string mrl);
        [DllImport(Lib)] private static extern IntPtr libvlc_media_new_path(IntPtr vlc, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);
        [DllImport(Lib)] private static extern void libvlc_media_release(IntPtr media);
        [DllImport(Lib)] private static extern IntPtr libvlc_media_player_new(IntPtr vlc);
        [DllImport(Lib)] private static extern void libvlc_media_player_release(IntPtr player);
        [DllImport(Lib)] private static extern void libvlc_media_player_set_media(IntPtr player, IntPtr media);
        [DllImport(Lib)] private static extern int libvlc_media_player_play(IntPtr player);
        [DllImport(Lib)] private static extern void libvlc_media_player_set_pause(IntPtr player, int pause);
        [DllImport(Lib)] private static extern void libvlc_media_player_stop(IntPtr player);
        [DllImport(Lib)] private static extern long libvlc_media_player_get_time(IntPtr player);
        [DllImport(Lib)] private static extern void libvlc_media_player_set_time(IntPtr player, long ms);
        [DllImport(Lib)] private static extern int libvlc_media_player_get_state(IntPtr player);
        [DllImport(Lib)] private static extern void libvlc_audio_set_mute(IntPtr player, int mute);
        [DllImport(Lib)] private static extern void libvlc_audio_set_volume(IntPtr player, int volume);
        [DllImport(Lib)] private static extern void libvlc_video_set_callbacks(IntPtr player, delegate* unmanaged[Cdecl]<IntPtr, void**, IntPtr> @lock, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void**, void> unlock, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> display, IntPtr opaque);
        [DllImport(Lib)] private static extern void libvlc_video_set_format_callbacks(IntPtr player, delegate* unmanaged[Cdecl]<IntPtr*, byte*, uint*, uint*, uint*, uint*, uint> setup, delegate* unmanaged[Cdecl]<IntPtr, void> cleanup);

        private static IntPtr instance;
        private readonly IntPtr player;
        private readonly GCHandle self;
        private readonly object frameLock = new();
        private IntPtr buffer;
        private int videoWidth, videoHeight;
        private Bitmap frame;
        private bool fresh;
        private string mrl;

        public Playlist playlist { get; }
        public Input input { get; }
        public Audio audio { get; }

        public AxVLCPlugin2()
        {
            playlist = new Playlist(this); input = new Input(this); audio = new Audio(this);
            BackColor = Color.Black;
            try
            {
                if (instance == IntPtr.Zero) instance = libvlc_new(2, ["--no-video-title-show", "--quiet"]);
                if (instance == IntPtr.Zero) return;
                player = libvlc_media_player_new(instance);
                self = GCHandle.Alloc(this, GCHandleType.Weak);
                libvlc_video_set_format_callbacks(player, &Setup, &Cleanup);
                libvlc_video_set_callbacks(player, &Lock, &Unlock, &Display, GCHandle.ToIntPtr(self));
            }
            catch (DllNotFoundException) { }
        }

        public void BeginInit() { }
        public void EndInit() { }

        private static AxVLCPlugin2 From(IntPtr opaque) => (AxVLCPlugin2)GCHandle.FromIntPtr(opaque).Target;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static uint Setup(IntPtr* opaque, byte* chroma, uint* width, uint* height, uint* pitch, uint* lines)
        {
            AxVLCPlugin2 c = From(*opaque);
            if (c == null) return 0;
            // Large videos are scaled down by VLC; a layout is never this big.
            if (*width > 1280) { *height = (uint)(*height * 1280L / *width) & ~1u; *width = 1280; }
            chroma[0] = (byte)'B'; chroma[1] = (byte)'G'; chroma[2] = (byte)'R'; chroma[3] = (byte)'A';
            lock (c.frameLock)
            {
                c.videoWidth = (int)*width; c.videoHeight = (int)*height;
                *pitch = *width * 4; *lines = *height;
                NativeMemory.Free((void*)c.buffer);
                c.buffer = (IntPtr)NativeMemory.AllocZeroed(*pitch * *lines + 64);
            }
            return 1;
        }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void Cleanup(IntPtr opaque) { }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static IntPtr Lock(IntPtr opaque, void** planes) { AxVLCPlugin2 c = From(opaque); *planes = (void*)(c?.buffer ?? IntPtr.Zero); return IntPtr.Zero; }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void Unlock(IntPtr opaque, IntPtr picture, void** planes) { }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Display(IntPtr opaque, IntPtr picture)
        {
            AxVLCPlugin2 c = From(opaque);
            if (c == null || c.IsDisposed) return;
            lock (c.frameLock)
            {
                if (c.frame == null || c.frame.Pixels.Width != c.videoWidth || c.frame.Pixels.Height != c.videoHeight) c.frame = new Bitmap(c.videoWidth, c.videoHeight);
                byte* to = (byte*)c.frame.Pixels.GetPixels();
                Buffer.MemoryCopy((void*)c.buffer, to, c.frame.Pixels.ByteCount, (long)c.videoWidth * c.videoHeight * 4);
                for (long i = 3, n = (long)c.videoWidth * c.videoHeight * 4; i < n; i += 4) to[i] = 255;
                c.fresh = true;
            }
            c.BeginInvoke(c.Invalidate);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            lock (frameLock)
            {
                if (frame == null) return;
                if (fresh) { frame.Changed(); fresh = false; }
                float s = Math.Min(Width / (float)frame.Width, Height / (float)frame.Height), w = frame.Width * s, h = frame.Height * s;
                e.Graphics.DrawImage(frame, (Width - w) / 2, (Height - h) / 2, w, h);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed && player != IntPtr.Zero) { libvlc_media_player_stop(player); libvlc_media_player_release(player); }
            base.Dispose(disposing);
        }

        public sealed class Playlist(AxVLCPlugin2 o)
        {
            public Items items => new(o);
            public int add(string mrl) { o.mrl = mrl; Load(); return 0; }
            internal void Load()
            {
                if (o.player == IntPtr.Zero || string.IsNullOrEmpty(o.mrl)) return;
                string m = o.mrl.StartsWith("file:///", StringComparison.Ordinal) ? Uri.UnescapeDataString(o.mrl[7..]) : o.mrl;
                IntPtr media = m.StartsWith('/') ? libvlc_media_new_path(instance, m) : libvlc_media_new_location(instance, m);
                if (media == IntPtr.Zero) return;
                libvlc_media_player_set_media(o.player, media);
                libvlc_media_release(media);
            }
            public void play() { if (o.player == IntPtr.Zero) return; if (o.input.state == 4) libvlc_media_player_set_pause(o.player, 0); else libvlc_media_player_play(o.player); }
            public void pause() { if (o.player != IntPtr.Zero) libvlc_media_player_set_pause(o.player, 1); }
            public void stop() { if (o.player != IntPtr.Zero) libvlc_media_player_stop(o.player); }
        }
        public readonly struct Items(AxVLCPlugin2 o) { public void clear() => o.mrl = null; }
        public sealed class Input(AxVLCPlugin2 o)
        {
            public double time { get => o.player == IntPtr.Zero ? 0 : libvlc_media_player_get_time(o.player); set { if (o.player != IntPtr.Zero) libvlc_media_player_set_time(o.player, (long)value); } }
            /// <summary>3 = playing, 4 = paused, 5 = stopped, 6 = ended.</summary>
            public int state => o.player == IntPtr.Zero ? 5 : libvlc_media_player_get_state(o.player);
        }
        public sealed class Audio(AxVLCPlugin2 o)
        {
            public bool mute { get; set { field = value; if (o.player != IntPtr.Zero) libvlc_audio_set_mute(o.player, value ? 1 : 0); } }
            public int volume { get; set { field = value; if (o.player != IntPtr.Zero) libvlc_audio_set_volume(o.player, value); } }
        }
    }
}
namespace AXVLC { }
