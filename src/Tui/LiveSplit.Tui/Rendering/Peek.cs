using System;
using System.Collections.Concurrent;
using System.Reflection;

namespace LiveSplit.Tui.Rendering;

/// <summary>
/// Reads what a component has worked out. The labels are not public, as the original draws them itself, and components
/// are loaded at runtime, so there is no compile time reference to them either.
/// </summary>
public static class Peek
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly ConcurrentDictionary<(Type, string), Func<object, object>> cache = new();

    public static object Raw(object target, string name)
    {
        return target == null ? null : cache.GetOrAdd((target.GetType(), name), static key =>
        {
            for (Type type = key.Item1; type != null; type = type.BaseType)
            {
                if (type.GetProperty(key.Item2, Flags | BindingFlags.DeclaredOnly) is { } property && property.GetIndexParameters().Length == 0)
                {
                    return property.GetValue;
                }

                if (type.GetField(key.Item2, Flags | BindingFlags.DeclaredOnly) is { } field)
                {
                    return field.GetValue;
                }
            }

            return _ => null;
        })(target);
    }

    public static T Get<T>(object target, string name, T fallback = default) => Raw(target, name) is T value ? value : fallback;
}
