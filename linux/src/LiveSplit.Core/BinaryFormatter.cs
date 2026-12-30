using System.IO;

namespace System.Runtime.Serialization.Formatters.Binary;

/// <summary>Replaces the class .NET no longer has. Only handles the fonts and images found in LiveSplit's files.</summary>
internal sealed class BinaryFormatter
{
    public object Deserialize(Stream stream) => LiveSplitLinux.NrbfFormatter.Deserialize(stream);

    public void Serialize(Stream stream, object value)
    {
        byte[] data = LiveSplitLinux.NrbfFormatter.Serialize(value);
        stream.Write(data, 0, data.Length);
    }
}
