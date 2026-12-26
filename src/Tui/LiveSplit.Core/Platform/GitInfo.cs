// Replaces LiveSplit.Core/Updates/GitInfo.Designer.cs, which reads files that are written during the Windows build.

namespace LiveSplit.Updates;

internal static class GitInfo
{
    // Clones without tags don't know their version.
    public static string version => $"{(ThisAssembly.Git.BaseTag.Length == 0 ? "0.0" : ThisAssembly.Git.BaseTag)}-{ThisAssembly.Git.Commits}-g{ThisAssembly.Git.Commit}{(ThisAssembly.Git.IsDirty ? "-dirty" : "")}";
    public static string revision => ThisAssembly.Git.Commit;
    public static string branch => ThisAssembly.Git.Branch;
}
