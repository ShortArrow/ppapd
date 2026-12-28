namespace Ppapd.ZipExtraction.Tests;

public sealed class ByteBudgetTests
{
    [Fact]
    public void A_write_past_the_budget_is_refused_before_any_of_it_reaches_the_stream_behind()
    {
        using var behind = new MemoryStream();
        using var guarded = new ByteBudget(maxTotalBytes: 3).Guard(behind);
        guarded.Write([1, 2]);

        Assert.Throws<ZipTooLargeException>(() => guarded.Write([3, 4]));

        Assert.Equal([1, 2], behind.ToArray());
    }
}
