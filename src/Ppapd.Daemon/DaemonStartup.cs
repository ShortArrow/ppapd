using Ppapd.ZipExtraction;

namespace Ppapd.Daemon;

/// <summary>What the daemon does once each time the browser starts it, before reading any message.</summary>
internal static class DaemonStartup
{
    /// <summary>
    /// Removes the work folders left by daemons that stopped partway (docs/ARCHITECTURE.md, where data is kept), and the
    /// waiting records of <paramref name="store"/> whose 24 hours ran out by <paramref name="now"/> while no daemon was
    /// running (docs/PRD.md, F-3.2, F-3.6).
    /// </summary>
    public static void Run(WorkFolders work, PairingStore store, DateTimeOffset now)
    {
        work.RemoveLeftovers();
        store.Purge(now);
    }
}
