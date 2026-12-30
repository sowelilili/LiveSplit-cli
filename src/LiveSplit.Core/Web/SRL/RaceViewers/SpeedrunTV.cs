using LiveSplit.Model;
using System.Diagnostics;

namespace LiveSplit.Web.SRL.RaceViewers;

public class SpeedrunTV : IRaceViewer
{
    public void ShowRace(IRaceInfo race)
    {
        string raceId = race.Id;
        string url = string.Format("http://speedrun.tv/race:{0}", raceId);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public string Name => "Speedrun.tv";
}
