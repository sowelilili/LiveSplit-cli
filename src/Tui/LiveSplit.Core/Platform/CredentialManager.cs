// Replaces LiveSplit.Core/Web/CredentialManager.cs, which stores secrets in the Windows credential vault.
// Here they live in a file only the current user can read, just like most command line tools do it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace LiveSplit.Web;

public static class CredentialManager
{
    private static readonly object fileLock = new();

    public static string StorePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "LiveSplit", "credentials.json");

    private sealed class Entry
    {
        public string UserName { get; set; }
        public string Password { get; set; }
    }

    private static Dictionary<string, Entry> Load()
    {
        try
        {
            return File.Exists(StorePath) ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(StorePath)) : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void Save(Dictionary<string, Entry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var stream = new FileStream(StorePath, options);
        JsonSerializer.Serialize(stream, entries);
    }

    public static Credential ReadCredential(string applicationName)
    {
        lock (fileLock)
        {
            return Load().TryGetValue(applicationName, out Entry e) ? new Credential(applicationName, e.UserName, e.Password) : null;
        }
    }

    public static void WriteCredential(string applicationName, string userName, string secret)
    {
        lock (fileLock)
        {
            Dictionary<string, Entry> entries = Load();
            entries[applicationName] = new Entry { UserName = userName, Password = secret };
            Save(entries);
        }
    }

    public static bool CredentialExists(string applicationName) => ReadCredential(applicationName) != null;

    public static void DeleteCredential(string applicationName)
    {
        lock (fileLock)
        {
            Dictionary<string, Entry> entries = Load();
            if (entries.Remove(applicationName))
            {
                Save(entries);
            }
        }
    }
}

public class Credential(string applicationName, string userName, string password)
{
    public string ApplicationName { get; } = applicationName;
    public string UserName { get; } = userName;
    public string Password { get; } = password;
}
