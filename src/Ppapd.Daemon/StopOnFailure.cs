namespace Ppapd.Daemon;

/// <summary>The last guard around the daemon, so that it never stops without saying why in its log.</summary>
internal static class StopOnFailure
{
    /// <summary>The exit code of a daemon stopped by an exception; apart from 1, which <see cref="CallerCheck"/> refusing gives.</summary>
    public const int ExitCode = 2;

    /// <summary>
    /// The exit code <paramref name="daemon"/> returns, or <see cref="ExitCode"/> once an exception escapes it. That exception
    /// is logged by its type alone, as <see cref="MessageHandler.Handle"/> logs one, since its message may quote the input.
    /// An exception from <paramref name="log"/> itself is dropped and <see cref="ExitCode"/> is still returned: with the log
    /// unwritable, the exit code is the only reason left that the daemon stopped, and nothing outside this guard would catch it.
    /// </summary>
    public static int Run(Func<int> daemon, Action<string> log)
    {
        try
        {
            return daemon();
        }
        catch (Exception e)
        {
            TryLog(log, $"Stopped: {e.GetType().Name}");
            return ExitCode;
        }
    }

    private static void TryLog(Action<string> log, string line)
    {
        try
        {
            log(line);
        }
        catch (Exception)
        {
        }
    }
}
