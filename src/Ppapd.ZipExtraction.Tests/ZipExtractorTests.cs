using System.Text;

namespace Ppapd.ZipExtraction.Tests;

public sealed class ZipExtractorTests : IDisposable
{
    private readonly DirectoryInfo destination = Directory.CreateTempSubdirectory("ppapd-test-");

    public void Dispose() => destination.Delete(recursive: true);

    [Fact]
    public void Extracting_an_unencrypted_utf8_zip_writes_every_file_under_its_folder()
    {
        using var zip = File.OpenRead(SampleFixtures.Path("plain-utf8.zip"));

        ZipExtractor.Extract(zip, destination);

        Assert.Equal(SampleFixtures.ExpectedFiles(), WrittenFiles());
    }

    [Fact]
    public void Extracting_a_zip_without_the_utf8_flag_reads_its_names_as_cp932()
    {
        using var zip = File.OpenRead(SampleFixtures.Path("plain-cp932.zip"));

        ZipExtractor.Extract(zip, destination);

        Assert.Equal(SampleFixtures.ExpectedFiles(), WrittenFiles());
    }

    [Fact]
    public void Extracting_a_zipcrypto_zip_with_its_password_writes_every_file_under_its_folder()
    {
        using var zip = File.OpenRead(SampleFixtures.Path("ppap-zipcrypto-utf8.zip"));

        ZipExtractor.Extract(zip, destination, SampleFixtures.Password);

        Assert.Equal(SampleFixtures.ExpectedFiles(), WrittenFiles());
    }

    [Fact]
    public void Extracting_an_aes256_zip_with_its_password_writes_every_file_under_its_folder()
    {
        using var zip = File.OpenRead(SampleFixtures.Path("ppap-aes256-utf8.zip"));

        ZipExtractor.Extract(zip, destination, SampleFixtures.Password);

        Assert.Equal(SampleFixtures.ExpectedFiles(), WrittenFiles());
    }

    [Theory]
    [InlineData("ppap-zipcrypto-cp932.zip")]
    [InlineData("ppap-aes256-cp932.zip")]
    public void Extracting_an_encrypted_zip_without_the_utf8_flag_reads_its_names_as_cp932(string sample)
    {
        using var zip = File.OpenRead(SampleFixtures.Path(sample));

        ZipExtractor.Extract(zip, destination, SampleFixtures.Password);

        Assert.Equal(SampleFixtures.ExpectedFiles(), WrittenFiles());
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData(@"..\outside.txt")]
    [InlineData(@"C:\outside.txt")]
    [InlineData("/outside.txt")]
    public void Extracting_a_zip_with_an_entry_climbing_out_of_the_destination_writes_nothing(string escapingName)
    {
        var nestedDestination = destination.CreateSubdirectory("a").CreateSubdirectory("b");
        using var zip = ZipWith("readme.txt", escapingName);

        Assert.Throws<ZipSlipException>(() => ZipExtractor.Extract(zip, nestedDestination));

        Assert.Empty(WrittenFiles());
    }

    [Fact]
    public void Extracting_a_zip_with_an_entry_holding_a_part_of_two_periods_writes_nothing_even_when_it_would_stay_inside()
    {
        using var zip = ZipWith("readme.txt", "sub/../inside.txt");

        Assert.Throws<ZipSlipException>(() => ZipExtractor.Extract(zip, destination));

        Assert.Empty(WrittenFiles());
    }

    [Fact]
    public void Extracting_onto_a_file_already_there_fails_and_keeps_that_file()
    {
        var existing = Path.Combine(destination.FullName, "readme.txt");
        File.WriteAllText(existing, "kept\n");
        using var zip = ZipWith("readme.txt");

        Assert.Throws<IOException>(() => ZipExtractor.Extract(zip, destination));

        Assert.Equal("kept\n", File.ReadAllText(existing));
    }

    [Fact]
    public void Extracting_an_entry_under_a_part_of_two_periods_and_a_space_stays_inside_the_destination()
    {
        var nestedDestination = destination.CreateSubdirectory("a").CreateSubdirectory("b");
        using var zip = ZipWith("readme.txt", ".. /outside.txt");

        ZipExtractor.Extract(zip, nestedDestination);

        Assert.Equal(["a/b/outside.txt", "a/b/readme.txt"], WrittenFiles().Keys);
    }

    [Fact]
    public void Extracting_a_zip_that_holds_a_zip_writes_the_inner_zip_as_it_is()
    {
        var innerZip = ZipWith("readme.txt").ToArray();
        using var zip = ZipOf(new Dictionary<string, byte[]> { ["inner.zip"] = innerZip });

        ZipExtractor.Extract(zip, destination);

        Assert.Equal(new SortedDictionary<string, string> { ["inner.zip"] = SampleFixtures.Sha256(innerZip) }, WrittenFiles());
    }

    [Fact]
    public void Extracting_a_zip_with_more_than_10000_entries_leaves_nothing_in_the_destination()
    {
        using var zip = ZipWith(Enumerable.Range(0, 10_001).Select(index => $"{index}.txt").ToArray());

        Assert.Throws<ZipTooLargeException>(() => ZipExtractor.Extract(zip, destination));

        Assert.Empty(WrittenFiles());
    }

    [Fact]
    public void Extracting_a_zip_with_exactly_10000_entries_writes_every_entry()
    {
        using var zip = ZipWith(Enumerable.Range(0, 10_000).Select(index => $"{index}.txt").ToArray());

        ZipExtractor.Extract(zip, destination);

        Assert.Equal(10_000, WrittenFiles().Count);
    }

    [Fact]
    public void The_default_limits_are_2_gib_and_10000_entries()
    {
        Assert.Equal(new ExtractionLimits(2L * 1024 * 1024 * 1024, 10_000), ExtractionLimits.Default);
    }

    [Fact]
    public void Folder_entries_count_toward_the_most_entries_a_zip_may_hold()
    {
        using var zip = ZipOf(new Dictionary<string, byte[]> { ["sub/"] = [], ["sub/a.txt"] = "sample\n"u8.ToArray(), ["sub/b.txt"] = "sample\n"u8.ToArray() });
        var limits = new ExtractionLimits(MaxTotalBytes: 100, MaxEntries: 2);

        Assert.Throws<ZipTooLargeException>(() => ZipExtractor.Extract(zip, destination, null, limits));

        Assert.Empty(destination.EnumerateFileSystemInfos());
    }

    [Fact]
    public void Extracting_past_the_byte_limit_removes_what_this_zip_wrote_and_keeps_what_was_there()
    {
        File.WriteAllText(Path.Combine(destination.FullName, "existing.txt"), "kept\n");
        using var zip = ZipWith("sub/a.txt", "sub/b.txt");
        var limits = new ExtractionLimits(MaxTotalBytes: "sample\n".Length * 2 - 1, MaxEntries: 10);

        Assert.Throws<ZipTooLargeException>(() => ZipExtractor.Extract(zip, destination, null, limits));

        Assert.Equal(["existing.txt"], destination.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(info => info.Name));
    }

    [Fact]
    public void Extracting_exactly_up_to_the_byte_limit_writes_every_file()
    {
        using var zip = ZipWith("sub/a.txt", "sub/b.txt");
        var limits = new ExtractionLimits(MaxTotalBytes: "sample\n".Length * 2, MaxEntries: 10);

        ZipExtractor.Extract(zip, destination, null, limits);

        Assert.Equal(["sub/a.txt", "sub/b.txt"], WrittenFiles().Keys);
    }

    [Fact]
    public void Extracting_an_entry_whose_header_understates_its_size_still_stops_at_the_byte_limit()
    {
        var zip = ZipOf(new Dictionary<string, byte[]> { ["zeros.bin"] = new byte[1000] });
        UnderstateUncompressedSizes(zip, size: 1);
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
        {
            Assert.Equal(1, archive.GetEntry("zeros.bin")!.Length);
        }
        zip.Position = 0;
        var limits = new ExtractionLimits(MaxTotalBytes: 100, MaxEntries: 10);

        Assert.Throws<ZipTooLargeException>(() => ZipExtractor.Extract(zip, destination, null, limits));

        Assert.Empty(WrittenFiles());
    }

    [Fact]
    public void Extraction_failing_partway_removes_what_this_zip_wrote_and_keeps_what_was_there()
    {
        File.WriteAllText(Path.Combine(destination.FullName, "existing.txt"), "kept\n");
        var zip = ZipWith("sub/a.txt", "sub/b.txt");
        CorruptData(zip, "sub/b.txt");

        Assert.ThrowsAny<Exception>(() => ZipExtractor.Extract(zip, destination));

        Assert.Equal(["existing.txt"], destination.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(info => info.Name));
    }

    [Fact]
    public void Extracting_an_entry_whose_crc_does_not_match_its_data_fails_and_leaves_nothing()
    {
        var zip = ZipWith("a.txt", "b.txt");
        CorruptCrc(zip, "b.txt");

        Assert.ThrowsAny<Exception>(() => ZipExtractor.Extract(zip, destination));

        Assert.Empty(destination.EnumerateFileSystemInfos("*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Extracting_an_aes256_zip_whose_encrypted_data_was_altered_fails_and_leaves_nothing()
    {
        var zip = new MemoryStream();
        using (var sample = File.OpenRead(SampleFixtures.Path("ppap-aes256-utf8.zip")))
        {
            sample.CopyTo(zip);
        }
        AlterFirstEncryptedByte(zip, "readme.txt");

        Assert.ThrowsAny<Exception>(() => ZipExtractor.Extract(zip, destination, SampleFixtures.Password));

        Assert.Empty(destination.EnumerateFileSystemInfos("*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("ppap-zipcrypto-utf8.zip", true)]
    [InlineData("ppap-aes256-cp932.zip", true)]
    [InlineData("plain-utf8.zip", false)]
    public void Whether_a_zip_is_encrypted_is_told_without_its_password(string sample, bool encrypted)
    {
        using var zip = File.OpenRead(SampleFixtures.Path(sample));

        Assert.Equal(encrypted, ZipExtractor.IsEncrypted(zip));
    }

    [Fact]
    public void Telling_whether_a_zip_whose_header_rewinds_onto_itself_is_encrypted_fails_instead_of_running_forever()
    {
        using var zip = ZipWhoseHeaderRewindsOntoItself();

        Assert.NotNull(WithinTenSeconds(() => ZipExtractor.IsEncrypted(zip)));
    }

    [Fact]
    public void Extracting_a_zip_whose_header_rewinds_onto_itself_fails_instead_of_running_forever_and_writes_nothing()
    {
        using var zip = ZipWhoseHeaderRewindsOntoItself();

        Assert.NotNull(WithinTenSeconds(() => ZipExtractor.Extract(zip, destination)));
        Assert.Empty(WrittenFiles());
    }

    /// <summary>The exception <paramref name="action"/> throws; fails the test if it has not finished within ten seconds.</summary>
    private static Exception? WithinTenSeconds(Action action)
    {
        var run = Task.Run(() => Record.Exception(action));
        Assert.True(run.Wait(TimeSpan.FromSeconds(10)), "The call did not finish within ten seconds.");
        return run.Result;
    }

    /// <summary>
    /// A ZIP whose end-of-central-directory record points at its only local file header, which defers its compressed
    /// size to a Zip64 extra field holding minus its own length, so that seeking past the entry lands on the same header.
    /// </summary>
    private static MemoryStream ZipWhoseHeaderRewindsOntoItself()
    {
        var name = "a"u8.ToArray();
        var extra = new byte[12];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(extra, 0x0001);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), 8);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(4), -(30 + name.Length + extra.Length));

        var zip = new MemoryStream();
        using (var writer = new BinaryWriter(zip, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(0x04034b50u);
            writer.Write((ushort)20);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0x21);
            writer.Write(0u);
            writer.Write(uint.MaxValue);
            writer.Write(0u);
            writer.Write((ushort)name.Length);
            writer.Write((ushort)extra.Length);
            writer.Write(name);
            writer.Write(extra);

            writer.Write(0x06054b50u);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)1);
            writer.Write(0u);
            writer.Write(0u);
            writer.Write((ushort)0);
        }
        zip.Position = 0;
        return zip;
    }

    /// <summary>
    /// Flips one byte of <paramref name="entryName"/>'s AES-encrypted data, just after its 16-byte salt and
    /// 2-byte password verifier, so the password still passes but the content no longer matches its authentication code.
    /// </summary>
    private static void AlterFirstEncryptedByte(MemoryStream zip, string entryName)
    {
        var bytes = zip.GetBuffer().AsSpan(0, (int)zip.Length);
        var name = Encoding.UTF8.GetBytes(entryName);
        for (var offset = 0; offset + 30 <= bytes.Length; offset++)
        {
            var header = bytes[offset..];
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header) == 0x04034b50 && header[30..].StartsWith(name))
            {
                var nameLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header[26..]);
                var extraLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
                header[30 + nameLength + extraLength + 16 + 2] ^= 0xFF;
            }
        }
        zip.Position = 0;
    }

    /// <summary>Flips the CRC-32 recorded for <paramref name="entryName"/> in its local and central headers.</summary>
    private static void CorruptCrc(MemoryStream zip, string entryName)
    {
        var bytes = zip.GetBuffer().AsSpan(0, (int)zip.Length);
        var name = Encoding.UTF8.GetBytes(entryName);
        for (var offset = 0; offset + 4 <= bytes.Length; offset++)
        {
            var signature = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
            var (crcOffset, nameOffset) = signature switch { 0x04034b50 => (14, 30), 0x02014b50 => (16, 46), _ => (-1, -1) };
            if (crcOffset >= 0 && bytes[(offset + nameOffset)..].StartsWith(name))
            {
                bytes[offset + crcOffset] ^= 0xFF;
            }
        }
        zip.Position = 0;
    }

    /// <summary>
    /// Overwrites the first byte of <paramref name="entryName"/>'s compressed data with a reserved Deflate block type,
    /// so that decompressing that entry fails.
    /// </summary>
    private static void CorruptData(MemoryStream zip, string entryName)
    {
        var bytes = zip.GetBuffer().AsSpan(0, (int)zip.Length);
        var name = Encoding.UTF8.GetBytes(entryName);
        for (var offset = 0; offset + 30 <= bytes.Length; offset++)
        {
            var header = bytes[offset..];
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header) == 0x04034b50 && header[30..].StartsWith(name))
            {
                var nameLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header[26..]);
                var extraLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
                header[30 + nameLength + extraLength] = 0xFF;
            }
        }
        zip.Position = 0;
    }
    /// <summary>Rewrites the uncompressed size in every local and central header of <paramref name="zip"/> to <paramref name="size"/>.</summary>
    private static void UnderstateUncompressedSizes(MemoryStream zip, uint size)
    {
        var bytes = zip.GetBuffer().AsSpan(0, (int)zip.Length);
        for (var offset = 0; offset + 4 <= bytes.Length; offset++)
        {
            var signature = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
            var sizeOffset = signature switch { 0x04034b50 => 22, 0x02014b50 => 24, _ => -1 };
            if (sizeOffset >= 0)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes[(offset + sizeOffset)..], size);
            }
        }
        zip.Position = 0;
    }

    private static MemoryStream ZipWith(params string[] entryNames) =>
        ZipOf(entryNames.ToDictionary(name => name, _ => Encoding.UTF8.GetBytes("sample\n")));

    private static MemoryStream ZipOf(IReadOnlyDictionary<string, byte[]> entries)
    {
        var zip = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }
        zip.Position = 0;
        return zip;
    }

    private SortedDictionary<string, string> WrittenFiles() => new(
        Directory.EnumerateFiles(destination.FullName, "*", SearchOption.AllDirectories).ToDictionary(
            path => Path.GetRelativePath(destination.FullName, path).Replace('\\', '/'),
            path => SampleFixtures.Sha256(File.ReadAllBytes(path))),
        StringComparer.Ordinal);
}
