using LiveSplit.Model;
using System.Diagnostics;

namespace LiveSplit.Web.SRL.RaceViewers;

public class SRLRaceViewer : IRaceViewer
{
    public void ShowRace(IRaceInfo race)
    {
        string url = string.Format("http://speedrunslive.com/race/{0}", race.Id);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public string Name => "SpeedRunsLive";
}
