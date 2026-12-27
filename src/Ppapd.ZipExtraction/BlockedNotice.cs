namespace Ppapd.ZipExtraction;

/// <summary>Why a ZIP was not delivered (docs/PRD.md, F-4.7).</summary>
public enum BlockReason
{
    /// <summary>An entry name points outside the delivery folder (F-4.3).</summary>
    ZipSlip,

    /// <summary>The ZIP exceeds the extraction limits (F-4.6).</summary>
    TooLarge,
}

/// <summary>The text file that tells the user a ZIP was not delivered (docs/PRD.md, F-4.7).</summary>
public static class BlockedNotice
{
    /// <summary>
    /// Writes <c>&lt;zipName&gt;.blocked.txt</c> into <paramref name="destination"/>, holding the text F-4.7 sets for
    /// <paramref name="reason"/>, in UTF-8 with a byte order mark and CRLF line ends. A notice already there under
    /// that name is replaced.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="zipName"/> is not a plain file name: it is empty, <c>.</c> or <c>..</c>, holds a folder or a drive,
    /// or holds a character Windows does not allow in file names. Nothing has been written.
    /// </exception>
    public static void Write(DirectoryInfo destination, string zipName, BlockReason reason) =>
        Write(destination, zipName, reason, ExtractionLimits.Default);

    /// <summary>
    /// As <see cref="Write(DirectoryInfo, string, BlockReason)"/>, the notice for <see cref="BlockReason.TooLarge"/>
    /// naming <paramref name="limits"/> as the limits the ZIP exceeded.
    /// </summary>
    internal static void Write(DirectoryInfo destination, string zipName, BlockReason reason, ExtractionLimits limits)
    {
        if (!IsPlainFileName(zipName))
        {
            throw new ArgumentException("The ZIP name must be a file name without a folder.", nameof(zipName));
        }
        File.WriteAllText(
            Path.Combine(destination.FullName, zipName + ".blocked.txt"),
            TextFor(reason, limits).Replace("<ZIP の名前>", zipName).ReplaceLineEndings("\r\n"),
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    /// <summary>The ZIP name comes from the sender of the mail, so it must not be able to steer the notice elsewhere.</summary>
    private static bool IsPlainFileName(string name) =>
        name is not ("" or "." or "..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.Contains('/')
        && !name.Contains('\\');

    private static string TextFor(BlockReason reason, ExtractionLimits limits) => reason switch
    {
        BlockReason.ZipSlip => """
            「<ZIP の名前>」は安全のため展開も配送もしませんでした。
            この ZIP の中に、決められたフォルダーの外にファイルを書き込もうとする名前のファイルが入っていました。普通の ZIP では起きないことです。
            次のどちらかをしてください。
            ・送った人に心当たりがない場合：この ZIP を開かずに、メールごと削除してください。
            ・心当たりがある場合：送った人に連絡し、ZIP を作り直して送ってもらってください。
            このテキストファイルは、確認が済んだら削除してかまいません。

            """,
        BlockReason.TooLarge => $"""
            「<ZIP の名前>」は配送しませんでした。
            この ZIP は展開すると {Size(limits.MaxTotalBytes)} を超えるか、中のファイルとフォルダーが合わせて {Count(limits.MaxEntries)}を超えるので、保存先の空き容量を守るため途中で展開を止めました。途中まで展開したファイルは消してあります。
            次のどちらかをしてください。
            ・送った人に心当たりがない場合：この ZIP を開かずに、メールごと削除してください。
            ・必要なファイルの場合：送った人に連絡し、いくつかに分けて送り直してもらってください。
            このテキストファイルは、確認が済んだら削除してかまいません。

            """,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    /// <summary>
    /// <paramref name="bytes"/> in the largest unit that states it exactly. The notice writes GB and MB for
    /// 1024³ and 1024² bytes, the units Windows shows file sizes in.
    /// </summary>
    private static string Size(long bytes) => bytes switch
    {
        _ when bytes % (1024 * 1024 * 1024) == 0 => $"{Number(bytes / (1024 * 1024 * 1024))} GB",
        _ when bytes % (1024 * 1024) == 0 => $"{Number(bytes / (1024 * 1024))} MB",
        _ => $"{Number(bytes)} バイト",
    };

    /// <summary><paramref name="entries"/> in 万 when that states it exactly, with the space the notice puts before its counter.</summary>
    private static string Count(int entries) =>
        entries % 10_000 == 0 ? $"{Number(entries / 10_000)} 万個" : $"{Number(entries)} 個";

    private static string Number(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
