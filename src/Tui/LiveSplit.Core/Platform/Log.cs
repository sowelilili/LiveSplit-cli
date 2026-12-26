// Replaces LiveSplit.Core/Options/Log.cs, which writes to the Windows event log. Messages are kept in memory for the
// log viewer and appended to a file, as a terminal application can't print them.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace LiveSplit.Options;

public enum LogLevel { Info, Warning, Error }
public readonly record struct LogEntry(DateTime Time, LogLevel Level, string Message);

public static class Log
{
    private const int Capacity = 500;
    private static readonly LinkedList<LogEntry> entries = new();
    private static StreamWriter file;

    public static event Action<LogEntry> Logged;

    public static LogEntry[] Entries
    {
        get
        {
            lock (entries)
            {
                return [.. entries];
            }
        }
    }

    public static void OpenFile(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            file = new StreamWriter(path, false) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error(ex);
        }
    }

    private static void Write(LogLevel level, string message, string details = null)
    {
        var entry = new LogEntry(DateTime.Now, level, message ?? "");
        lock (entries)
        {
            entries.AddLast(entry);
            if (entries.Count > Capacity)
            {
                entries.RemoveFirst();
            }

            try
            {
                file?.WriteLine($"{entry.Time:HH:mm:ss.fff} {level,-7} {message}{(details == null ? "" : "\n" + details)}");
            }
            catch (IOException) { }
        }

        // Auto splitter authors watch these messages with external tools.
        Debug.WriteLine(message);
        Logged?.Invoke(entry);
    }

    public static void Error(Exception ex) => Write(LogLevel.Error, ex.Message, ex.ToString());
    public static void Error(string message) => Write(LogLevel.Error, message);
    public static void Info(string message) => Write(LogLevel.Info, message);
    public static void Warning(string message) => Write(LogLevel.Warning, message);
}
