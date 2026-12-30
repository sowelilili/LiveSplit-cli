using LiveSplit.Options;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace LiveSplit.Web;

public enum CredentialType { Generic = 1 }

public class Credential
{
    public CredentialType CredentialType { get; }
    public string ApplicationName { get; }
    public string UserName { get; }
    public string Password { get; }

    public Credential(CredentialType credentialType, string applicationName, string userName, string password)
    {
        ApplicationName = applicationName;
        UserName = userName;
        Password = password;
        CredentialType = credentialType;
    }
}

/// <summary>
/// Stores access tokens in the desktop's keyring through libsecret's secret-tool. Without one they go to a file only the user can read.
/// </summary>
public static class CredentialManager
{
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiveSplit", "credentials.json");

    public static Credential ReadCredential(string applicationName)
    {
        string stored = SecretTool(null, "lookup", "service", "LiveSplit", "account", applicationName);
        if (string.IsNullOrEmpty(stored))
        {
            LoadFile().TryGetValue(applicationName, out stored);
        }

        if (string.IsNullOrEmpty(stored))
        {
            return null;
        }

        string[] parts = JsonSerializer.Deserialize<string[]>(stored);
        return new Credential(CredentialType.Generic, applicationName, parts[0], parts[1]);
    }

    public static void WriteCredential(string applicationName, string userName, string secret)
    {
        string value = JsonSerializer.Serialize(new[] { userName ?? Environment.UserName, secret });
        if (SecretTool(value, "store", "--label=" + applicationName, "service", "LiveSplit", "account", applicationName) != null)
        {
            return;
        }

        Dictionary<string, string> all = LoadFile();
        all[applicationName] = value;
        SaveFile(all);
    }

    public static bool CredentialExists(string applicationName) => ReadCredential(applicationName) != null;

    public static void DeleteCredential(string applicationName)
    {
        SecretTool(null, "clear", "service", "LiveSplit", "account", applicationName);
        Dictionary<string, string> all = LoadFile();
        if (all.Remove(applicationName))
        {
            SaveFile(all);
        }
    }

    /// <returns>The output, or null if the tool is missing or failed.</returns>
    private static string SecretTool(string input, params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo("secret-tool") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info);
            process.StandardInput.Write(input);
            process.StandardInput.Close();
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(10000))
            {
                process.Kill();
                return null;
            }

            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            return null;
        }
    }

    private static Dictionary<string, string> LoadFile()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) : [];
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            Log.Error(e);
            return [];
        }
    }

    private static void SaveFile(Dictionary<string, string> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        using var stream = new FileStream(FilePath, new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
        JsonSerializer.Serialize(stream, all);
    }
}
