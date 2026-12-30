// Compiled into every project that contains Windows Forms designer code. The designer refers to these two framework types by their
// full names; types declared in the compilation itself take precedence over referenced ones.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;

namespace System.Resources
{
    public class ResourceManager
    {
        private readonly Assembly assembly;
        private readonly string name;
        private Dictionary<string, object> values;

        public ResourceManager(string baseName, Assembly assembly) { this.assembly = assembly; name = baseName[(baseName.LastIndexOf('.') + 1)..]; full = baseName; }
        public ResourceManager(Type type) : this(type.FullName, type.Assembly) { }
        private readonly string full;

        protected Dictionary<string, object> Load()
        {
            if (values != null) return values;
            values = [];
            // "LiveSplit.Properties.Resources" is stored as "resx/Properties/Resources.resx"; prefer the longest matching path.
            string resource = assembly.GetManifestResourceNames()
                .Where(r => r.StartsWith("resx/", StringComparison.Ordinal) && Path.GetFileNameWithoutExtension(r) == name)
                .OrderByDescending(r => full.EndsWith(r[5..^5].Replace('/', '.').Replace('\\', '.'), StringComparison.Ordinal)).FirstOrDefault();
            if (resource == null) return values;
            var document = new XmlDocument();
            using (Stream s = assembly.GetManifestResourceStream(resource)) document.Load(s);
            foreach (XmlElement data in document.DocumentElement.SelectNodes("data"))
            {
                string value = data["value"]?.InnerText ?? "";
                try { values[data.GetAttribute("name")] = Parse(data.GetAttribute("type"), data.GetAttribute("mimetype"), value); }
                catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException or NotSupportedException) { values[data.GetAttribute("name")] = null; }
            }
            return values;
        }

        private object Parse(string type, string mime, string value)
        {
            if (type.StartsWith("System.Resources.ResXFileRef", StringComparison.Ordinal))
            {
                string[] parts = value.Split(';');
                string file = parts[0].Replace('\\', '/');
                return Create(parts[1], ReadFile(Path.GetFileName(file)));
            }
            if (mime.EndsWith("bytearray.base64", StringComparison.Ordinal)) return Create(type, Convert.FromBase64String(value));
            if (mime.EndsWith("binary.base64", StringComparison.Ordinal))
                return value.Length > 0 && !type.Contains("AxHost") ? LiveSplitLinux.NrbfFormatter.Deserialize(new MemoryStream(Convert.FromBase64String(value))) : null;
            if (type.Length == 0 || type.StartsWith("System.String", StringComparison.Ordinal)) return value;
            if (type.StartsWith("System.Drawing.Point,", StringComparison.Ordinal)) { int[] n = [.. value.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture))]; return new Drawing.Point(n[0], n[1]); }
            if (type.StartsWith("System.Drawing.Size,", StringComparison.Ordinal)) { int[] n = [.. value.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture))]; return new Drawing.Size(n[0], n[1]); }
            if (type.StartsWith("System.Boolean", StringComparison.Ordinal)) return bool.Parse(value);
            if (type.StartsWith("System.Int32", StringComparison.Ordinal)) return int.Parse(value, CultureInfo.InvariantCulture);
            // Enumerations and the like stay text; ApplyResources converts them to what the property needs.
            return value;
        }

        private byte[] ReadFile(string file)
        {
            using Stream s = assembly.GetManifestResourceStream("file/" + file);
            if (s == null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        private static object Create(string type, byte[] data)
        {
            if (data == null) return null;
            if (type.StartsWith("System.Drawing.Bitmap", StringComparison.Ordinal)) return Drawing.Image.FromStream(new MemoryStream(data));
            if (type.StartsWith("System.Drawing.Icon", StringComparison.Ordinal)) return new Drawing.Icon(new MemoryStream(data));
            if (type.StartsWith("System.Byte[]", StringComparison.Ordinal)) return data;
            return type.StartsWith("System.String", StringComparison.Ordinal) ? new StreamReader(new MemoryStream(data)).ReadToEnd() : null;
        }

        public object GetObject(string key, CultureInfo culture = null) => Load().GetValueOrDefault(key);
        public string GetString(string key, CultureInfo culture = null) => Load().GetValueOrDefault(key) as string;
    }
}

namespace System.ComponentModel
{
    public class ComponentResourceManager(Type type) : Resources.ResourceManager(type)
    {
        /// <summary>Sets the properties stored for an object, which is how the designer writes localisable forms.</summary>
        public void ApplyResources(object value, string objectName)
        {
            foreach ((string key, object stored) in Load())
            {
                if (stored == null || !key.StartsWith(objectName + ".", StringComparison.Ordinal)) continue;
                PropertyDescriptor property = TypeDescriptor.GetProperties(value).Find(key[(objectName.Length + 1)..], false);
                if (property == null || property.IsReadOnly) continue;
                object converted = Convert(stored, property.PropertyType);
                if (converted != null) property.SetValue(value, converted);
            }
        }

        private static object Convert(object stored, Type type)
        {
            if (type.IsInstanceOfType(stored)) return stored;
            if (stored is not string text) return null;
            if (type.IsEnum) return Enum.TryParse(type, text, out object e) ? e : null;
            if (type == typeof(Windows.Forms.Padding))
            {
                int[] n = [.. text.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture))];
                return new Windows.Forms.Padding(n[0], n[1], n[2], n[3]);
            }
            if (type == typeof(Drawing.Font))
            {
                string[] parts = text.Split(',');
                return new Drawing.Font(parts[0].Trim(), float.Parse(parts[1].Replace("pt", ""), CultureInfo.InvariantCulture), text.Contains("Bold") ? Drawing.FontStyle.Bold : Drawing.FontStyle.Regular);
            }
            TypeConverter converter = TypeDescriptor.GetConverter(type);
            return converter.CanConvertFrom(typeof(string)) ? converter.ConvertFromInvariantString(text) : null;
        }
    }
}
