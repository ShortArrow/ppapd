namespace Ppapd.ZipExtraction.Tests;

/// <summary>Reads docs/PRD.md of the repository the tests were built from.</summary>
internal static class RequirementsDocument
{
    private static readonly string[] Lines = File.ReadAllLines(Find());

    /// <summary>The text of the first <c>```text</c> block after the line <paramref name="heading"/>, each line ended by a line feed.</summary>
    public static string FencedTextAfter(string heading)
    {
        var start = Array.IndexOf(Lines, "```text", Array.IndexOf(Lines, heading)) + 1;
        var end = Array.IndexOf(Lines, "```", start);
        return string.Concat(Lines[start..end].Select(line => line + "\n"));
    }

    /// <summary>The table row of requirement <paramref name="id"/>.</summary>
    public static string RowOf(string id) => Lines.Single(line => line.StartsWith($"| {id} |", StringComparison.Ordinal));

    private static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "docs", "PRD.md");
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new FileNotFoundException("docs/PRD.md was not found above the test binaries.");
    }
}
