using System.Security.Cryptography;

namespace Ppapd.Daemon.Tests;

public sealed class StopOnFailureTests
{
    [Fact]
    public void The_daemon_finishing_gives_its_own_exit_code_and_logs_nothing()
    {
        var log = new List<string>();

        var exitCode = StopOnFailure.Run(() => 0, log.Add);

        Assert.Equal(0, exitCode);
        Assert.Empty(log);
    }

    [Fact]
    public void An_exception_escaping_the_daemon_is_logged_by_its_type_alone_and_stops_it_with_a_failure_code()
    {
        var log = new List<string>();

        var exitCode = StopOnFailure.Run(() => throw new CryptographicException("subject: quarterly report"), log.Add);

        Assert.Equal(StopOnFailure.ExitCode, exitCode);
        Assert.NotEqual(0, StopOnFailure.ExitCode);
        var line = Assert.Single(log);
        Assert.Contains(nameof(CryptographicException), line);
        Assert.DoesNotContain("quarterly report", line);
    }

    [Fact]
    public void The_failure_code_is_apart_from_the_code_a_refused_caller_gets()
    {
        const int refusedCaller = 1;

        Assert.NotEqual(refusedCaller, StopOnFailure.ExitCode);
    }

    [Fact]
    public void A_log_that_cannot_be_written_still_stops_the_daemon_with_the_failure_code()
    {
        var exitCode = StopOnFailure.Run(
            () => throw new IOException("ppapd.log is locked"),
            _ => throw new IOException("ppapd.log is locked"));

        Assert.Equal(StopOnFailure.ExitCode, exitCode);
    }
}
