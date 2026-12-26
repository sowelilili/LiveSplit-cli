// Splits and layouts store images and fonts in .NET Framework's binary serialization format (MS-NRBF).
// Modern .NET no longer ships a working BinaryFormatter, and it was never safe to use on downloaded files.
// This one can only ever produce images and fonts, and writes exactly what the Windows version expects.

using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace System.Runtime.Serialization.Formatters.Binary;

public sealed class BinaryFormatter
{
    private const string DrawingLibrary = "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

    private enum Record : byte
    {
        Header = 0, ClassWithId = 1, SystemClassWithMembersAndTypes = 4, ClassWithMembersAndTypes = 5, String = 6,
        MemberReference = 9, Null = 10, End = 11, Library = 12, PrimitiveArray = 15
    }

    public void Serialize(Stream stream, object graph)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, true);
        w.Write((byte)Record.Header);
        w.Write(1);
        w.Write(-1);
        w.Write(1);
        w.Write(0);
        w.Write((byte)Record.Library);
        w.Write(2);
        w.Write(DrawingLibrary);

        switch (graph)
        {
            case Image image:
                w.Write((byte)Record.ClassWithMembersAndTypes);
                w.Write(1);
                w.Write("System.Drawing.Bitmap");
                w.Write(1);
                w.Write("Data");
                w.Write((byte)7); // Primitive array
                w.Write((byte)2); // of bytes
                w.Write(2);
                w.Write((byte)Record.MemberReference);
                w.Write(3);
                w.Write((byte)Record.PrimitiveArray);
                w.Write(3);
                w.Write(image.EncodedBytes.Length);
                w.Write((byte)2);
                w.Write(image.EncodedBytes);
                break;
            case Font font:
                w.Write((byte)Record.ClassWithMembersAndTypes);
                w.Write(1);
                w.Write("System.Drawing.Font");
                w.Write(4);
                w.Write("Name");
                w.Write("Size");
                w.Write("Style");
                w.Write("Unit");
                w.Write([1, 0, 4, 4]); // String, primitive, class, class
                w.Write((byte)11); // Single
                w.Write("System.Drawing.FontStyle");
                w.Write(2);
                w.Write("System.Drawing.GraphicsUnit");
                w.Write(2);
                w.Write(2);
                w.Write((byte)Record.String);
                w.Write(3);
                w.Write(font.Name);
                w.Write(font.Size);
                WriteEnum(w, -4, "System.Drawing.FontStyle", (int)font.Style);
                WriteEnum(w, -5, "System.Drawing.GraphicsUnit", (int)font.Unit);
                break;
            default:
                throw new SerializationException($"{graph?.GetType()} can't be serialized.");
        }

        w.Write((byte)Record.End);
    }

    private static void WriteEnum(BinaryWriter w, int id, string type, int value)
    {
        w.Write((byte)Record.ClassWithMembersAndTypes);
        w.Write(id);
        w.Write(type);
        w.Write(1);
        w.Write("value__");
        w.Write((byte)0);
        w.Write((byte)8); // Int32
        w.Write(2);
        w.Write(value);
    }

    private sealed class Node
    {
        public string Type;
        public Dictionary<string, object> Members = [];
    }

    private sealed record Reference(int Id);

    private sealed record Layout(string Type, string[] Members, byte[] Kinds, object[] Info);

    public object Deserialize(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, true);
        var objects = new Dictionary<int, object>();
        var layouts = new Dictionary<int, Layout>();
        Node root = null;

        while (true)
        {
            object value = ReadRecord(r, objects, layouts, out bool end);
            if (end)
            {
                break;
            }

            root ??= value as Node;
        }

        object Resolve(string name)
        {
            object value = root.Members.GetValueOrDefault(name);
            return value is Reference reference ? objects.GetValueOrDefault(reference.Id) : value;
        }

        switch (root?.Type)
        {
            case "System.Drawing.Bitmap" or "System.Drawing.Icon" when Resolve("Data") is byte[] data:
                return Image.FromBytes(data);
            case "System.Drawing.Icon" when Resolve("IconData") is byte[] data:
                return Image.FromBytes(data);
            case "System.Drawing.Font":
                int Enumeration(string name) => (int)((Node)Resolve(name)).Members["value__"];
                return new Font((string)Resolve("Name"), (float)Resolve("Size"), (FontStyle)Enumeration("Style"), (GraphicsUnit)Enumeration("Unit"));
            default:
                throw new SerializationException($"The type \"{root?.Type}\" is not supported.");
        }
    }

    private static object ReadRecord(BinaryReader r, Dictionary<int, object> objects, Dictionary<int, Layout> layouts, out bool end)
    {
        end = false;
        var record = (Record)r.ReadByte();
        switch (record)
        {
            case Record.Header:
                r.ReadBytes(16);
                return null;
            case Record.Library:
                r.ReadInt32();
                r.ReadString();
                return null;
            case Record.ClassWithId:
            {
                int id = r.ReadInt32();
                return ReadMembers(r, id, layouts[r.ReadInt32()], objects, layouts);
            }
            case Record.SystemClassWithMembersAndTypes:
            case Record.ClassWithMembersAndTypes:
            {
                int id = r.ReadInt32();
                string type = r.ReadString();
                int count = r.ReadInt32();
                if (count is < 0 or > 1000)
                {
                    throw new SerializationException("Invalid member count.");
                }

                string[] names = [.. Enumerable.Range(0, count).Select(_ => r.ReadString())];
                byte[] kinds = r.ReadBytes(count);
                object[] info = new object[count];
                for (int i = 0; i < count; i++)
                {
                    switch (kinds[i])
                    {
                        case 0 or 7:
                            info[i] = r.ReadByte();
                            break;
                        case 3:
                            r.ReadString();
                            break;
                        case 4:
                            r.ReadString();
                            r.ReadInt32();
                            break;
                    }
                }

                if (record == Record.ClassWithMembersAndTypes)
                {
                    r.ReadInt32();
                }

                layouts[id] = new Layout(type, names, kinds, info);
                return ReadMembers(r, id, layouts[id], objects, layouts);
            }
            case Record.String:
            {
                int id = r.ReadInt32();
                return objects[id] = r.ReadString();
            }
            case Record.MemberReference:
                return new Reference(r.ReadInt32());
            case Record.Null:
                return null;
            case Record.PrimitiveArray:
            {
                int id = r.ReadInt32();
                int length = r.ReadInt32();
                if (r.ReadByte() != 2)
                {
                    throw new SerializationException("Only byte arrays are supported.");
                }

                return objects[id] = r.ReadBytes(length);
            }
            case Record.End:
                end = true;
                return null;
            default:
                throw new SerializationException($"Unsupported record {record}.");
        }
    }

    private static Node ReadMembers(BinaryReader r, int id, Layout layout, Dictionary<int, object> objects, Dictionary<int, Layout> layouts)
    {
        var node = new Node { Type = layout.Type };
        objects[id] = node;
        for (int i = 0; i < layout.Members.Length; i++)
        {
            node.Members[layout.Members[i]] = layout.Kinds[i] == 0
                ? (byte)layout.Info[i] switch
                {
                    1 => r.ReadBoolean(),
                    2 => r.ReadByte(),
                    6 => r.ReadDouble(),
                    7 => r.ReadInt16(),
                    8 => r.ReadInt32(),
                    9 => r.ReadInt64(),
                    11 => r.ReadSingle(),
                    _ => throw new SerializationException("Unsupported primitive.")
                }
                : ReadRecord(r, objects, layouts, out _);
        }

        return node;
    }
}
