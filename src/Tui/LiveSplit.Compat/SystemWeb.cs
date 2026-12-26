// System.Web.Extensions' JavaScriptSerializer, implemented on top of System.Text.Json.

using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace System.Web.Script.Serialization;

public abstract class JavaScriptConverter
{
    public abstract IEnumerable<Type> SupportedTypes { get; }
    public abstract object Deserialize(IDictionary<string, object> dictionary, Type type, JavaScriptSerializer serializer);
    public abstract IDictionary<string, object> Serialize(object obj, JavaScriptSerializer serializer);
}

public class JavaScriptSerializer
{
    public int MaxJsonLength { get; set; }
    public int RecursionLimit { get; set; }
    private readonly List<JavaScriptConverter> converters = [];

    public void RegisterConverters(IEnumerable<JavaScriptConverter> list) => converters.AddRange(list);

    public string Serialize(object value) => JsonSerializer.Serialize(value);

    public T Deserialize<T>(string json)
    {
        if (typeof(T) == typeof(object))
        {
            return (T)DeserializeObject(json);
        }

        // Unlike System.Text.Json, the original coerces numbers and booleans into strings.
        if (typeof(T) == typeof(Dictionary<string, string>))
        {
            var raw = (IDictionary<string, object>)ToObject(JsonDocument.Parse(json).RootElement);
            return (T)(object)raw.ToDictionary(x => x.Key, x => x.Value == null ? null : Convert.ToString(x.Value, CultureInfo.InvariantCulture));
        }

        return JsonSerializer.Deserialize<T>(json);
    }

    public object DeserializeObject(string json)
    {
        using var document = JsonDocument.Parse(json);
        object result = ToObject(document.RootElement);
        JavaScriptConverter converter = converters.FirstOrDefault(x => x.SupportedTypes.Contains(typeof(object)));
        return result is IDictionary<string, object> dictionary && converter != null
            ? converter.Deserialize(dictionary, typeof(object), this)
            : result;
    }

    private static object ToObject(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var dictionary = new Dictionary<string, object>();
                foreach (JsonProperty property in e.EnumerateObject())
                {
                    dictionary[property.Name] = ToObject(property.Value);
                }

                return dictionary;
            case JsonValueKind.Array:
                return new ArrayList(e.EnumerateArray().Select(ToObject).ToArray());
            case JsonValueKind.String:
                return e.GetString();
            case JsonValueKind.Number:
                return e.TryGetInt32(out int i) ? i : e.TryGetInt64(out long l) ? l : e.TryGetDecimal(out decimal d) ? d : e.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }
}
