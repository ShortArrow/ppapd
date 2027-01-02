using System.IO.Pipes;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Ppapd.ZipExtraction;

namespace Ppapd.Daemon.Tests;

public sealed class DaemonHostTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 12, 12, 0, 0, TimeSpan.FromHours(9));
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("ppapd-test-");
    private readonly DirectoryInfo workRoot = new(Path.Combine(Path.GetTempPath(), $"ppapd-test-{Guid.NewGuid():N}"));
    private readonly Lock clockGate = new();
    private DateTimeOffset clock = Noon;

    private string DatabasePath => Path.Combine(home.FullName, "ppapd.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        home.Delete(recursive: true);
        if (workRoot.Exists)
        {
            workRoot.Delete(recursive: true);
        }
    }

    private DateTimeOffset Now()
    {
        lock (clockGate)
        {
            return clock;
        }
    }

    private void TimePasses(TimeSpan span)
    {
        lock (clockGate)
        {
            clock += span;
        }
    }

    private static MailKey PasswordMail => new("<pw@example.co.jp>", "c1", "s1", "d1", Noon);

    [Fact]
    public void Given_the_started_daemon_holds_waiting_password_candidates_when_more_than_24_hours_pass_without_a_message_then_its_timer_deletes_them()
    {
        using (var before = new PairingStore(DatabasePath))
        {
            before.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        }
        using var toDaemon = new AnonymousPipeServerStream(PipeDirection.Out);
        using var daemonInput = new AnonymousPipeClientStream(PipeDirection.In, toDaemon.ClientSafePipeHandle);
        using var daemonOutput = new AnonymousPipeServerStream(PipeDirection.Out);
        using var fromDaemon = new AnonymousPipeClientStream(PipeDirection.In, daemonOutput.ClientSafePipeHandle);
        var exitCode = -1;
        var daemon = new Thread(
            () => exitCode = DaemonHost.Run(
                home, new WorkFolders(workRoot), daemonInput, daemonOutput, () => throw new InvalidRulesException("No rules in this test."),
                Now, (_, look) => WaitingRecordsExpiry.OnTimer(TimeSpan.FromMilliseconds(20), look), _ => { }, _ => { }))
        {
            IsBackground = true,
        };
        daemon.Start();
        NativeMessage.Write(toDaemon, new JsonObject { ["seq"] = 1, ["type"] = "status", ["messageIds"] = new JsonArray(PasswordMail.MessageId) });
        var whileYoung = NativeMessage.Read(fromDaemon)!;

        TimePasses(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        using var onlooker = new PairingStore(DatabasePath);
        var gone = SpinWait.SpinUntil(() => onlooker.StateOf(PasswordMail.MessageId) == DeliveryState.None, Patience);
        toDaemon.Dispose();

        Assert.Equal("waiting", (string)whileYoung["states"]![PasswordMail.MessageId]!);
        Assert.True(gone, "The candidates were still waiting.");
        Assert.True(daemon.Join(Patience), "The daemon did not stop when its input ended.");
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public void Given_password_candidates_recorded_more_than_24_hours_before_when_the_daemon_is_started_and_gets_no_message_then_they_are_gone()
    {
        using (var before = new PairingStore(DatabasePath))
        {
            before.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        }
        TimePasses(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        using var toDaemon = new AnonymousPipeServerStream(PipeDirection.Out);
        using var daemonInput = new AnonymousPipeClientStream(PipeDirection.In, toDaemon.ClientSafePipeHandle);
        var exitCode = -1;
        var daemon = new Thread(
            () => exitCode = DaemonHost.Run(
                home, new WorkFolders(workRoot), daemonInput, Stream.Null, () => throw new InvalidRulesException("No rules in this test."),
                Now, (_, _) => Stream.Null, _ => { }, _ => { }))
        {
            IsBackground = true,
        };

        daemon.Start();
        using var onlooker = new PairingStore(DatabasePath);
        var gone = SpinWait.SpinUntil(() => onlooker.StateOf(PasswordMail.MessageId) == DeliveryState.None, Patience);
        toDaemon.Dispose();

        Assert.True(gone, "The candidates were still waiting.");
        Assert.True(daemon.Join(Patience), "The daemon did not stop when its input ended.");
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public void The_timer_calls_the_action_again_and_again_until_it_is_disposed()
    {
        var called = new SemaphoreSlim(0);
        var calls = 0;

        var timer = WaitingRecordsExpiry.OnTimer(TimeSpan.FromMilliseconds(20), () =>
        {
            Interlocked.Increment(ref calls);
            called.Release();
        });
        var repeated = called.Wait(Patience) && called.Wait(Patience);
        timer.Dispose();
        Thread.Sleep(200);
        var afterDisposal = Volatile.Read(ref calls);
        Thread.Sleep(200);

        Assert.True(repeated, "The action was not called twice.");
        Assert.Equal(afterDisposal, Volatile.Read(ref calls));
    }
}
