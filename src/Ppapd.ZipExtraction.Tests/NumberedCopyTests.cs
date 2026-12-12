namespace Ppapd.ZipExtraction.Tests;

public sealed class NumberedCopyTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("ppapd-test-");
    private readonly DirectoryInfo sources = Directory.CreateTempSubdirectory("ppapd-test-");

    public void Dispose()
    {
        folder.Delete(recursive: true);
        sources.Delete(recursive: true);
    }

    [Fact]
    public void A_folder_holding_the_name_of_the_file_makes_the_copy_take_the_next_number()
    {
        var source = Source("図面", "平面図\n");
        folder.CreateSubdirectory("図面");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面")), _ => true);

        Assert.True(outcome.Copied);
        Assert.Equal(Path.Combine(folder.FullName, "図面_1"), outcome.File.FullName);
        Assert.Equal("平面図\n", File.ReadAllText(outcome.File.FullName));
    }

    private FileInfo Source(string name, string content)
    {
        var path = Path.Combine(sources.FullName, name);
        File.WriteAllText(path, content);
        return new FileInfo(path);
    }
}
