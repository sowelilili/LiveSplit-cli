// Replaces LiveSplit.Core/Web/Share/ShareSettings.Designer.cs, which uses .NET Framework's user settings.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LiveSplit.Web.Share;

public sealed class ShareSettings
{
    public static ShareSettings Default { get; } = new();

    private static string FilePath => Path.Combine(Path.GetDirectoryName(CredentialManager.StorePath), "share.json");
    private Dictionary<string, string> values = [];

    private ShareSettings() { Reload(); }

    private string Get([CallerMemberName] string name = null) => values.GetValueOrDefault(name, "");
    private void Set(string value, [CallerMemberName] string name = null) => values[name] = value;

    public string TwitterFormat { get => Get(); set => Set(value); }
    public string TwitterFormatRunning { get => Get(); set => Set(value); }
    public string BlueskyFormat { get => Get(); set => Set(value); }
    public string BlueskyFormatRunning { get => Get(); set => Set(value); }
    public string TwitchFormat { get => Get(); set => Set(value); }

    public void Reload()
    {
        try
        {
            values = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            values = [];
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllText(FilePath, JsonSerializer.Serialize(values));
    }
}
