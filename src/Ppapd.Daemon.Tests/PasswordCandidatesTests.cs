namespace Ppapd.Daemon.Tests;

public sealed class PasswordCandidatesTests
{
    [Fact]
    public void Candidates_past_the_limit_are_counted_after_repeats_are_dropped()
    {
        var candidates = Enumerable.Range(1, 12).Select(n => $"pw{n}").Prepend("pw1");

        var (tried, leftOut) = PasswordCandidates.Limit(candidates);

        Assert.Equal(Enumerable.Range(1, PasswordCandidates.MaxTried).Select(n => $"pw{n}"), tried);
        Assert.Equal(2, leftOut);
    }

    [Fact]
    public void Fewer_candidates_than_the_limit_are_all_tried_and_none_left_out()
    {
        var (tried, leftOut) = PasswordCandidates.Limit(["pw1", "pw2", "pw1"]);

        Assert.Equal(["pw1", "pw2"], tried);
        Assert.Equal(0, leftOut);
    }
}
