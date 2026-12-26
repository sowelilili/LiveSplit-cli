using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Ui;
using LiveSplit.Web.Share;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Screens;

public static class ShareScreen
{
    public static void Open(App app, Session session)
    {
        LiveSplitState state = session.State;
        bool finished = state.CurrentPhase is TimerPhase.NotRunning or TimerPhase.Ended;
        bool hasPb = state.Run[^1].PersonalBestSplitTime[state.CurrentTimingMethod] != null;
        MenuWindow.Show(app, "Share",
        [
            new("Speedrun.com…", () => SubmitToSpeedrunCom(app, session), Enabled: finished && hasPb),
            new("X (Twitter)…", () => Compose(app, session, Twitter.Instance)),
            new("Bluesky…", () => Compose(app, session, Bluesky.Instance)),
            new("Twitch title…", () => Compose(app, session, Twitch.Instance)),
            new("Imgur…", () => Submit(app, session, Imgur.Instance, "")),
            MenuItem.Separator,
            new("Screenshot…", () => Submit(app, session, Screenshot.Instance, "")),
            new("Excel…", () => Submit(app, session, Excel.Instance, ""))
        ], new System.Drawing.Point(8, 3));
    }

    // The same placeholders and defaults as ShareRunDialog.cs.
    private static string Fill(LiveSplitState state, string text)
    {
        IRun run = state.Run;
        TimingMethod method = state.CurrentTimingMethod;
        var formatter = new RegularTimeFormatter(TimeAccuracy.Seconds);
        ISegment last = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused && state.CurrentSplitIndex > 0 ? run[state.CurrentSplitIndex - 1] : null;
        string stream = text.Contains("$stream") && (Twitch.Instance.IsLoggedIn || Twitch.Instance.VerifyLogin(true)) ? $"https://twitch.tv/{Twitch.Instance.ChannelName}" : "";
        return text
            .Replace("$game", run.GameName)
            .Replace("$category", run.GetExtendedCategoryName())
            .Replace("$title", run.GetExtendedName())
            .Replace("$pb", formatter.Format(run[^1].PersonalBestSplitTime[method]))
            .Replace("$splitname", last?.Name ?? "")
            .Replace("$splittime", last == null ? "-" : formatter.Format(last.SplitTime[method]))
            .Replace("$delta", last == null ? "-" : new DeltaTimeFormatter().Format(last.SplitTime[method] - last.PersonalBestSplitTime[method]))
            .Replace("$stream", stream);
    }

    private static void Compose(App app, Session session, IRunUploadPlatform platform)
    {
        LiveSplitState state = session.State;
        bool running = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused;
        ShareSettings saved = ShareSettings.Default;
        (Func<string> get, Action<string> set) = platform switch
        {
            Twitter => running ? (() => saved.TwitterFormatRunning, (Action<string>)(v => saved.TwitterFormatRunning = v)) : (() => saved.TwitterFormat, v => saved.TwitterFormat = v),
            Bluesky => running ? (() => saved.BlueskyFormatRunning, v => saved.BlueskyFormatRunning = v) : (() => saved.BlueskyFormat, v => saved.BlueskyFormat = v),
            _ => ((Func<string>)(() => saved.TwitchFormat), (Action<string>)(v => saved.TwitchFormat = v))
        };
        string text = get() is { Length: > 0 } last ? last : platform is Twitch ? "$title Speedrun" : running ? "I'm $delta in $title." : "I got a $pb in $title.";

        FormWindow form = app.ShowModal(new FormWindow($"Share on {platform.PlatformName}", () =>
        [
            .. platform.Description.Split('\n').Select(x => new Info { Label = x.Trim() }),
            new Info { Label = "" },
            new TextField { Label = "Text", Help = "$game $category $title $pb $splitname $splittime $delta $stream are filled in.", Get = () => text, Set = v => text = v },
            new Info { Label = "Preview", Value = () => Fill(state, text.Replace("$stream", "(stream)")) },
            new Info { Label = "" },
            new ActionField { Label = "Share", Run = f => f.Accept() }
        ]));
        if (form.Accepted)
        {
            set(text);
            saved.Save();
            Submit(app, session, platform, text);
        }
    }

    private static void Submit(App app, Session session, IRunUploadPlatform platform, string text)
    {
        platform.Settings = session.Settings;
        System.Drawing.Image screenshot = session.TakeScreenshot();
        try
        {
            bool shared = app.Wait($"Sharing to {platform.PlatformName}…", () =>
            {
                if (!platform.VerifyLogin())
                {
                    throw new InvalidOperationException("Your login information seems to be incorrect.");
                }

                return platform.SubmitRun(session.State.Run, () => screenshot, session.State.CurrentTimingMethod, Fill(session.State, text));
            });
            if (shared)
            {
                app.Toast(platform is Screenshot or Excel ? "The file was saved." : $"Your run was successfully shared to {platform.PlatformName}.", Theme.Good);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Options.Log.Error(ex);
            app.Error($"The run could not be shared.\n\n{ex.Message}");
        }
    }

    public static void SubmitToSpeedrunCom(App app, Session session)
    {
        IRun run = session.State.Run;
        string reason = null;
        bool valid;
        try
        {
            valid = app.Wait("Checking the run…", () => SpeedrunCom.ValidateRun(run, out reason));
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!valid)
        {
            app.Error(reason);
            return;
        }

        string comment = "", video = "", withoutLoads = "";
        DateTime date = SpeedrunCom.FindPersonalBestAttemptDate(run) ?? DateTime.UtcNow;
        bool loads = run.Metadata.Game.Ruleset.TimingMethods.Contains(SpeedrunComSharp.TimingMethod.RealTimeWithoutLoads);
        FormWindow form = app.ShowModal(new FormWindow("Submit to Speedrun.com", () =>
        {
            var fields = new List<Field>
            {
                new Info { Label = "Game", Value = () => run.Metadata.Game.Name },
                new Info { Label = "Category", Value = () => run.GetExtendedCategoryName(true, true) },
                new Info { Label = "Time", Value = () => new RegularTimeFormatter(TimeAccuracy.Milliseconds).Format(run[^1].PersonalBestSplitTime.RealTime) },
                new Info { Label = "" },
                new TextField { Label = "Date", Help = "Year-Month-Day", Get = () => date.ToString("yyyy-MM-dd"), Set = v => { if (DateTime.TryParse(v, out DateTime d)) { date = d; } } },
                new TextField { Label = "Video", Get = () => video, Set = v => video = v, Placeholder = run.Metadata.Game.Ruleset.RequiresVideo ? "required" : "—" },
                new TextField { Label = "Comment", Get = () => comment, Set = v => comment = v }
            };
            if (loads)
            {
                fields.Add(new TextField { Label = "Time without loads", Get = () => withoutLoads, Set = v => withoutLoads = v });
            }

            fields.Add(new Info { Label = "" });
            fields.Add(new ActionField { Label = "Submit", Run = f => f.Accept() });
            return fields;
        }));
        if (!form.Accepted)
        {
            return;
        }

        try
        {
            Uri uri = video.Length > 0 ? new Uri(video) : null;
            TimeSpan? time = withoutLoads.Length > 0 ? TimeSpanParser.Parse(withoutLoads) : null;
            if (app.Wait("Submitting…", () => SpeedrunCom.SubmitRun(run, out reason, comment, uri, date, time)))
            {
                run.HasChanged = true;
                app.Toast("Your run was submitted to speedrun.com.", Theme.Good);
            }
            else
            {
                app.Error(reason);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            app.Error(ex.Message);
        }
    }
}

/// <summary>Asks for the API key the first time something is submitted.</summary>
public sealed class SpeedrunComLogin(App app) : ISpeedrunComAuthenticator
{
    public string GetAccessToken()
    {
        string key = null;
        app.Send(() =>
        {
            app.OpenUrl("https://www.speedrun.com/settings/api");
            key = app.Prompt("Speedrun.com", "Your API key, which you find in the settings of your account:", "", true);
        });
        return key?.Trim();
    }
}
