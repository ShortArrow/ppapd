using Ppapd.ZipExtraction;

namespace Ppapd.Daemon;

/// <summary>The daemon from its start to the end of its input, apart from where its folder, streams, clock and timer come from.</summary>
internal static class DaemonHost
{
    /// <summary>
    /// Opens the database and the key under <paramref name="home"/>, making them when missing, and answers the messages on
    /// <paramref name="input"/> until it ends. Waiting records past their 24 hours are deleted at the start and, through
    /// <paramref name="every"/>, while the messages are awaited (docs/PRD.md, F-3.2, F-3.6).
    /// </summary>
    /// <returns>The exit code, 0.</returns>
    public static int Run(
        DirectoryInfo home,
        WorkFolders work,
        Stream input,
        Stream output,
        Func<Settings> settings,
        Func<DateTimeOffset> now,
        Func<TimeSpan, Action, IDisposable> every,
        Action<DirectoryInfo> reveal,
        Action<string> log)
    {
        DaemonStartup.Run(work);
        var database = Path.Combine(home.FullName, "ppapd.db");
        using var ledger = new DeliveryLedger(database);
        using var store = new PairingStore(database);
        var hashes = SenderHashes.LoadOrCreate(Path.Combine(home.FullName, "hmac.key"));
        var handler = new MessageHandler(settings, ledger, store, hashes, work, now, reveal, log);
        using var expiry = new WaitingRecordsExpiry(store, now, log, every);
        MessageLoop.Run(input, output, request => expiry.Alone(() => handler.Handle(request)), log);
        return 0;
    }
}
