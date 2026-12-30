namespace Ppapd.ZipExtraction;

/// <summary>Copies a file without overwriting, numbering its name when taken (docs/PRD.md, F-6.3).</summary>
public static class NumberedCopy
{
    /// <summary>
    /// Copies <paramref name="source"/> to <paramref name="target"/>, or, when that name is taken, to the first free of
    /// <c>name_1.ext</c>, <c>name_2.ext</c>, and so on in the same folder. When a file under one of those names is the same
    /// as <paramref name="source"/> by <paramref name="isSame"/>, copies nothing: every one before the free name, and after it
    /// those numbered up to <see cref="HighestNumberComparedPastAFreeName"/> that can be read at once.
    /// </summary>
    /// <param name="isSame">Whether a file already in the folder holds what <paramref name="source"/> holds.</param>
    /// <param name="patience">How long a file another writer still holds is waited for; <see cref="PatienceWithAWriter"/> when left out.</param>
    /// <returns>The file written, or the one found the same, told apart by <see cref="CopyOutcome.Copied"/>.</returns>
    public static CopyOutcome To(FileInfo source, FileInfo target, Func<FileInfo, bool> isSame, TimeSpan? patience = null)
    {
        for (var number = 0; ; number++)
        {
            var candidate = new FileInfo(number == 0 ? target.FullName : Path.Combine(
                target.DirectoryName!,
                $"{Path.GetFileNameWithoutExtension(target.Name)}_{number}{target.Extension}"));
            if (Path.Exists(candidate.FullName))
            {
                if (candidate.Exists)
                {
                    if (!OnceWritten(candidate, patience ?? PatienceWithAWriter).Exists)
                    {
                        // Its writer removed it while it was waited for; look at this name again.
                        number--;
                    }
                    else if (isSame(candidate))
                    {
                        return new CopyOutcome(candidate, Copied: false);
                    }
                }
                continue;
            }
            if (NumberedAfter(target, number).FirstOrDefault(later => SameIfReadable(isSame, later)) is { } same)
            {
                return new CopyOutcome(same, Copied: false);
            }
            try
            {
                return new CopyOutcome(source.CopyTo(candidate.FullName, overwrite: false), Copied: true);
            }
            catch (IOException) when (Path.Exists(candidate.FullName))
            {
                // Another process took this name between the check and the copy; look at it as at any other taken name.
                number--;
            }
        }
    }

    /// <summary>The highest number a file may carry to be compared once a free name is found (F-6.3).</summary>
    public const int HighestNumberComparedPastAFreeName = 99;

    /// <summary>Whether <paramref name="file"/> is the same by <paramref name="isSame"/>; a file that cannot be read counts as different.</summary>
    private static bool SameIfReadable(Func<FileInfo, bool> isSame, FileInfo file)
    {
        try
        {
            return isSame(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The files in the folder of <paramref name="target"/> that carry its name with a number above <paramref name="number"/>,
    /// written as this class writes it and no higher than <see cref="HighestNumberComparedPastAFreeName"/>.
    /// </summary>
    private static IEnumerable<FileInfo> NumberedAfter(FileInfo target, int number)
    {
        var stem = Path.GetFileNameWithoutExtension(target.Name) + "_";
        return target.Directory!.Exists
            ? target.Directory.EnumerateFiles(stem + "*" + target.Extension)
                .Where(file => file.Extension.Equals(target.Extension, StringComparison.OrdinalIgnoreCase)
                    && file.Name.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(Path.GetFileNameWithoutExtension(file.Name)[stem.Length..], System.Globalization.NumberStyles.None, null, out var itsNumber)
                    && Path.GetFileNameWithoutExtension(file.Name)[stem.Length..] == itsNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    && itsNumber > number && itsNumber <= HighestNumberComparedPastAFreeName)
                .OrderBy(file => file.Name.Length).ThenBy(file => file.Name, StringComparer.Ordinal)
            : [];
    }

    /// <summary>How long a file another writer still holds is waited for before it is compared as it stands (F-6.3).</summary>
    public static readonly TimeSpan PatienceWithAWriter = TimeSpan.FromSeconds(30);

    /// <summary>
    /// <paramref name="file"/> as it is once no other writer holds it, waiting at most <paramref name="patience"/>:
    /// a file another daemon has just made shows no content yet, and compared at once would count as a different file (F-6.3).
    /// </summary>
    private static FileInfo OnceWritten(FileInfo file, TimeSpan patience)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using (file.OpenRead())
                {
                }
                break;
            }
            catch (IOException e) when (e.HResult == sharingViolation && waited.Elapsed < patience)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(100));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                break;
            }
        }
        file.Refresh();
        return file;
    }

    /// <summary>Whether <paramref name="file"/> and <paramref name="other"/> hold the same bytes, by their SHA-256 (F-6.3).</summary>
    public static bool SameContent(FileInfo file, FileInfo other) => SameContentAs(file)(other);

    /// <summary>Tells whether a file holds the same bytes as <paramref name="file"/>, reading <paramref name="file"/> at most once however many it is asked about.</summary>
    public static Func<FileInfo, bool> SameContentAs(FileInfo file)
    {
        var itsHash = new Lazy<byte[]>(() => Sha256Of(file));
        return other => file.Length == other.Length && itsHash.Value.SequenceEqual(Sha256Of(other));
    }

    /// <summary>The SHA-256 of what <paramref name="file"/> holds.</summary>
    public static byte[] Sha256Of(FileInfo file)
    {
        using var stream = file.OpenRead();
        return System.Security.Cryptography.SHA256.HashData(stream);
    }
}
/// <summary>Where <see cref="NumberedCopy.To"/> left the file: copied there, or found already there with the same content.</summary>
public sealed record CopyOutcome(FileInfo File, bool Copied);
