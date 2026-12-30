using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace System.Web.Script.Serialization
{
    public abstract class JavaScriptConverter
    {
        public abstract IEnumerable<Type> SupportedTypes { get; }
        public abstract object Deserialize(IDictionary<string, object> dictionary, Type type, JavaScriptSerializer serializer);
        public abstract IDictionary<string, object> Serialize(object obj, JavaScriptSerializer serializer);
    }

    /// <summary>The subset of System.Web.Extensions' serializer that LiveSplit uses, on top of System.Text.Json.</summary>
    public class JavaScriptSerializer
    {
        private static readonly JsonSerializerOptions options = new()
        {
            IncludeFields = true, PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString,
            Encoder = Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        private readonly List<JavaScriptConverter> converters = [];
        public int MaxJsonLength { get; set; } = 2097152;
        public int RecursionLimit { get; set; } = 100;
        public void RegisterConverters(IEnumerable<JavaScriptConverter> c) => converters.AddRange(c);

        public string Serialize(object o) => JsonSerializer.Serialize(o, o?.GetType() ?? typeof(object), options);
        public object DeserializeObject(string json) => Deserialize<object>(json);
        public T Deserialize<T>(string json) => (T)Deserialize(json, typeof(T));
        public object Deserialize(string json, Type type)
        {
            if (type != typeof(object) && type != typeof(Dictionary<string, object>) && type != typeof(IDictionary<string, object>)) return JsonSerializer.Deserialize(json, type, options);
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 256, AllowTrailingCommas = true });
            object value = Convert(document.RootElement);
            if (value is IDictionary<string, object> d && converters.FirstOrDefault(c => c.SupportedTypes.Contains(type)) is { } converter) return converter.Deserialize(d, type, this);
            return value;
        }

        private static object Convert(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    var d = new Dictionary<string, object>();
                    foreach (JsonProperty p in e.EnumerateObject()) d[p.Name] = Convert(p.Value);
                    return d;
                case JsonValueKind.Array:
                    var list = new ArrayList();
                    foreach (JsonElement x in e.EnumerateArray()) list.Add(Convert(x));
                    return list;
                case JsonValueKind.String: return e.GetString();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Number:
                    if (e.TryGetInt32(out int i)) return i;
                    if (e.TryGetInt64(out long l)) return l;
                    return e.TryGetDecimal(out decimal m) ? m : e.GetDouble();
                default: return null;
            }
        }
    }
}
