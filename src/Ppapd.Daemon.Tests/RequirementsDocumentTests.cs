namespace Ppapd.Daemon.Tests;

/// <summary>Holds the numbers docs/PRD.md states for pairing and for rules to the values the daemon uses.</summary>
public class RequirementsDocumentTests
{
    private static readonly string[] Lines = File.ReadAllLines(Path.Combine(RepositoryRoot.Find().FullName, "docs", "PRD.md"));

    [Fact]
    public void The_requirements_document_states_how_recent_a_pair_must_be_in_f_3_1()
    {
        var conversationOrSender = Hours(PairingWindow.SameConversationOrSender);
        var organization = Hours(PairingWindow.SameOrganization);

        var row = RowOf("F-3.1");

        Assert.Contains($"(1) と (2) では {conversationOrSender} 時間以内、(3) では {organization} 時間以内である", row);
    }

    [Fact]
    public void The_requirements_document_states_how_long_a_file_another_writer_holds_is_waited_for_in_f_6_3()
    {
        var seconds = FormattableString.Invariant($"{Ppapd.ZipExtraction.NumberedCopy.PatienceWithAWriter.TotalSeconds}");

        var row = RowOf("F-6.3");

        Assert.Contains($"読めるようになるまで最大 {seconds} 秒（既定値）待ってから中身を比べる。", row);
    }

    [Fact]
    public void The_requirements_document_states_up_to_which_number_files_past_a_free_name_are_compared_in_f_6_3()
    {
        var highest = FormattableString.Invariant($"{Ppapd.ZipExtraction.NumberedCopy.HighestNumberComparedPastAFreeName}");

        var row = RowOf("F-6.3");

        Assert.Contains($"番号が {highest} 以下のものだけを比べる。", row);
    }

    [Theory]
    [InlineData("F-3.2")]
    [InlineData("F-3.6")]
    public void The_requirements_document_states_how_long_a_waiting_record_is_kept(string requirement)
    {
        var kept = Hours(PairingWindow.KeepWaiting);

        var row = RowOf(requirement);

        Assert.Contains($"デーモンが記録してから {kept} 時間（既定値）たった", row);
    }

    [Fact]
    public void The_requirements_document_states_how_many_candidates_are_tried_and_kept_in_f_3_5()
    {
        var most = PasswordCandidates.MaxTried;

        var row = RowOf("F-3.5");

        Assert.Contains($"ZIP 1 つにつき候補を {most} 個まで試す。", row);
        Assert.Contains($"受け取った順に試す。{most + 1} 個目からは試さず、", row);
        Assert.Contains($"1 通のメールにつき {most} 個までとする。", row);
    }

    [Fact]
    public void The_requirements_document_states_how_long_a_subject_regex_may_run()
    {
        var milliseconds = FormattableString.Invariant($"{DeliveryFolder.MatchTimeout.TotalMilliseconds}");

        Assert.Contains(Lines, line => line.Contains($"照合に規則 1 つあたり {milliseconds} ミリ秒の時間制限を付ける。", StringComparison.Ordinal));
    }

    private static string Hours(TimeSpan span) => FormattableString.Invariant($"{span.TotalHours}");

    /// <summary>The table row of requirement <paramref name="id"/>.</summary>
    private static string RowOf(string id) => Lines.Single(line => line.StartsWith($"| {id} |", StringComparison.Ordinal));
}
