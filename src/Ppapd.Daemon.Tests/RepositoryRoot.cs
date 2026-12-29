namespace Ppapd.Daemon.Tests;

/// <summary>The repository the tests were built from.</summary>
internal static class RepositoryRoot
{
    /// <summary>The nearest folder above the test binaries that holds <c>docs/USER-ACTIONS.md</c>.</summary>
    public static DirectoryInfo Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "docs", "USER-ACTIONS.md")))
            {
                return folder;
            }
        }
        throw new FileNotFoundException("docs/USER-ACTIONS.md was not found above the test binaries.");
    }
}
