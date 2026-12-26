using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Model.RunSavers;
using System;
using System.IO;

namespace LiveSplit.Tui.Tests;

internal static class TestData
{
    public static readonly string[] Names = ["Prologue", "Castle", "Dark World", "Final Fight"];

    /// <summary>Four segments of a minute each, with best segments of 55 seconds and three finished attempts.</summary>
    public static Run CreateRun()
    {
        var run = new Run(new StandardComparisonGeneratorsFactory()) { GameName = "Test Quest", CategoryName = "Any%", AttemptCount = 3 };
        for (int i = 0; i < Names.Length; i++)
        {
            var history = new SegmentHistory();
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                history.Add(attempt, new Time(TimeSpan.FromSeconds(attempt == 2 ? 55 : 60 + attempt)));
            }

            run.AddSegment(Names[i], new Time(TimeSpan.FromMinutes(i + 1)), new Time(TimeSpan.FromSeconds(55)), segmentHistory: history);
        }

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            DateTime start = new(2026, 1, attempt, 12, 0, 0, DateTimeKind.Utc);
            run.AttemptHistory.Add(new Attempt(attempt, new Time(TimeSpan.FromSeconds(attempt == 2 ? 240 : 250)), new AtomicDateTime(start, true), new AtomicDateTime(start.AddMinutes(5), true), null));
        }

        return run;
    }

    public static string Save(IRun run)
    {
        string path = Path.Combine(Path.GetTempPath(), $"livesplit-{Guid.NewGuid():N}.lss");
        using FileStream stream = File.Create(path);
        new XMLRunSaver().Save(run, stream);
        return path;
    }
}
