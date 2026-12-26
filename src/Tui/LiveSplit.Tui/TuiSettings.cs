using LiveSplit.Options;
using System;
using System.IO;
using System.Text.Json;

namespace LiveSplit.Tui;

/// <summary>
/// What only the terminal version knows. It has a file of its own next to LiveSplit's settings, as those are shared with
/// the Windows version, which would drop everything it doesn't know.
/// </summary>
public sealed class TuiSettings
{
    private const string FileName = "terminal.json";
    private static readonly JsonSerializerOptions options = new() { WriteIndented = true };

    /// <summary>Whether to use the look made for terminals instead of the one of the layout.</summary>
    public bool Native { get; set; }

    public static TuiSettings Load(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<TuiSettings>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warning($"{FileName} could not be read: {ex.Message}");
            return new();
        }
    }

    public void Save(string folder)
    {
        try
        {
            File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"{FileName} could not be written: {ex.Message}");
        }
    }
}
