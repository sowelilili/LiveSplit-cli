using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace LiveSplitLinux.Input
{
    /// <summary>Access to /dev/input. Reading keyboards needs membership of the "input" group; gamepads are usually open to the logged-in user.</summary>
    internal sealed unsafe class Evdev : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Event { public long Sec, Usec; public ushort Type, Code; public int Value; }
        [StructLayout(LayoutKind.Sequential)]
        public struct AbsInfo { public int Value, Minimum, Maximum, Fuzz, Flat, Resolution; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Id { public ushort Bus, Vendor, Product, Version; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PollFd { public int Fd; public short Events, Revents; }

        [DllImport("libc", SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc")] private static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] private static extern nint read(int fd, void* buffer, nint count);
        [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, ulong request, void* arg);
        [DllImport("libc", SetLastError = true)] private static extern int poll(PollFd* fds, ulong count, int timeout);

        public const int EV_KEY = 1, EV_REL = 2, EV_ABS = 3;
        private int fd;
        public string Path { get; }
        public string Name { get; }
        public Id Identity { get; }

        private Evdev(string path, int fd)
        {
            Path = path; this.fd = fd;
            byte* name = stackalloc byte[256];
            int n = ioctl(fd, Request(2, 0x06, 256), name);
            Name = n > 1 ? Encoding.UTF8.GetString(name, n - 1) : System.IO.Path.GetFileName(path);
            Id id = default;
            ioctl(fd, Request(2, 0x02, sizeof(Id)), &id);
            Identity = id;
        }

        private static ulong Request(uint dir, uint nr, int size) => (dir << 30) | ((uint)size << 16) | ('E' << 8) | nr;

        public static IEnumerable<string> Devices()
        {
            try { return [.. Directory.EnumerateFiles("/dev/input", "event*").OrderBy(p => int.TryParse(System.IO.Path.GetFileName(p)[5..], out int n) ? n : 0)]; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        }

        public static Evdev Open(string path) { int fd = open(path, 0x800 | 0x80000); return fd < 0 ? null : new Evdev(path, fd); }

        public bool Has(int type, int code)
        {
            byte* bits = stackalloc byte[96];
            new Span<byte>(bits, 96).Clear();
            return ioctl(fd, Request(2, (uint)(0x20 + type), 96), bits) >= 0 && (bits[code / 8] & (1 << (code % 8))) != 0;
        }
        public AbsInfo Axis(int code) { AbsInfo a = default; ioctl(fd, Request(2, (uint)(0x40 + code), sizeof(AbsInfo)), &a); return a; }
        public bool IsKeyboard => Has(EV_KEY, 30) && Has(EV_KEY, 44) && Has(EV_KEY, 28);
        public bool IsMouse => Has(EV_KEY, 0x110) && Has(EV_REL, 0);
        public bool IsGamepad => (Has(EV_KEY, 0x130) || Has(EV_KEY, 0x120)) && !IsKeyboard;

        /// <summary>Waits up to <paramref name="timeout"/> ms. Returns false once the device is gone.</summary>
        public bool Read(List<Event> into, int timeout)
        {
            into.Clear();
            var p = new PollFd { Fd = fd, Events = 1 };
            int ready = poll(&p, 1, timeout);
            if (ready == 0) return true;
            if (ready > 0 && (p.Revents & (8 | 16)) != 0) return false;
            Event* buffer = stackalloc Event[64];
            while (true)
            {
                nint n = read(fd, buffer, 64 * sizeof(Event));
                if (n <= 0) return n == 0 ? false : Marshal.GetLastPInvokeError() is 11 or 4;
                for (int i = 0; i < n / sizeof(Event); i++) into.Add(buffer[i]);
            }
        }
        public void Dispose() { if (fd >= 0) close(fd); fd = -1; }
    }
}
