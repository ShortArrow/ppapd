using System.Text;

namespace Ppapd.ZipExtraction.Tests;

public sealed class BlockedNoticeTests : IDisposable
{
    private readonly DirectoryInfo destination = Directory.CreateTempSubdirectory("ppapd-test-");

    public void Dispose() => destination.Delete(recursive: true);

    [Fact]
    public void A_zip_blocked_for_zip_slip_gets_the_zip_slip_notice_beside_where_it_would_have_gone()
    {
        BlockedNotice.Write(destination, "見積書.zip", BlockReason.ZipSlip);

        Assert.Equal(
            """
            「見積書.zip」は安全のため展開も配送もしませんでした。
            この ZIP の中に、決められたフォルダーの外にファイルを書き込もうとする名前のファイルが入っていました。普通の ZIP では起きないことです。
            次のどちらかをしてください。
            ・送った人に心当たりがない場合：この ZIP を開かずに、メールごと削除してください。
            ・心当たりがある場合：送った人に連絡し、ZIP を作り直して送ってもらってください。
            このテキストファイルは、確認が済んだら削除してかまいません。

            """.ReplaceLineEndings("\r\n"),
            File.ReadAllText(Path.Combine(destination.FullName, "見積書.zip.blocked.txt")));
    }

    [Fact]
    public void A_zip_blocked_for_its_size_gets_the_size_notice()
    {
        BlockedNotice.Write(destination, "図面一式.zip", BlockReason.TooLarge);

        Assert.Equal(
            """
            「図面一式.zip」は配送しませんでした。
            この ZIP は展開すると 2 GB を超えるか、中のファイルとフォルダーが合わせて 1 万個を超えるので、保存先の空き容量を守るため途中で展開を止めました。途中まで展開したファイルは消してあります。
            次のどちらかをしてください。
            ・送った人に心当たりがない場合：この ZIP を開かずに、メールごと削除してください。
            ・必要なファイルの場合：送った人に連絡し、いくつかに分けて送り直してもらってください。
            このテキストファイルは、確認が済んだら削除してかまいません。

            """.ReplaceLineEndings("\r\n"),
            File.ReadAllText(Path.Combine(destination.FullName, "図面一式.zip.blocked.txt")));
    }

    [Fact]
    public void The_size_notice_tells_that_folders_count_toward_the_ten_thousand_as_the_limit_counts_them()
    {
        BlockedNotice.Write(destination, "図面一式.zip", BlockReason.TooLarge);

        Assert.Contains("フォルダー", File.ReadAllText(Path.Combine(destination.FullName, "図面一式.zip.blocked.txt")));
    }

    [Theory]
    [InlineData(3L * 1024 * 1024 * 1024, 20_000, "3 GB", "2 万個")]
    [InlineData(2L * 1024 * 1024 * 1024 + 512 * 1024 * 1024, 10_500, "2,560 MB", "10,500 個")]
    [InlineData(1_000_000_000L, 9_999, "1,000,000,000 バイト", "9,999 個")]
    public void Given_limits_when_a_zip_is_blocked_for_its_size_then_the_notice_names_those_limits(
        long maxTotalBytes, int maxEntries, string size, string count)
    {
        BlockedNotice.Write(destination, "図面一式.zip", BlockReason.TooLarge, new ExtractionLimits(maxTotalBytes, maxEntries));

        Assert.Contains(
            $"この ZIP は展開すると {size} を超えるか、中のファイルとフォルダーが合わせて {count}を超えるので、",
            File.ReadAllText(Path.Combine(destination.FullName, "図面一式.zip.blocked.txt")));
    }

    [Theory]
    [InlineData(BlockReason.ZipSlip, "F-4.3（Zip Slip）で配送しなかったとき:")]
    [InlineData(BlockReason.TooLarge, "F-4.6（展開の上限）で配送しなかったとき:")]
    public void Given_the_default_limits_when_a_zip_is_blocked_then_the_notice_is_the_text_the_requirements_document_shows(
        BlockReason reason, string heading)
    {
        BlockedNotice.Write(destination, "a.zip", reason);

        Assert.Equal(
            RequirementsDocument.FencedTextAfter(heading).Replace("<ZIP の名前>", "a.zip"),
            File.ReadAllText(Path.Combine(destination.FullName, "a.zip.blocked.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_requirements_document_states_the_default_limits_in_f_4_6()
    {
        var limits = ExtractionLimits.Default;

        var row = RequirementsDocument.RowOf("F-4.6");

        Assert.Contains(FormattableString.Invariant($"合計が {limits.MaxTotalBytes / (1024.0 * 1024 * 1024)} GiB を超えるか、"), row);
        Assert.Contains(FormattableString.Invariant($"エントリの数が {limits.MaxEntries:N0} を超えれば"), row);
    }

    [Fact]
    public void The_notice_is_utf8_with_a_byte_order_mark_so_any_windows_editor_reads_its_japanese()
    {
        BlockedNotice.Write(destination, "a.zip", BlockReason.ZipSlip);

        var bytes = File.ReadAllBytes(Path.Combine(destination.FullName, "a.zip.blocked.txt"));
        Assert.Equal(Encoding.UTF8.Preamble.ToArray(), bytes[..3]);
    }

    [Theory]
    [InlineData(@"..\outside.zip")]
    [InlineData("../outside.zip")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a:b.zip")]
    [InlineData("a*b.zip")]
    public void A_zip_name_that_is_not_a_plain_file_name_is_refused_and_nothing_is_written(string zipName)
    {
        var nested = destination.CreateSubdirectory("a");

        Assert.Throws<ArgumentException>(() => BlockedNotice.Write(nested, zipName, BlockReason.ZipSlip));

        Assert.Empty(destination.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_zip_name_that_is_an_absolute_path_is_refused_and_nothing_is_written()
    {
        var nested = destination.CreateSubdirectory("a");
        var absolute = Path.Combine(destination.FullName, "outside.zip");

        Assert.Throws<ArgumentException>(() => BlockedNotice.Write(nested, absolute, BlockReason.ZipSlip));

        Assert.Empty(destination.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_second_block_of_the_same_zip_name_replaces_the_earlier_notice()
    {
        BlockedNotice.Write(destination, "a.zip", BlockReason.ZipSlip);

        BlockedNotice.Write(destination, "a.zip", BlockReason.TooLarge);

        Assert.StartsWith("「a.zip」は配送しませんでした。", File.ReadAllText(Path.Combine(destination.FullName, "a.zip.blocked.txt")));
    }
}
