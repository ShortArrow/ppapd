using System.IO.Compression;
using System.Security.Cryptography;

namespace Ppapd.ZipExtraction;

/// <summary>Delivers one received ZIP into its delivery folder (docs/PRD.md, F-4).</summary>
public static class ZipDelivery
{
    /// <summary>
    /// Extracts <paramref name="zip"/> and, when a password is given, repacks it without the password under its own name
    /// (F-4.4), both in a new folder of <paramref name="work"/>; then copies the result into <paramref name="destination"/>.
    /// Each file copied there, the repacked ZIP included, takes the internet mark of <paramref name="zip"/>, or none when
    /// it has none, in place of any mark an entry wrote (F-4.9); a file that could not take it is named in the result.
    /// When the ZIP is blocked (F-4.3, F-4.6), writes only
    /// <c>&lt;ZIP name&gt;.blocked.txt</c> there (F-4.7), which takes no mark.
    /// The work folder is deleted in every case.
    /// </summary>
    /// <param name="zip">The ZIP in the download folder.</param>
    /// <param name="destination">An existing folder to deliver into.</param>
    /// <param name="password">The password of an encrypted ZIP; <c>null</c> for an unencrypted one.</param>
    /// <param name="work">Where the ZIP is extracted and repacked before delivery.</param>
    /// <param name="applyMark">Gives a written file the mark of the ZIP, as <see cref="ZoneMark.Apply"/> does, which it is by default.</param>
    /// <returns>Why the ZIP was blocked, if it was, and the files written and found already there.</returns>
    /// <exception cref="Exception">
    /// Extraction or repacking failed, for instance on a wrong password or corrupt data. Nothing of the ZIP is
    /// left in <paramref name="destination"/>, and what was there before is kept (F-4.8).
    /// </exception>
    /// <exception cref="DeliveryCopyException">
    /// The ZIP opened but copying into <paramref name="destination"/> failed; what was copied has been removed (F-4.8).
    /// </exception>
    /// <exception cref="BlockedNoticeException">The ZIP was blocked and its notice could not be written.</exception>
    public static ZipDeliveryResult Deliver(FileInfo zip, DirectoryInfo destination, string? password, WorkFolders work, Func<FileInfo, byte[]?, bool>? applyMark = null)
    {
        applyMark ??= ZoneMark.Apply;
        using var folder = work.Create();
        if (Prepare(zip, folder, password) is { } block)
        {
            try
            {
                BlockedNotice.Write(destination, zip.Name, block.Reason);
            }
            catch (Exception e)
            {
                throw new BlockedNoticeException(block.Reason, block.EntryName, e);
            }
            return new ZipDeliveryResult(block.Reason, [zip.Name + ".blocked.txt"], [], [], block.EntryName);
        }
        List<CopyOutcome> outcomes;
        try
        {
            outcomes = CopyInto([(folder.Directory, NumberedCopy.SameContentAs), (folder.Repacked, repacked => existing => SameRepack(repacked, existing))], destination);
        }
        catch (Exception e)
        {
            throw new DeliveryCopyException(e);
        }
        var copied = outcomes.Where(outcome => outcome.Copied).Select(outcome => outcome.File).ToList();
        var mark = ZoneMark.Of(zip);
        return new ZipDeliveryResult(
            null,
            copied.Select(file => RelativeName(file, destination)).ToList(),
            outcomes.Where(outcome => !outcome.Copied).Select(outcome => RelativeName(outcome.File, destination)).ToList(),
            copied.Where(file => !applyMark(file, mark)).Select(file => RelativeName(file, destination)).ToList());
    }

    private static string RelativeName(FileInfo file, DirectoryInfo destination) =>
        Path.GetRelativePath(destination.FullName, file.FullName).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Extracts and, given a password, repacks <paramref name="zip"/> into <paramref name="folder"/>.</summary>
    /// <returns>Why the ZIP was blocked, or <c>null</c> when <paramref name="folder"/> holds what to deliver.</returns>
    private static (BlockReason Reason, string? EntryName)? Prepare(FileInfo zip, WorkFolder folder, string? password)
    {
        using (var source = zip.OpenRead())
        {
            try
            {
                ZipExtractor.Extract(source, folder.Directory, password);
            }
            catch (ZipSlipException e)
            {
                return (BlockReason.ZipSlip, e.EntryName);
            }
            catch (ZipTooLargeException)
            {
                return (BlockReason.TooLarge, null);
            }
        }
        if (password is not null)
        {
            using var output = new FileStream(Path.Combine(folder.Repacked.FullName, zip.Name), FileMode.CreateNew);
            using var source = zip.OpenRead();
            ZipRepacker.Repack(source, password, output);
        }
        return null;
    }

    /// <summary>
    /// Copies every file of each of <paramref name="folders"/>, in order, to the same place under <paramref name="destination"/>,
    /// numbering a name already taken there and skipping a file found there already by its folder's sameness test (F-6.3).
    /// Copying, unlike moving, lets each file take the permissions of <paramref name="destination"/> in place of the work folder's.
    /// </summary>
    /// <returns>Where each file was copied, or the same file found in its place.</returns>
    /// <exception cref="Exception">A copy failed; what this call made under <paramref name="destination"/> has been removed.</exception>
    private static List<CopyOutcome> CopyInto(IEnumerable<(DirectoryInfo Folder, Func<FileInfo, Func<FileInfo, bool>> SameAs)> folders, DirectoryInfo destination)
    {
        var copied = new List<FileSystemInfo>();
        var outcomes = new List<CopyOutcome>();
        try
        {
            foreach (var (folder, sameAs) in folders)
            {
                foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    var target = new FileInfo(Path.Combine(destination.FullName, Path.GetRelativePath(folder.FullName, file.FullName)));
                    ZipExtractor.CreateMissingFolders(target.Directory!, copied);
                    var outcome = NumberedCopy.To(file, target, sameAs(file));
                    if (outcome.Copied)
                    {
                        copied.Add(outcome.File);
                    }
                    outcomes.Add(outcome);
                }
            }
            return outcomes;
        }
        catch
        {
            ZipExtractor.Remove(copied);
            throw;
        }
    }

    /// <summary>
    /// Whether <paramref name="existing"/> holds what <paramref name="repacked"/> holds: the comment F-4.4 sets and every
    /// file, by name, size and SHA-256. A repacked ZIP differs byte for byte each time it is made, and the comment alone can
    /// be copied by a ZIP from an earlier mail (F-6.3).
    /// </summary>
    /// <remarks>
    /// <paramref name="existing"/> may be any ZIP, even a decompression bomb delivered as an inner ZIP (F-4.5), so it is read
    /// no further than <paramref name="repacked"/>, which already passed the extraction limits (F-4.6): names and stated
    /// sizes are compared first, and each file is read to at most one byte past its counterpart.
    /// </remarks>
    private static bool SameRepack(FileInfo repacked, FileInfo existing)
    {
        if (CommentOf(existing) is not { Length: > 0 } comment || comment != CommentOf(repacked))
        {
            return false;
        }
        try
        {
            using var ours = ZipFile.OpenRead(repacked.FullName);
            using var theirs = ZipFile.OpenRead(existing.FullName);
            var ourFiles = FilesOf(ours);
            var theirFiles = FilesOf(theirs);
            var pairs = ourFiles.Zip(theirFiles).ToList();
            return ourFiles.Count == theirFiles.Count && pairs.All(SameNameAndStatedSize) && pairs.All(SameContent);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool SameNameAndStatedSize((ZipArchiveEntry Ours, ZipArchiveEntry Theirs) pair) =>
        pair.Ours.FullName == pair.Theirs.FullName && pair.Ours.Length == pair.Theirs.Length;

    /// <summary>Whether both entries hold the same bytes, reading theirs to at most one byte past the length of ours.</summary>
    private static bool SameContent((ZipArchiveEntry Ours, ZipArchiveEntry Theirs) pair) =>
        Sha256Within(pair.Ours, pair.Ours.Length) is { } mine
        && Sha256Within(pair.Theirs, pair.Ours.Length) is { } other
        && mine.SequenceEqual(other);

    private static List<ZipArchiveEntry> FilesOf(ZipArchive archive) =>
        archive.Entries.Where(entry => !entry.FullName.EndsWith('/')).OrderBy(entry => entry.FullName, StringComparer.Ordinal).ToList();

    /// <summary>The SHA-256 of <paramref name="entry"/>, or <c>null</c> when it holds more than <paramref name="limit"/> bytes; reads at most one byte past it.</summary>
    private static byte[]? Sha256Within(ZipArchiveEntry entry, long limit)
    {
        using var content = entry.Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = content.Read(buffer, 0, (int)Math.Min(buffer.Length, limit + 1 - total))) > 0)
        {
            total += read;
            if (total > limit)
            {
                return null;
            }
            hash.AppendData(buffer, 0, read);
        }
        return hash.GetHashAndReset();
    }
    private static string? CommentOf(FileInfo zip)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zip.FullName);
            return archive.Comment;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}

/// <summary>What <see cref="ZipDelivery.Deliver"/> did, names relative to the delivery folder with <c>/</c> between folders.</summary>
/// <param name="Blocked">Why the ZIP was blocked, or <c>null</c> when it was delivered.</param>
/// <param name="Written">The files written, the notice alone when blocked.</param>
/// <param name="Found">The files not written because the same content was already there under these names (F-6.3).</param>
/// <param name="Unmarked">The files of <paramref name="Written"/> that could not take the mark of the ZIP (F-4.9).</param>
/// <param name="BlockedEntry">The name of the entry a <see cref="BlockReason.ZipSlip"/> ZIP was blocked for, as the sender wrote it: for the error log only (F-4.3).</param>
public sealed record ZipDeliveryResult(
    BlockReason? Blocked, IReadOnlyList<string> Written, IReadOnlyList<string> Found, IReadOnlyList<string> Unmarked, string? BlockedEntry = null);

/// <summary>A ZIP was blocked but the notice that tells the user so (docs/PRD.md, F-4.7) could not be written; told apart from a wrong password.</summary>
/// <param name="reason">Why the ZIP was blocked.</param>
/// <param name="entryName">As <see cref="ZipDeliveryResult.BlockedEntry"/>.</param>
/// <param name="inner">Why the notice could not be written.</param>
public sealed class BlockedNoticeException(BlockReason reason, string? entryName, Exception inner) : IOException("The notice of a blocked ZIP could not be written.", inner)
{
    /// <summary>Why the ZIP was blocked.</summary>
    public BlockReason Reason { get; } = reason;

    /// <summary>As <see cref="ZipDeliveryResult.BlockedEntry"/>.</summary>
    public string? EntryName { get; } = entryName;
}

/// <summary>A ZIP that opened could not be copied into its delivery folder; told apart from a wrong password (docs/PRD.md, F-3.5).</summary>
public sealed class DeliveryCopyException(Exception inner) : IOException("Copying into the delivery folder failed.", inner);
