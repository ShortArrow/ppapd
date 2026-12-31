using Microsoft.Data.Sqlite;

namespace Ppapd.Daemon.Tests;

public sealed class WaitingRecordsExpiryTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 12, 12, 0, 0, TimeSpan.FromHours(9));

    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("ppapd-test-");
    private readonly PairingStore store;
    private readonly List<string> logged = [];
    private DateTimeOffset clock = Noon;
    private Action<string> log;
    private Action intervalPasses = () => { };
    private TimeSpan? interval;
    private bool scheduleStopped;

    public WaitingRecordsExpiryTests()
    {
        store = new PairingStore(Path.Combine(home.FullName, "ppapd.db"));
        log = logged.Add;
    }

    public void Dispose()
    {
        store.Dispose();
        SqliteConnection.ClearAllPools();
        home.Delete(recursive: true);
    }

    private static MailKey PasswordMail => new("<pw@example.co.jp>", "c1", "s1", "d1", Noon);

    private WaitingRecordsExpiry StartedDaemon() => new(store, () => clock, line => log(line), (every, action) =>
    {
        interval = every;
        intervalPasses = action;
        return new Stopped(() => scheduleStopped = true);
    });

    [Fact]
    public void Given_password_candidates_recorded_more_than_24_hours_before_when_the_daemon_starts_then_they_are_gone_before_any_message()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        clock = Noon.AddHours(24).AddMinutes(1);

        using var daemon = StartedDaemon();

        Assert.Equal(DeliveryState.None, store.StateOf(PasswordMail.MessageId));
    }

    [Fact]
    public void Given_password_candidates_recorded_24_hours_before_when_the_daemon_starts_then_they_still_wait()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        clock = Noon.AddHours(24);

        using var daemon = StartedDaemon();

        Assert.Equal(DeliveryState.Waiting, store.StateOf(PasswordMail.MessageId));
    }

    [Fact]
    public void Given_password_candidates_wait_and_no_message_arrives_when_more_than_24_hours_pass_then_they_are_gone()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        using var daemon = StartedDaemon();

        clock = Noon.AddHours(24).AddMinutes(1);
        intervalPasses();

        Assert.Equal(DeliveryState.None, store.StateOf(PasswordMail.MessageId));
    }

    [Fact]
    public void Given_password_candidates_wait_and_no_message_arrives_when_24_hours_pass_then_they_still_wait()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        using var daemon = StartedDaemon();

        clock = Noon.AddHours(24);
        intervalPasses();

        Assert.Equal(DeliveryState.Waiting, store.StateOf(PasswordMail.MessageId));
    }

    [Fact]
    public void The_waiting_records_are_looked_at_every_minute()
    {
        using var daemon = StartedDaemon();

        Assert.Equal(TimeSpan.FromMinutes(1), interval);
    }

    [Fact]
    public void Given_a_message_is_being_answered_when_the_interval_passes_on_the_timer_thread_then_the_records_are_left_to_the_answer()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        using var daemon = StartedDaemon();
        clock = Noon.AddHours(24).AddMinutes(1);

        Exception? thrownOnTheTimerThread = null;
        var duringTheAnswer = daemon.Alone(() =>
        {
            var timerThread = new Thread(() => thrownOnTheTimerThread = Record.Exception(intervalPasses)) { IsBackground = true };
            timerThread.Start();
            Assert.True(timerThread.Join(TimeSpan.FromSeconds(10)), "The look waited for the answer to end.");
            return store.StateOf(PasswordMail.MessageId);
        });

        Assert.Null(thrownOnTheTimerThread);
        Assert.Equal(DeliveryState.Waiting, duringTheAnswer);
    }

    [Fact]
    public void Given_the_records_cannot_be_deleted_when_the_interval_passes_then_the_daemon_goes_on_and_logs_only_the_exception_type()
    {
        using var daemon = StartedDaemon();
        store.Dispose();

        intervalPasses();

        Assert.Matches(@"^Waiting records were not deleted: \w+Exception$", Assert.Single(logged));
    }

    [Fact]
    public void Given_neither_the_records_can_be_deleted_nor_the_log_written_when_the_interval_passes_then_the_daemon_goes_on()
    {
        using var daemon = StartedDaemon();
        store.Dispose();
        log = _ => throw new IOException("The log is in use.");

        intervalPasses();
    }

    [Fact]
    public void Given_the_daemon_stopped_when_the_interval_passes_then_the_records_are_left_alone()
    {
        store.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        StartedDaemon().Dispose();

        clock = Noon.AddHours(24).AddMinutes(1);
        intervalPasses();

        Assert.True(scheduleStopped);
        Assert.Equal(DeliveryState.Waiting, store.StateOf(PasswordMail.MessageId));
    }

    private sealed class Stopped(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }
}
