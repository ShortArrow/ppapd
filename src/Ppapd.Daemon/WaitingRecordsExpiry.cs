namespace Ppapd.Daemon;

/// <summary>
/// Deletes the waiting records whose 24 hours ran out while no daemon was running, once when the daemon starts, and those
/// whose 24 hours run out while it runs and no message arrives (docs/PRD.md, F-3.2, F-3.6). The store has one connection,
/// so a message is answered through <see cref="Alone{T}"/> and never beside a deletion.
/// </summary>
internal sealed class WaitingRecordsExpiry : IDisposable
{
    /// <summary>
    /// How often the records are looked at while the daemon runs. A look that falls while a message is being answered is
    /// skipped, so a record may outlive its 24 hours by this long and by the time that answer takes.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly Lock gate = new();
    private readonly PairingStore store;
    private readonly Func<DateTimeOffset> now;
    private readonly Action<string> log;
    private readonly IDisposable schedule;
    private bool stopped;

    /// <param name="store">The waiting records.</param>
    /// <param name="now">The clock the records age by.</param>
    /// <param name="log">Records a failed deletion by its exception type alone (S-4).</param>
    /// <param name="every">Calls an action again and again at an interval until disposed; <see cref="OnTimer"/> in the daemon.</param>
    public WaitingRecordsExpiry(PairingStore store, Func<DateTimeOffset> now, Action<string> log, Func<TimeSpan, Action, IDisposable> every)
    {
        this.store = store;
        this.now = now;
        this.log = log;
        DeleteExpired();
        schedule = every(Interval, DeleteExpired);
    }

    /// <summary>Calls <paramref name="action"/> every <paramref name="interval"/> on a timer thread.</summary>
    public static IDisposable OnTimer(TimeSpan interval, Action action) => new Timer(_ => action(), null, interval, interval);

    /// <summary>Runs <paramref name="work"/> while no deletion runs.</summary>
    public T Alone<T>(Func<T> work)
    {
        lock (gate)
        {
            return work();
        }
    }

    /// <summary>Stops the deletions; one that is running finishes first.</summary>
    public void Dispose()
    {
        schedule.Dispose();
        lock (gate)
        {
            stopped = true;
        }
    }

    /// <summary>
    /// Skipped while a message is being answered: answering deletes the expired records itself, before anything else. Nothing
    /// is thrown, since on the timer thread nothing would catch it and the daemon would stop; an unwritable log is dropped,
    /// as <see cref="StopOnFailure"/> drops one.
    /// </summary>
    private void DeleteExpired()
    {
        if (!gate.TryEnter())
        {
            return;
        }
        try
        {
            if (!stopped)
            {
                store.Purge(now());
            }
        }
        catch (Exception e)
        {
            try
            {
                log($"Waiting records were not deleted: {e.GetType().Name}");
            }
            catch (Exception)
            {
            }
        }
        finally
        {
            gate.Exit();
        }
    }
}
