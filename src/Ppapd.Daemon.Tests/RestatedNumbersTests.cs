namespace Ppapd.Daemon.Tests;

/// <summary>
/// Holds the numbers README.md, docs/ROADMAP.md and docs/USER-ACTIONS.md restate from docs/PRD.md to the values the daemon uses.
/// </summary>
public class RestatedNumbersTests
{
    private static readonly string ConversationOrSender = Hours(PairingWindow.SameConversationOrSender);
    private static readonly string Organization = Hours(PairingWindow.SameOrganization);
    private static readonly string Kept = Hours(PairingWindow.KeepWaiting);

    [Fact]
    public void The_readme_states_how_long_a_waiting_password_is_kept()
    {
        Assert.Contains($"パスワードを記録してから {Kept} 時間（既定値）たっても", Document("README.md"));
    }

    [Fact]
    public void The_roadmap_states_the_pairing_ranges_and_how_long_a_waiting_record_is_kept()
    {
        Assert.Contains(
            $"それぞれ {ConversationOrSender} 時間以内、組織が同じ場合は {Organization} 時間以内）と、F-3.2 と F-3.6 の記録を消すまでの時間（{Kept} 時間）を、",
            Document("docs", "ROADMAP.md"));
    }

    [Fact]
    public void The_table_of_user_actions_states_the_pairing_ranges()
    {
        Assert.Contains($"受信日時が {ConversationOrSender} 時間より離れている |", ActionRow("C9"));
        Assert.Contains($"受信日時の差は {ConversationOrSender} 時間以内で、", ActionRow("C10"));
        Assert.Contains($"受信日時の差は {Organization} 時間以内である |", ActionRow("C11"));
    }

    [Fact]
    public void The_table_of_user_actions_states_how_long_a_waiting_record_is_kept()
    {
        Assert.Contains($"| デーモンが記録してから {Kept} 時間たつ |", ActionRow("J1"));
        Assert.Contains($"| デーモンが記録してから {Kept} 時間たつ |", ActionRow("J2"));
        Assert.Contains($"ブラウザを閉じ、{Kept} 時間より長く開かない | デーモンが記録してから {Kept} 時間たったら", ActionRow("J3"));
        Assert.Contains($"| 待機の記録が {Kept} 時間で消えた |", ActionRow("J4"));
        Assert.Contains($"ペアにしないので、ZIP は待機中のままになり、{Kept} 時間たつと記録が消える |", ActionRow("C12"));
        Assert.Contains($"あとから届いた ZIP は待機中のままになり、{Kept} 時間たつと記録が消える |", ActionRow("C13"));
        Assert.Contains($"記録し直した時点から {Kept} 時間を数え直す |", ActionRow("C20"));
    }

    [Fact]
    public void The_table_of_user_actions_states_how_many_candidates_are_tried()
    {
        var most = PasswordCandidates.MaxTried;

        Assert.Contains($"| 候補が {most + 1} 個以上ある | パスワードのメールを開く | {most} 個までを試す |", ActionRow("C6"));
    }

    [Fact]
    public void The_table_of_user_actions_states_how_long_a_subject_regex_may_run()
    {
        var milliseconds = FormattableString.Invariant($"{DeliveryFolder.MatchTimeout.TotalMilliseconds}");

        Assert.Contains($"の照合が {milliseconds} ミリ秒を超える |", ActionRow("G4"));
    }

    private static string Hours(TimeSpan span) => FormattableString.Invariant($"{span.TotalHours}");

    private static string Document(params string[] path) =>
        File.ReadAllText(Path.Combine([RepositoryRoot.Find().FullName, .. path]));

    /// <summary>The row <paramref name="id"/> of docs/USER-ACTIONS.md.</summary>
    private static string ActionRow(string id) =>
        File.ReadLines(Path.Combine(RepositoryRoot.Find().FullName, "docs", "USER-ACTIONS.md"))
            .Single(line => line.StartsWith($"| {id} |", StringComparison.Ordinal));
}
