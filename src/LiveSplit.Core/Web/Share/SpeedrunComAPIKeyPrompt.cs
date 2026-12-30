using LiveSplit.UI;
using System.Diagnostics;

namespace LiveSplit.Web.Share;

public class SpeedrunComApiKeyPrompt : ISpeedrunComAuthenticator
{
    public string GetAccessToken()
    {
        Process.Start(new ProcessStartInfo("https://www.speedrun.com/settings/api") { UseShellExecute = true });

        string accessToken = null;
        InputBox.Show("Speedrun.com Authentication", "Enter your Speedrun.com API Key:", ref accessToken);
        return accessToken;
    }
}
