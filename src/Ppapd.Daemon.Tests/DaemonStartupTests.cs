using Microsoft.Data.Sqlite;
using Ppapd.ZipExtraction;

namespace Ppapd.Daemon.Tests;

public sealed class DaemonStartupTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 12, 12, 0, 0, TimeSpan.FromHours(9));

    private readonly DirectoryInfo workRoot = new(Path.Combine(Path.GetTempPath(), $"ppapd-test-{Guid.NewGuid():N}"));
    private readonly DirectoryInfo home = Directory.CreateTempSubdirectory("ppapd-test-");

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

    private static MailKey PasswordMail => new("<pw@example.co.jp>", "c1", "s1", "d1", Noon);

    [Fact]
    public void Starting_removes_the_work_folders_a_daemon_that_stopped_partway_left()
    {
        var left = Directory.CreateDirectory(Path.Combine(workRoot.FullName, Guid.NewGuid().ToString("N")));
        File.WriteAllText(Path.Combine(left.FullName, WorkFolders.LockFileName), "");
        File.WriteAllText(Path.Combine(left.FullName, "half-written.txt"), "partial\n");
        using var store = new PairingStore(DatabasePath);

        DaemonStartup.Run(new WorkFolders(workRoot), store, Noon);

        Assert.Empty(workRoot.EnumerateFileSystemInfos());
    }

    [Fact]
    public void Starting_keeps_the_work_folder_another_daemon_is_using()
    {
        using var inUse = new WorkFolders(workRoot).Create();
        using var store = new PairingStore(DatabasePath);

        DaemonStartup.Run(new WorkFolders(workRoot), store, Noon);

        Assert.True(inUse.Directory.Exists);
    }

    [Fact]
    public void Given_password_candidates_recorded_more_than_24_hours_before_when_the_daemon_starts_then_they_are_gone_before_any_message()
    {
        using (var stopped = new PairingStore(DatabasePath))
        {
            stopped.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        }
        using var store = new PairingStore(DatabasePath);

        DaemonStartup.Run(new WorkFolders(workRoot), store, Noon.AddHours(24).AddMinutes(1));

        Assert.Equal(DeliveryState.None, store.StateOf(PasswordMail.MessageId));
    }

    [Fact]
    public void Given_password_candidates_recorded_24_hours_before_when_the_daemon_starts_then_they_still_wait()
    {
        using (var stopped = new PairingStore(DatabasePath))
        {
            stopped.AddPasswords(PasswordMail, ["secret"], recorded: Noon);
        }
        using var store = new PairingStore(DatabasePath);

        DaemonStartup.Run(new WorkFolders(workRoot), store, Noon.AddHours(24));

        Assert.Equal(DeliveryState.Waiting, store.StateOf(PasswordMail.MessageId));
    }
}
