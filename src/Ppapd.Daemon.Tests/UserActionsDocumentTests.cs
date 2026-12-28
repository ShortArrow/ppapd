using System.Text.RegularExpressions;

namespace Ppapd.Daemon.Tests;

/// <summary>
/// Holds docs/USER-ACTIONS.md to the tests of the repository it was built from: the test names its rows give,
/// the mark of a test that is not on the branch yet, and the rows that must name a test.
/// Whether a named test asserts what its row expects is not checked here.
/// </summary>
public class UserActionsDocumentTests
{
    private const string NotOnTheBranchYet = "※";

    /// <summary>What 今の動き starts with in a row that may name no test: judged by reading, known to differ, not checked, not built.</summary>
    private static readonly string[] VerdictsNeedingNoTest = ["合う（読んだだけ）", "違う", "未確認", "未実装"];

    private static readonly DirectoryInfo Repository = FindRepository();
    private static readonly IReadOnlyList<Row> Rows = ReadRows();
    private static readonly IReadOnlySet<string> Tests = ReadTestNames();

    [Fact]
    public void The_rows_of_every_table_with_a_test_column_are_read()
    {
        var lines = File.ReadAllLines(DocumentPath());
        var numbered = lines.Count(line => Regex.IsMatch(line, @"^\| [A-Z]\d+ \|") && line.Split('|').Length == 9);

        Assert.NotEmpty(Rows);
        Assert.Equal(numbered, Rows.Count);
    }

    [Fact]
    public void Every_test_a_row_names_without_the_mark_exists()
    {
        var missing = Rows.SelectMany(row => row.Named.Where(name => !Tests.Contains(name)).Select(name => $"{row.Id}: {name}"));

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_test_a_row_marks_as_not_on_the_branch_yet_is_absent()
    {
        var present = Rows.SelectMany(row => row.Awaited.Where(Tests.Contains).Select(name => $"{row.Id}: {name}"));

        Assert.Empty(present);
    }

    [Fact]
    public void Every_row_names_a_test_that_exists_unless_its_verdict_is_one_that_needs_none()
    {
        var bare = Rows
            .Where(row => !VerdictsNeedingNoTest.Any(verdict => row.Today.StartsWith(verdict, StringComparison.Ordinal)))
            .Where(row => row.Named.Count == 0)
            .Select(row => row.Id);

        Assert.Empty(bare);
    }

    private sealed record Row(string Id, IReadOnlyList<string> Named, IReadOnlyList<string> Awaited, string Today);

    private static string DocumentPath() => Path.Combine(Repository.FullName, "docs", "USER-ACTIONS.md");

    private static List<Row> ReadRows()
    {
        var rows = new List<Row>();
        int? tests = null;
        int? today = null;
        foreach (var line in File.ReadAllLines(DocumentPath()))
        {
            if (!line.StartsWith('|'))
            {
                tests = today = null;
                continue;
            }
            var cells = line.Split('|').Select(cell => cell.Trim()).ToArray();
            if (Array.IndexOf(cells, "テスト") is > 0 and var column && Array.IndexOf(cells, "今の動き") > 0)
            {
                tests = column;
                today = Array.IndexOf(cells, "今の動き");
                continue;
            }
            if (tests is null || today is null || cells[1].StartsWith("---", StringComparison.Ordinal))
            {
                continue;
            }
            var names = Regex.Matches(cells[tests.Value], @"`([^`]+)`( ?" + NotOnTheBranchYet + ")?");
            rows.Add(new Row(
                cells[1],
                [.. names.Where(name => !name.Groups[2].Success).Select(name => name.Groups[1].Value)],
                [.. names.Where(name => name.Groups[2].Success).Select(name => name.Groups[1].Value)],
                cells[today.Value]));
        }
        return rows;
    }

    /// <summary>The methods of the test projects that carry <c>[Fact]</c> or <c>[Theory]</c> among the attribute lines right above them.</summary>
    private static HashSet<string> ReadTestNames()
    {
        var method = new Regex(@"^\s*public\s+(?:async\s+)?[\w<>]+\s+(\w+)\s*\(");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in new DirectoryInfo(Path.Combine(Repository.FullName, "src")).EnumerateDirectories("*.Tests"))
        {
            foreach (var file in project.EnumerateFiles("*.cs"))
            {
                var lines = File.ReadAllLines(file.FullName);
                for (var index = 0; index < lines.Length; index++)
                {
                    if (method.Match(lines[index]) is { Success: true } declared && IsTest(lines, index))
                    {
                        names.Add(declared.Groups[1].Value);
                    }
                }
            }
        }
        return names;
    }

    private static bool IsTest(string[] lines, int declaration)
    {
        for (var index = declaration - 1; index >= 0 && lines[index].TrimStart().StartsWith('['); index--)
        {
            var attribute = lines[index].TrimStart();
            if (attribute.StartsWith("[Fact", StringComparison.Ordinal) || attribute.StartsWith("[Theory", StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static DirectoryInfo FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "docs", "USER-ACTIONS.md")))
            {
                return folder;
            }
        }
        throw new FileNotFoundException("docs/USER-ACTIONS.md was not found above the test binaries.");
    }
}
