using System;
using System.Drawing;
using System.IO;
using System.Text;

namespace LiveSplitLinux
{
    /// <summary>
    /// Reads and writes the two .NET Framework BinaryFormatter payloads that occur in LiveSplit files: System.Drawing.Font and
    /// System.Drawing.Bitmap. The output is byte compatible with Windows, so files can be exchanged in both directions, and unlike
    /// BinaryFormatter this never instantiates types named by the file.
    /// </summary>
    public static class NrbfFormatter
    {
        private const string DrawingAssembly = "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

        public static byte[] Serialize(object value)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms, new UTF8Encoding(false));
            w.Write((byte)0); w.Write(1); w.Write(-1); w.Write(1); w.Write(0);
            w.Write((byte)12); w.Write(2); w.Write(DrawingAssembly);
            switch (value)
            {
                case Font font:
                    w.Write((byte)5); w.Write(1); w.Write("System.Drawing.Font"); w.Write(4);
                    w.Write("Name"); w.Write("Size"); w.Write("Style"); w.Write("Unit");
                    w.Write((byte)1); w.Write((byte)0); w.Write((byte)4); w.Write((byte)4);
                    w.Write((byte)11);
                    w.Write("System.Drawing.FontStyle"); w.Write(2);
                    w.Write("System.Drawing.GraphicsUnit"); w.Write(2);
                    w.Write(2);
                    w.Write((byte)6); w.Write(3); w.Write(font.Name);
                    w.Write(font.Size);
                    WriteEnum(w, -4, "System.Drawing.FontStyle", (int)font.Style);
                    WriteEnum(w, -5, "System.Drawing.GraphicsUnit", (int)font.Unit);
                    break;
                case Image image:
                    byte[] data = image.ToBytes(image.Encoded != null ? image.RawFormat : System.Drawing.Imaging.ImageFormat.Png);
                    w.Write((byte)5); w.Write(1); w.Write("System.Drawing.Bitmap"); w.Write(1); w.Write("Data");
                    w.Write((byte)7); w.Write((byte)2);
                    w.Write(2);
                    w.Write((byte)9); w.Write(3);
                    w.Write((byte)15); w.Write(3); w.Write(data.Length); w.Write((byte)2); w.Write(data);
                    break;
                default:
                    throw new NotSupportedException($"Cannot serialize {value?.GetType()}");
            }
            w.Write((byte)11);
            w.Flush();
            return ms.ToArray();
        }

        private static void WriteEnum(BinaryWriter w, int id, string name, int value)
        {
            w.Write((byte)5); w.Write(id); w.Write(name); w.Write(1); w.Write("value__"); w.Write((byte)0); w.Write((byte)8); w.Write(2); w.Write(value);
        }

        public static object Deserialize(Stream stream)
        {
            using var r = new BinaryReader(stream, Encoding.UTF8, true);
            string name = null, typeName = null;
            float size = 0;
            int style = 0, unit = 3;
            while (true)
            {
                byte record = r.ReadByte();
                switch (record)
                {
                    case 0: r.ReadBytes(16); break;
                    case 12: r.ReadInt32(); r.ReadString(); break;
                    case 5:
                    {
                        r.ReadInt32();
                        typeName = r.ReadString();
                        int count = r.ReadInt32();
                        var members = new string[count];
                        for (int i = 0; i < count; i++) members[i] = r.ReadString();
                        byte[] kinds = r.ReadBytes(count);
                        foreach (byte k in kinds)
                        {
                            if (k is 0 or 7) r.ReadByte();
                            else if (k == 3) r.ReadString();
                            else if (k == 4) { r.ReadString(); r.ReadInt32(); }
                        }
                        r.ReadInt32();
                        if (typeName == "System.Drawing.Font")
                        {
                            foreach (string m in members)
                            {
                                switch (m)
                                {
                                    case "Name": Expect(r, 6); r.ReadInt32(); name = r.ReadString(); break;
                                    case "Size": size = r.ReadSingle(); break;
                                    case "Style": style = ReadEnum(r); break;
                                    case "Unit": unit = ReadEnum(r); break;
                                    default: throw new InvalidDataException("Unexpected font member " + m);
                                }
                            }
                            return new Font(name, size, (FontStyle)style, (GraphicsUnit)unit);
                        }
                        // Found in the resources of the colour picker.
                        if (typeName == "System.Drawing.PointF") return new PointF(r.ReadSingle(), r.ReadSingle());
                        if (typeName is not ("System.Drawing.Bitmap" or "System.Drawing.Icon")) throw new InvalidDataException("Unsupported serialized type " + typeName);
                        break;
                    }
                    case 9: r.ReadInt32(); break;
                    case 8: r.ReadByte(); r.ReadInt32(); break;
                    case 15:
                    {
                        r.ReadInt32();
                        int length = r.ReadInt32();
                        if (r.ReadByte() != 2) throw new InvalidDataException("Expected a byte array");
                        return Image.FromStream(new MemoryStream(r.ReadBytes(length)));
                    }
                    default: throw new InvalidDataException("Unsupported serialization record " + record);
                }
            }
        }

        private static void Expect(BinaryReader r, byte record) { if (r.ReadByte() != record) throw new InvalidDataException("Malformed serialized font"); }

        private static int ReadEnum(BinaryReader r)
        {
            byte record = r.ReadByte();
            if (record == 1) { r.ReadInt32(); r.ReadInt32(); return r.ReadInt32(); }
            if (record != 5) throw new InvalidDataException("Malformed serialized enum");
            r.ReadInt32(); r.ReadString(); r.ReadInt32(); r.ReadString(); r.ReadByte(); r.ReadByte(); r.ReadInt32();
            return r.ReadInt32();
        }
    }
}
