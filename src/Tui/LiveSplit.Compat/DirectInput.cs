// The slice of SharpDX.DirectInput that LiveSplit's gamepad hook uses, backed by the Linux joystick API.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SharpDX.DirectInput;

public enum DeviceType { Device = 17, Mouse = 18, Keyboard = 19, Joystick = 20, Gamepad = 21 }

public enum JoystickOffset
{
    X = 0, Y = 4, Z = 8, RotationX = 12, RotationY = 16, RotationZ = 20, Sliders0 = 24, Sliders1 = 28,
    PointOfViewControllers0 = 32, PointOfViewControllers1 = 36, PointOfViewControllers2 = 40, PointOfViewControllers3 = 44,
    Buttons0 = 48, Buttons1, Buttons2, Buttons3, Buttons4, Buttons5, Buttons6, Buttons7, Buttons8, Buttons9, Buttons10, Buttons11,
    Buttons12, Buttons13, Buttons14, Buttons15, Buttons16, Buttons17, Buttons18, Buttons19, Buttons20, Buttons21, Buttons22, Buttons23,
    Buttons24, Buttons25, Buttons26, Buttons27, Buttons28, Buttons29, Buttons30, Buttons31
}

public struct JoystickUpdate
{
    public JoystickOffset Offset { get; set; }
    public int Value { get; set; }
}

public class DeviceInstance
{
    public DeviceType Type { get; init; }
    public Guid InstanceGuid { get; init; }
    public string InstanceName { get; init; }
    internal string Path { get; init; }
}

public class DeviceProperties { public int BufferSize { get; set; } }

public class DirectInput
{
    internal List<DeviceInstance> Devices { get; } = [];

    public DirectInput()
    {
        if (!Directory.Exists("/dev/input"))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles("/dev/input", "js*").Order())
        {
            string id = Path.GetFileName(path), name = id;
            try
            {
                name = File.ReadAllText($"/sys/class/input/{id}/device/name").Trim();
            }
            catch (IOException) { }

            // The name is part of the saved hotkey, so it must not change when devices are plugged in differently.
            Devices.Add(new DeviceInstance
            {
                Type = DeviceType.Gamepad,
                InstanceName = name,
                InstanceGuid = new Guid(MD5.HashData(Encoding.UTF8.GetBytes(name + Devices.Count(x => x.InstanceName == name)))),
                Path = path
            });
        }
    }

    public IList<DeviceInstance> GetDevices() => Devices;
}

public class Joystick(DirectInput input, Guid guid) : IDisposable
{
    private readonly Queue<JoystickUpdate> updates = new();
    private readonly Dictionary<int, int> axes = [];
    private FileStream stream;
    private Exception error;

    public DeviceInstance Information { get; } = input.Devices.First(x => x.InstanceGuid == guid);
    public DeviceProperties Properties { get; } = new();

    public void Acquire()
    {
        stream = new FileStream(Information.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
        new System.Threading.Thread(Read) { IsBackground = true, Name = "Gamepad" }.Start();
    }

    private void Read()
    {
        // struct js_event { u32 time; s16 value; u8 type; u8 number; }
        byte[] e = new byte[8];
        try
        {
            while (true)
            {
                stream.ReadExactly(e);
                int value = BitConverter.ToInt16(e, 4), number = e[7];
                if ((e[6] & 0x80) != 0)
                {
                    if (e[6] == 0x82)
                    {
                        axes[number] = value;
                    }

                    continue;
                }

                if (e[6] == 1 && number < 32)
                {
                    Push(JoystickOffset.Buttons0 + number, value * 128);
                }
                else if (e[6] == 2)
                {
                    Axis(number, value);
                }
            }
        }
        catch (Exception ex)
        {
            error = ex;
        }
    }

    private void Axis(int number, int value)
    {
        axes[number] = value;
        if (number is 6 or 7)
        {
            // The kernel exposes the D-Pad as two axes.
            int x = Math.Sign(axes.GetValueOrDefault(6)), y = Math.Sign(axes.GetValueOrDefault(7));
            Push(JoystickOffset.PointOfViewControllers0, (x, y) switch
            {
                (0, 0) => -1,
                (0, -1) => 0,
                (1, -1) => 4500,
                (1, 0) => 9000,
                (1, 1) => 13500,
                (0, 1) => 18000,
                (-1, 1) => 22500,
                (-1, 0) => 27000,
                _ => 31500
            });
            return;
        }

        JoystickOffset? offset = number switch
        {
            0 => JoystickOffset.X,
            1 => JoystickOffset.Y,
            2 => JoystickOffset.Z,
            3 => JoystickOffset.RotationX,
            4 => JoystickOffset.RotationY,
            5 => JoystickOffset.RotationZ,
            _ => null
        };
        if (offset is { } o)
        {
            Push(o, value + 32768);
        }
    }

    private void Push(JoystickOffset offset, int value)
    {
        lock (updates)
        {
            updates.Enqueue(new JoystickUpdate { Offset = offset, Value = value });
        }
    }

    public void Poll()
    {
        if (error != null)
        {
            throw error;
        }
    }

    public JoystickUpdate[] GetBufferedData()
    {
        lock (updates)
        {
            JoystickUpdate[] result = [.. updates];
            updates.Clear();
            return result;
        }
    }

    public void Dispose() => stream?.Dispose();
}
