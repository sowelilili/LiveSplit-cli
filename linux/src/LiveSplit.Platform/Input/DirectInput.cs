using LiveSplitLinux.Input;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SharpDX.DirectInput
{
    /// <summary>The part of SharpDX.DirectInput that LiveSplit's GamepadHook uses, backed by /dev/input.</summary>
    public enum DeviceType { Device = 17, Mouse = 18, Keyboard = 19, Joystick = 20, Gamepad = 21 }
    public enum JoystickOffset
    {
        X = 0, Y = 4, Z = 8, RotationX = 12, RotationY = 16, RotationZ = 20, Sliders0 = 24, Sliders1 = 28,
        PointOfViewControllers0 = 32, PointOfViewControllers1 = 36, PointOfViewControllers2 = 40, PointOfViewControllers3 = 44,
        Buttons0 = 48, Buttons1, Buttons2, Buttons3, Buttons4, Buttons5, Buttons6, Buttons7, Buttons8, Buttons9, Buttons10, Buttons11, Buttons12, Buttons13, Buttons14, Buttons15,
        Buttons16, Buttons17, Buttons18, Buttons19, Buttons20, Buttons21, Buttons22, Buttons23, Buttons24, Buttons25, Buttons26, Buttons27, Buttons28, Buttons29, Buttons30, Buttons31
    }

    public class DeviceInstance { public Guid InstanceGuid { get; internal set; } public string InstanceName { get; internal set; } public DeviceType Type { get; internal set; } internal string Path; }
    public struct JoystickUpdate { public JoystickOffset Offset { get; internal set; } public int Value { get; internal set; } public int RawOffset => (int)Offset; }

    public sealed class DirectInput : IDisposable
    {
        internal static readonly Dictionary<Guid, DeviceInstance> Known = [];
        public IList<DeviceInstance> GetDevices()
        {
            var list = new List<DeviceInstance>();
            foreach (string path in Evdev.Devices())
            {
                using Evdev d = Evdev.Open(path);
                if (d == null || !(d.IsMouse || d.IsGamepad)) continue;
                Evdev.Id id = d.Identity;
                int n = 0;
                Guid guid;
                do guid = new Guid(id.Bus | (id.Vendor << 16), (short)id.Product, (short)id.Version, 0, 0, 0, 0, 0, 0, 0, (byte)n++); while (list.Any(x => x.InstanceGuid == guid));
                var instance = new DeviceInstance { InstanceGuid = guid, InstanceName = d.Name, Type = d.IsGamepad ? DeviceType.Gamepad : DeviceType.Mouse, Path = path };
                list.Add(instance);
                lock (Known) Known[guid] = instance;
            }
            return list;
        }
        public void Dispose() { }
    }

    public sealed class Joystick : IDisposable
    {
        public sealed class DeviceProperties { public int BufferSize { get; set; } }
        private readonly Evdev device;
        private readonly List<int> buttons = [];
        private readonly List<Evdev.Event> events = [];
        private readonly int[] hat = new int[8];
        private int wheel;
        public DeviceInstance Information { get; }
        public DeviceProperties Properties { get; } = new();

        public Joystick(DirectInput input, Guid guid)
        {
            lock (DirectInput.Known) Information = DirectInput.Known[guid];
            device = Evdev.Open(Information.Path) ?? throw new InvalidOperationException("Cannot open " + Information.Path);
            // Buttons are numbered in the order of their codes, starting with the first joystick or mouse button.
            for (int code = 0x110; code < 0x2ff; code++) if (device.Has(Evdev.EV_KEY, code)) buttons.Add(code);
        }

        public void Acquire() { }
        public void Unacquire() { }
        public void Poll() { }

        public JoystickUpdate[] GetBufferedData()
        {
            if (!device.Read(events, 0)) throw new InvalidOperationException(Information.InstanceName + " was disconnected.");
            var updates = new List<JoystickUpdate>();
            foreach (Evdev.Event e in events)
            {
                if (e.Type == Evdev.EV_KEY && e.Value != 2 && buttons.IndexOf(e.Code) is >= 0 and < 32 and int b) updates.Add(new JoystickUpdate { Offset = JoystickOffset.Buttons0 + b, Value = e.Value != 0 ? 128 : 0 });
                else if (e.Type == Evdev.EV_REL && e.Code == 8) updates.Add(new JoystickUpdate { Offset = JoystickOffset.Z, Value = wheel += e.Value * 120 });
                else if (e.Type == Evdev.EV_ABS && e.Code is >= 0x10 and <= 0x17)
                {
                    int i = e.Code - 0x10;
                    hat[i] = Math.Sign(e.Value);
                    int x = hat[i & ~1], y = hat[i | 1];
                    int angle = (x, y) switch { (0, 0) => -1, (0, -1) => 0, (1, -1) => 4500, (1, 0) => 9000, (1, 1) => 13500, (0, 1) => 18000, (-1, 1) => 22500, (-1, 0) => 27000, _ => 31500 };
                    updates.Add(new JoystickUpdate { Offset = JoystickOffset.PointOfViewControllers0 + (i / 2 * 4), Value = angle });
                }
                else if (e.Type == Evdev.EV_ABS && e.Code <= 7)
                {
                    Evdev.AbsInfo a = device.Axis(e.Code);
                    int v = a.Maximum > a.Minimum ? (int)((long)(e.Value - a.Minimum) * 65535 / (a.Maximum - a.Minimum)) : 32767;
                    JoystickOffset o = e.Code switch { 0 => JoystickOffset.X, 1 => JoystickOffset.Y, 2 => JoystickOffset.Z, 3 => JoystickOffset.RotationX, 4 => JoystickOffset.RotationY, 5 => JoystickOffset.RotationZ, 6 => JoystickOffset.Sliders0, _ => JoystickOffset.Sliders1 };
                    updates.Add(new JoystickUpdate { Offset = o, Value = v });
                }
            }
            return [.. updates];
        }
        public void Dispose() => device.Dispose();
    }
}
