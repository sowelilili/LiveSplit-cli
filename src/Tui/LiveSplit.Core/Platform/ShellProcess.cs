// The sharing code opens web pages with Process.Start(url). On .NET Framework that asks the shell to do it, nowadays
// it tries to run a program with that name. A class in the same namespace takes precedence over System.Diagnostics.

using LiveSplit.Compat;

namespace LiveSplit.Web.Share
{
    internal static class Process { public static void Start(string url) => UiHost.Current.OpenUrl(url); }
}

namespace LiveSplit.Web.SRL.RaceViewers
{
    internal static class Process { public static void Start(string url) => UiHost.Current.OpenUrl(url); }
}
