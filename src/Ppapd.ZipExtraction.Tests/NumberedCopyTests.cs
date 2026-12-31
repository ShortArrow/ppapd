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

    [Fact]
    public void Files_of_the_same_length_are_the_same_only_when_their_bytes_are()
    {
        var file = Source("図面.txt", "平面図\n");

        Assert.True(NumberedCopy.SameContent(file, Source("同じ.txt", "平面図\n")));
        Assert.False(NumberedCopy.SameContent(file, Source("別.txt", "立面図\n")));
    }

    [Fact]
    public void Given_another_writer_has_made_the_file_and_is_still_writing_it_when_the_same_file_is_placed_then_the_folder_ends_with_one_file()
    {
        var source = Source("図面.txt", "平面図\n");
        var target = new FileInfo(Path.Combine(folder.FullName, "図面.txt"));
        using var held = new FileStream(target.FullName, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        NumberedCopy.To(source, target, existing => NumberedCopy.SameContent(source, existing), patience: null, pause: _ =>
        {
            held.Write("平面図\n"u8);
            held.Dispose();
        });

        Assert.Equal(["図面.txt"], folder.EnumerateFiles().Select(file => file.Name));
    }

    /// <summary>
    /// The test that the public method, called with no wait given, waits for a writer; it takes no pause to hand in, so the writer lets go
    /// after a fixed time far below the wait, so a slow machine makes it pass where it should fail, and never the reverse
    /// short of the whole wait running out.
    /// </summary>
    [Fact]
    public async Task Given_another_writer_finishes_the_file_a_moment_later_when_the_same_file_is_placed_with_no_wait_given_then_the_folder_ends_with_one_file()
    {
        var source = Source("図面.txt", "平面図\n");
        var target = new FileInfo(Path.Combine(folder.FullName, "図面.txt"));
        var held = new FileStream(target.FullName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var otherWriter = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300));
            held.Write("平面図\n"u8);
            held.Dispose();
        });

        NumberedCopy.To(source, target, existing => NumberedCopy.SameContent(source, existing));
        await otherWriter;

        Assert.Equal(["図面.txt"], folder.EnumerateFiles().Select(file => file.Name));
    }

    [Fact]
    public async Task Given_another_writer_holds_the_file_longer_than_the_wait_when_the_same_file_is_placed_then_it_is_compared_as_it_stands()
    {
        var source = Source("図面.txt", "平面図\n");
        var target = new FileInfo(Path.Combine(folder.FullName, "図面.txt"));
        using var held = new FileStream(target.FullName, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        var outcome = await Task.Run(() => NumberedCopy.To(
            source, target, existing => NumberedCopy.SameContent(source, existing), patience: TimeSpan.FromMilliseconds(200)))
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(outcome.Copied);
        Assert.Equal("図面_1.txt", outcome.File.Name);
    }

    [Fact]
    public void Given_another_writer_has_made_the_file_and_then_removes_it_when_the_same_file_is_placed_then_it_takes_the_name_without_a_number()
    {
        var source = Source("図面.txt", "平面図\n");
        var target = new FileInfo(Path.Combine(folder.FullName, "図面.txt"));
        using var held = new FileStream(target.FullName, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);

        var outcome = NumberedCopy.To(
            source, target, existing => NumberedCopy.SameContent(source, existing), patience: null, pause: _ => held.Dispose());

        Assert.True(outcome.Copied);
        Assert.Equal(["図面.txt"], folder.EnumerateFiles().Select(file => file.Name));
    }

    [Fact]
    public void Given_the_name_is_free_and_a_numbered_file_holds_the_same_content_when_the_file_is_placed_then_nothing_is_copied()
    {
        var source = Source("図面.txt", "平面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, "図面_1.txt"), "立面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, "図面_2.txt"), "平面図\n");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), existing => NumberedCopy.SameContent(source, existing));

        Assert.False(outcome.Copied);
        Assert.Equal("図面_2.txt", outcome.File.Name);
        Assert.Equal(["図面_1.txt", "図面_2.txt"], folder.EnumerateFiles().Select(file => file.Name).Order());
    }

    [Fact]
    public async Task Given_the_name_is_free_and_another_program_holds_a_numbered_file_of_the_same_length_when_the_file_is_placed_then_it_is_copied_without_waiting()
    {
        var source = Source("図面.txt", "平面図\n");
        File.Copy(source.FullName, Path.Combine(folder.FullName, "図面_1.txt"));
        using var held = new FileStream(Path.Combine(folder.FullName, "図面_1.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var outcome = await Task.Run(() => NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), NumberedCopy.SameContentAs(source)))
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(outcome.Copied);
        Assert.Equal("図面.txt", outcome.File.Name);
    }

    [Fact]
    public void Given_the_name_is_free_and_the_same_content_sits_past_a_missing_number_when_the_file_is_placed_then_it_is_copied()
    {
        var source = Source("図面.txt", "平面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, "図面_2.txt"), "平面図\n");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), NumberedCopy.SameContentAs(source));

        Assert.True(outcome.Copied);
        Assert.Equal("図面.txt", outcome.File.Name);
    }

    [Fact]
    public void Given_the_name_is_free_and_the_same_content_sits_just_above_the_highest_number_compared_when_the_file_is_placed_then_it_is_copied()
    {
        var source = Source("図面.txt", "平面図\n");
        NumberedUpTo(NumberedCopy.HighestNumberComparedPastAFreeName, "立面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, $"図面_{NumberedCopy.HighestNumberComparedPastAFreeName + 1}.txt"), "平面図\n");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), NumberedCopy.SameContentAs(source));

        Assert.True(outcome.Copied);
        Assert.Equal("図面.txt", outcome.File.Name);
    }

    [Fact]
    public void Given_the_name_is_free_and_the_same_content_sits_at_the_highest_number_compared_when_the_file_is_placed_then_nothing_is_copied()
    {
        var source = Source("図面.txt", "平面図\n");
        NumberedUpTo(NumberedCopy.HighestNumberComparedPastAFreeName - 1, "立面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, $"図面_{NumberedCopy.HighestNumberComparedPastAFreeName}.txt"), "平面図\n");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), NumberedCopy.SameContentAs(source));

        Assert.False(outcome.Copied);
    }

    [Fact]
    public void Given_the_name_is_taken_and_a_file_numbered_past_the_free_number_holds_the_same_content_when_the_file_is_placed_then_nothing_is_copied()
    {
        var source = Source("図面.txt", "平面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, "図面.txt"), "立面図\n");
        File.WriteAllText(Path.Combine(folder.FullName, "図面_2.txt"), "平面図\n");

        var outcome = NumberedCopy.To(source, new FileInfo(Path.Combine(folder.FullName, "図面.txt")), NumberedCopy.SameContentAs(source));

        Assert.False(outcome.Copied);
        Assert.Equal(["図面.txt", "図面_2.txt"], folder.EnumerateFiles().Select(file => file.Name).Order(StringComparer.Ordinal));
    }

    private void NumberedUpTo(int highest, string content)
    {
        foreach (var number in Enumerable.Range(1, highest))
        {
            File.WriteAllText(Path.Combine(folder.FullName, $"図面_{number}.txt"), content);
        }
    }

    private FileInfo Source(string name, string content)
    {
        var path = Path.Combine(sources.FullName, name);
        File.WriteAllText(path, content);
        return new FileInfo(path);
    }
}
