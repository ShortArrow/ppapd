namespace Ppapd.ZipExtraction;

/// <summary>
/// Thrown when a ZIP holds an entry whose name points outside the delivery folder (docs/PRD.md, F-4.3).
/// Nothing from such a ZIP has been written when this is thrown.
/// </summary>
/// <param name="entryName">The name of the first such entry, as the archive holds it; the sender chooses it.</param>
public sealed class ZipSlipException(string entryName) : Exception
{
    /// <summary>The name of the first entry that points outside. Shown to nobody but in the error log (F-4.3).</summary>
    public string EntryName { get; } = entryName;
}
