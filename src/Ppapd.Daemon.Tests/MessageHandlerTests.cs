using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Ppapd.ZipExtraction;

namespace Ppapd.Daemon.Tests;

public sealed class MessageHandlerTests : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("ppapd-test-");
    private readonly DirectoryInfo downloads;
    private readonly DirectoryInfo projects;
    private readonly DeliveryLedger ledger;
    private readonly PairingStore store;
    private readonly SenderHashes hashes;
    private readonly List<DirectoryInfo> revealed = [];
    private DateTimeOffset now = Received.AddHours(1);
    private readonly List<string> log = [];
    private Func<Settings> settings;
    private readonly List<IDisposable> ofAnotherPc = [];

    public MessageHandlerTests()
    {
        downloads = temp.CreateSubdirectory("downloads");
        projects = temp.CreateSubdirectory("projects");
        ledger = new DeliveryLedger(Path.Combine(temp.FullName, "ppapd.db"));
        store = new PairingStore(Path.Combine(temp.FullName, "ppapd.db"));
        hashes = SenderHashes.LoadOrCreate(Path.Combine(temp.FullName, "hmac.key"));
        var rules = new DeliveryRules(
            projects.FullName,
            "_Unsorted",
            [new SenderAlias("example.co.jp", null, "ExampleCorp")],
            [new ProjectRule("{Capture:1}", "example.co.jp", "【(P-\\d{5})】")]);
        settings = () => new Settings(rules, downloads);
    }

    private static readonly DateTimeOffset Received = new(new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Local));

    private MessageHandler Handler => new(
        settings, ledger, store, hashes, new WorkFolders(temp.CreateSubdirectory("work")), () => now, revealed.Add, log.Add);

    private DirectoryInfo DeliveryFolder => new(Path.Combine(projects.FullName, "P-12345", "ExampleCorp", "20261112"));

    public void Dispose()
    {
        ledger.Dispose();
        store.Dispose();
        ofAnotherPc.ForEach(held => held.Dispose());
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        temp.Delete(recursive: true);
    }

    [Fact]
    public void A_reply_carries_the_seq_of_its_request()
    {
        var reply = Handler.Handle(new JsonObject { ["type"] = "status", ["seq"] = 42, ["messageIds"] = new JsonArray() });

        Assert.Equal(42, (int)reply["seq"]!);
        Assert.True((bool)reply["ok"]!);
    }

    [Theory]
    [InlineData("【P-12345】図面送付", true)]
    [InlineData("ご挨拶", false)]
    public void Match_tells_whether_a_project_rule_matches_the_mail(string subject, bool matches)
    {
        var reply = Handler.Handle(Request("match", ("mail", Mail(subject: subject))));

        Assert.True((bool)reply["ok"]!);
        Assert.Equal(matches, (bool)reply["matches"]!);
    }

    [Fact]
    public void Downloading_a_file_delivers_it_to_the_folder_its_mail_decides_and_records_it()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal("pdf\n", File.ReadAllText(Path.Combine(DeliveryFolder.FullName, "図面.pdf")));
        Assert.Equal(["図面.pdf"], ledger.DeliveriesOf("<m1@example.co.jp>").Single().FileNames);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Downloading_the_same_file_of_the_same_mail_again_delivers_nothing_more()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(["図面.pdf"], DeliveryFolder.EnumerateFiles().Select(file => file.Name));
        Assert.Single(ledger.DeliveriesOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void Downloading_the_same_file_of_the_same_mail_again_after_the_user_removed_it_delivers_nothing()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        File.Delete(Path.Combine(DeliveryFolder.FullName, "図面.pdf"));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Empty(DeliveredFiles());
        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Single(ledger.DeliveriesOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void Downloading_an_unencrypted_zip_delivers_what_it_holds()
    {
        var path = SaveZip("図面一式.zip", "図面/A-001.txt");

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "図面", "A-001.txt")));
        Assert.Equal(["図面/A-001.txt"], ledger.DeliveriesOf("<m1@example.co.jp>").Single().FileNames);
    }

    [Fact]
    public void Downloading_the_same_zip_of_the_same_mail_again_delivers_nothing_more()
    {
        var path = SaveZip("図面一式.zip", "図面/A-001.txt");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Single(ledger.DeliveriesOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void A_zip_whose_files_cannot_take_the_internet_mark_is_still_delivered_and_the_failure_is_logged()
    {
        var path = SaveZip("図面一式.zip", "図面/A-001.txt");
        var handler = new MessageHandler(
            settings, ledger, store, hashes, new WorkFolders(temp.CreateSubdirectory("work")), () => now, revealed.Add, log.Add,
            applyMark: (_, _) => false);

        var reply = handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "図面", "A-001.txt")));
        Assert.Contains(log, line => line.Contains("internet mark"));
    }

    [Fact]
    public void An_encrypted_zip_whose_files_cannot_take_the_internet_mark_is_still_delivered_and_the_failure_is_logged()
    {
        var handler = new MessageHandler(
            settings, ledger, store, hashes, new WorkFolders(temp.CreateSubdirectory("work")), () => now, revealed.Add, log.Add,
            applyMark: (_, _) => false);
        handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Contains(log, line => line.Contains("internet mark"));
    }

    [Fact]
    public void A_file_another_mail_already_delivered_with_the_same_content_is_not_copied_again()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var reply = Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(["図面.pdf"], DeliveryFolder.EnumerateFiles().Select(file => file.Name));
    }

    [Fact]
    public void Given_the_user_deleted_the_database_after_a_delivery_when_the_same_file_of_the_same_mail_arrives_then_the_folder_gains_nothing_and_the_mail_is_delivered()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        var startedAgain = StartedAgainWithoutItsDatabase();
        var remembered = startedAgain.Handle(Request("status", ("messageIds", new JsonArray("<m1@example.co.jp>"))));
        Assert.Equal("none", (string)remembered["states"]!["<m1@example.co.jp>"]!);

        var reply = startedAgain.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal(["図面.pdf"], DeliveredFiles());
        Assert.Equal("delivered", (string)reply["state"]!);
    }

    [Fact]
    public void Given_only_a_numbered_file_holds_the_same_content_when_another_mail_brings_the_file_then_the_folder_gains_nothing_and_the_mail_is_delivered()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        File.Move(Path.Combine(DeliveryFolder.FullName, "図面.pdf"), Path.Combine(DeliveryFolder.FullName, "図面_1.pdf"));

        var reply = Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", path)));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(["図面_1.pdf"], DeliveryFolder.EnumerateFiles().Select(file => file.Name));
    }

    [Fact]
    public void Files_of_a_zip_found_already_in_the_folder_are_recorded_for_the_mail_all_the_same()
    {
        var path = SaveZip("図面一式.zip", "図面/A-001.txt");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", path)));

        Assert.Equal(["図面/A-001.txt"], ledger.DeliveriesOf("<m2@example.co.jp>").Single().FileNames);
        Assert.Equal(["A-001.txt"], DeliveryFolder.EnumerateFiles("*", SearchOption.AllDirectories).Select(file => file.Name));
    }

    [Fact]
    public void Given_another_pc_delivered_a_file_to_a_shared_folder_when_this_pc_gets_the_same_file_of_the_same_mail_then_the_folder_gains_nothing()
    {
        var path = SaveDownload("図面.pdf", "pdf\n");
        AnotherPc().Handle(Request("download", ("mail", Mail()), ("path", path)));

        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal(["図面.pdf"], DeliveredFiles());
    }

    [Fact]
    public void Given_another_pc_delivered_a_zip_to_a_shared_folder_when_this_pc_gets_the_same_zip_of_the_same_mail_then_the_folder_gains_nothing()
    {
        var path = SaveZip("図面一式.zip", "図面/A-001.txt");
        AnotherPc().Handle(Request("download", ("mail", Mail()), ("path", path)));

        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal(["図面/A-001.txt"], DeliveredFiles());
    }

    [Fact]
    public void Given_another_pc_delivered_an_encrypted_zip_to_a_shared_folder_when_this_pc_opens_the_same_two_mails_then_the_folder_gains_nothing()
    {
        var path = SaveEncryptedZip();
        var anotherPc = AnotherPc();
        anotherPc.Handle(Request("download", ("mail", Mail()), ("path", path)));
        anotherPc.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void Downloading_a_zip_that_climbs_out_is_blocked_with_its_notice_and_the_mail_shows_blocked()
    {
        var path = SaveZip("見積書.zip", "../outside.txt");

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("blocked", (string)reply["state"]!);
        Assert.Equal(["見積書.zip.blocked.txt"], DeliveryFolder.EnumerateFiles().Select(file => file.Name));
        Assert.Equal(DeliveryState.Blocked, ledger.StateOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void A_zip_blocked_for_zip_slip_is_logged_with_its_path_and_the_name_of_the_entry()
    {
        var path = SaveZip("見積書.zip", "readme.txt", "../外.txt");

        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var line = Assert.Single(log);
        Assert.Contains(path, line);
        Assert.Contains("../外.txt", line);
    }

    [Fact]
    public void An_encrypted_zip_blocked_for_zip_slip_is_logged_with_its_path_and_the_name_of_the_entry()
    {
        var path = SaveEncryptedZip();
        var renamed = Encoding.Latin1.GetString(File.ReadAllBytes(path)).Replace("readme.txt", "../adm.txt");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(renamed));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("blocked", (string)reply["state"]!);
        var line = Assert.Single(log);
        Assert.Contains(path, line);
        Assert.Contains("../adm.txt", line);
    }

    [Fact]
    public void Given_an_entry_name_holding_line_breaks_when_its_zip_is_blocked_then_the_log_gains_one_line()
    {
        var path = SaveZip("見積書.zip", "../a\r\n2027-01-01T00:00:00 forged\u2028line\u0085end.txt");

        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var line = Assert.Single(log);
        Assert.Contains("forged", line);
        Assert.DoesNotContain(line, c => char.IsControl(c) || c is '\u2028' or '\u2029');
    }

    [Fact]
    public void A_zip_blocked_for_its_size_is_logged_with_its_path()
    {
        var path = SaveZip("一式.zip", [.. Enumerable.Range(0, 10_001).Select(i => $"{i}.txt")]);

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("blocked", (string)reply["state"]!);
        Assert.Contains(path, Assert.Single(log));
    }

    [Fact]
    public void Given_the_log_cannot_be_written_when_a_zip_is_blocked_then_the_block_is_recorded_and_the_next_file_is_delivered()
    {
        var unlogged = HandlerWhoseLogCannotBeWritten();

        var blocked = unlogged.Handle(Request("download", ("mail", Mail()), ("path", SaveZip("見積書.zip", "../outside.txt"))));
        var next = unlogged.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", SaveDownload("図面.pdf", "pdf\n"))));

        Assert.Equal("blocked", (string)blocked["state"]!);
        Assert.Equal(DeliveryState.Blocked, ledger.StateOf("<m1@example.co.jp>"));
        Assert.Equal("delivered", (string)next["state"]!);
    }

    [Fact]
    public void Given_the_log_cannot_be_written_when_a_request_fails_then_it_is_answered_with_an_error()
    {
        settings = () => throw new InvalidRulesException("unreadable");

        var reply = HandlerWhoseLogCannotBeWritten().Handle(Request("match", ("mail", Mail())));

        Assert.False((bool)reply["ok"]!);
    }

    private MessageHandler HandlerWhoseLogCannotBeWritten() => new(
        settings, ledger, store, hashes, new WorkFolders(temp.CreateSubdirectory("work")), () => now, revealed.Add,
        _ => throw new IOException("held by another program"));

    [Fact]
    public void A_download_outside_the_download_folder_is_refused_and_nothing_is_delivered()
    {
        var outside = Path.Combine(temp.FullName, "secret.txt");
        File.WriteAllText(outside, "secret\n");

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", outside)));

        Assert.False((bool)reply["ok"]!);
        Assert.False(DeliveryFolder.Exists);
    }

    [Fact]
    public void An_encrypted_zip_without_its_password_waits_and_nothing_is_delivered_yet()
    {
        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Equal(DeliveryState.Waiting, store.StateOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void An_encrypted_zip_whose_extension_is_in_capitals_waits_like_any_other()
    {
        var path = Path.Combine(downloads.FullName, "見積書.ZIP");
        File.Copy(SaveEncryptedZip(), path);

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
    }

    [Fact]
    public void Status_gives_the_state_of_each_mail()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveDownload("図面.pdf", "pdf\n"))));

        var reply = Handler.Handle(Request("status", ("messageIds", new JsonArray("<m1@example.co.jp>", "<other@example.co.jp>"))));

        Assert.Equal("delivered", (string)reply["states"]!["<m1@example.co.jp>"]!);
        Assert.Equal("none", (string)reply["states"]!["<other@example.co.jp>"]!);
    }

    [Fact]
    public void Reveal_opens_the_delivery_folder_the_ledger_recorded_for_the_mail()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveDownload("図面.pdf", "pdf\n"))));

        var reply = Handler.Handle(Request("reveal", ("messageId", "<m1@example.co.jp>")));

        Assert.True((bool)reply["ok"]!);
        Assert.Equal([DeliveryFolder.FullName], revealed.Select(folder => folder.FullName));
    }

    [Fact]
    public void Reveal_of_a_mail_never_delivered_opens_nothing()
    {
        var reply = Handler.Handle(Request("reveal", ("messageId", "<none@example.co.jp>")));

        Assert.False((bool)reply["ok"]!);
        Assert.Empty(revealed);
    }

    [Fact]
    public void Reveal_of_a_delivery_folder_the_user_has_since_removed_opens_nothing()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveDownload("図面.pdf", "pdf\n"))));
        DeliveryFolder.Delete(recursive: true);

        var reply = Handler.Handle(Request("reveal", ("messageId", "<m1@example.co.jp>")));

        Assert.False((bool)reply["ok"]!);
        Assert.Empty(revealed);
    }

    [Fact]
    public void A_type_the_daemon_does_not_know_is_answered_with_an_error()
    {
        var reply = Handler.Handle(Request("unknown", ("mail", Mail())));

        Assert.False((bool)reply["ok"]!);
        Assert.NotNull((string?)reply["error"]);
    }

    [Fact]
    public void A_request_missing_a_field_is_answered_with_an_error()
    {
        var reply = Handler.Handle(Request("download", ("mail", Mail())));

        Assert.False((bool)reply["ok"]!);
    }

    [Fact]
    public void A_mail_whose_received_time_cannot_be_read_is_answered_with_an_error_and_logged_without_the_text_it_carried()
    {
        var mail = Mail();
        mail["received"] = "taro@example.co.jp wrote this";

        var reply = Handler.Handle(Request("download", ("mail", mail), ("path", SaveDownload("図面.pdf", "pdf\n"))));

        Assert.False((bool)reply["ok"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Contains(log, line => line.Contains(nameof(FormatException)));
        Assert.DoesNotContain(log, line => line.Contains("taro@example.co.jp"));
    }

    [Fact]
    public void A_password_mail_whose_passwords_hold_something_other_than_text_is_answered_with_an_error_and_pairs_with_nothing()
    {
        var mail = PasswordMail(passwords: ["Sample-Pass-2026"]);
        mail["passwords"] = new JsonArray("Sample-Pass-2026", 2026);

        var refused = Handler.Handle(mail);
        var reply = Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(2))), ("path", SaveEncryptedZip())));

        Assert.False((bool)refused["ok"]!);
        Assert.Equal("waiting", (string)reply["state"]!);
    }

    [Fact]
    public void When_rules_yaml_cannot_be_read_a_message_that_needs_it_is_answered_with_an_error_and_logged()
    {
        settings = () => throw new InvalidRulesException("rules.yaml needs projects_root.");

        var reply = Handler.Handle(Request("match", ("mail", Mail())));

        Assert.False((bool)reply["ok"]!);
        Assert.Contains(log, line => line.Contains("projects_root"));
    }

    [Fact]
    public void A_subject_rule_that_ran_out_of_time_is_logged_without_the_subject_or_the_sender()
    {
        var rules = settings().Rules with { Projects = [new ProjectRule("Runaway", null, "^(a+)+$")] };
        settings = () => new Settings(rules, downloads);
        var subject = new string('a', 40) + "!";

        Handler.Handle(Request("download", ("mail", Mail(subject: subject)), ("path", SaveDownload("図面.pdf", "pdf\n"))));

        Assert.Contains(log, line => line.Contains("^(a+)+$"));
        Assert.DoesNotContain(log, line => line.Contains(subject) || line.Contains("taro@example.co.jp"));
    }

    [Fact]
    public void A_zip_failing_partway_leaves_no_folder_behind_and_is_answered_with_an_error()
    {
        var path = Path.Combine(downloads.FullName, "壊れた.zip");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var stream = archive.CreateEntry("図面/A-001.txt", CompressionLevel.NoCompression).Open();
            stream.Write("sample\n"u8);
        }
        var bytes = File.ReadAllBytes(path);
        var content = bytes.AsSpan().IndexOf("sample\n"u8);
        bytes[content] ^= 0xFF;
        File.WriteAllBytes(path, bytes);

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.False((bool)reply["ok"]!);
        Assert.Empty(projects.EnumerateFileSystemInfos());
        Assert.Equal(DeliveryState.None, ledger.StateOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void A_subject_rule_that_ran_out_of_time_during_match_is_logged_too()
    {
        var rules = settings().Rules with { Projects = [new ProjectRule("Runaway", null, "^(a+)+$")] };
        settings = () => new Settings(rules, downloads);

        var reply = Handler.Handle(Request("match", ("mail", Mail(subject: new string('a', 40) + "!"))));

        Assert.False((bool)reply["matches"]!);
        Assert.Contains(log, line => line.Contains("^(a+)+$"));
    }
    [Fact]
    public void A_zip_mail_first_then_its_password_mail_delivers_the_zip_with_a_copy_without_the_password()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "図面", "A-001_平面図.txt")));
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "ppap-zipcrypto-utf8.zip")));
        Assert.Equal(DeliveryState.Delivered, Status("<m1@example.co.jp>"));
        Assert.Equal(DeliveryState.None, store.StateOf("<pw@example.co.jp>"));
    }

    [Fact]
    public void A_password_mail_first_waits_and_its_zip_mail_then_delivers_and_the_candidates_are_dropped()
    {
        var waiting = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        var reply = Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(2))), ("path", SaveEncryptedZip("ppap-aes256-utf8.zip"))));

        Assert.Equal("waiting", (string)waiting["state"]!);
        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "仕様書.txt")));
        Assert.Empty(store.PasswordsFor(new MailKey("<any>", "c1", "", "", Received)));
    }

    [Fact]
    public void Given_a_password_mail_that_came_first_holds_only_wrong_candidates_when_the_zip_arrives_then_the_candidates_are_dropped_and_the_zip_waits_for_a_new_password_mail()
    {
        Handler.Handle(PasswordMail(messageId: "<wrong@example.co.jp>", passwords: ["wrong"]));

        var failed = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        var wrongMail = Status("<wrong@example.co.jp>");
        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("extractFailed", (string)failed["state"]!);
        Assert.Equal(DeliveryState.None, wrongMail);
        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void An_encrypted_zip_opened_and_delivered_stays_in_the_download_folder_as_it_was()
    {
        var path = SaveEncryptedZip();
        var before = File.ReadAllBytes(path);
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Candidates_are_tried_in_turn_until_one_opens_the_zip()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(passwords: ["wrong-1", "wrong-2", "Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void When_every_candidate_fails_the_zip_waits_for_a_new_password_mail_and_leaves_nothing_behind()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var failed = Handler.Handle(PasswordMail(passwords: ["wrong"]));
        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("extractFailed", (string)failed["state"]!);
        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void A_copy_failing_with_the_right_password_is_an_error_and_the_zip_still_waits()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        DeliveryFolder.Create();
        File.WriteAllText(Path.Combine(DeliveryFolder.FullName, "図面"), "a file where the zip has a folder\n");

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.False((bool)reply["ok"]!);
        Assert.Equal(DeliveryState.Waiting, store.StateOf("<m1@example.co.jp>"));
    }

    [Fact]
    public void Given_the_notice_of_a_blocked_zip_cannot_be_written_when_its_password_mail_arrives_then_the_zip_still_waits_and_its_path_and_reason_are_logged()
    {
        var path = SaveEncryptedZip();
        var renamed = Encoding.Latin1.GetString(File.ReadAllBytes(path)).Replace("readme.txt", "../adm.txt");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(renamed));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        Directory.CreateDirectory(Path.Combine(DeliveryFolder.FullName, Path.GetFileName(path) + ".blocked.txt"));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.Equal(DeliveryState.Waiting, store.StateOf("<m1@example.co.jp>"));
        var line = Assert.Single(log);
        Assert.Contains(path, line);
        Assert.Contains("../adm.txt", line);
    }

    [Fact]
    public void Given_the_notice_of_an_unencrypted_zip_cannot_be_written_when_it_is_blocked_then_its_path_and_reason_are_logged()
    {
        var path = SaveZip("見積書.zip", "../outside.txt");
        Directory.CreateDirectory(Path.Combine(DeliveryFolder.FullName, "見積書.zip.blocked.txt"));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.False((bool)reply["ok"]!);
        Assert.Contains(log, line => line.Contains(path) && line.Contains("../outside.txt"));
    }

    [Fact]
    public void Given_two_zips_wait_and_the_notice_of_the_newer_cannot_be_written_when_their_password_mail_arrives_then_the_older_is_delivered()
    {
        var older = SaveEncryptedZip();
        var newer = Path.Combine(downloads.FullName, "stopped.zip");
        var renamed = Encoding.Latin1.GetString(File.ReadAllBytes(older)).Replace("readme.txt", "../adm.txt");
        File.WriteAllBytes(newer, Encoding.Latin1.GetBytes(renamed));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", older)));
        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>", received: Received.AddSeconds(30))), ("path", newer)));
        Directory.CreateDirectory(Path.Combine(DeliveryFolder.FullName, "stopped.zip.blocked.txt"));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)reply["state"]!);
        var states = Handler.Handle(Request("status", ("messageIds", new JsonArray("<m1@example.co.jp>", "<m2@example.co.jp>"))))["states"]!;
        Assert.Equal("delivered", (string)states["<m1@example.co.jp>"]!);
        Assert.Equal("waiting", (string)states["<m2@example.co.jp>"]!);
    }

    [Fact]
    public void A_copy_failing_after_the_password_mail_came_first_keeps_its_candidates()
    {
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        DeliveryFolder.Create();
        File.WriteAllText(Path.Combine(DeliveryFolder.FullName, "図面"), "a file where the zip has a folder\n");

        var reply = Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(2))), ("path", SaveEncryptedZip())));

        Assert.False((bool)reply["ok"]!);
        Assert.Equal(DeliveryState.Waiting, store.StateOf("<pw@example.co.jp>"));
    }
    [Fact]
    public void A_zip_changed_while_it_waited_is_not_extracted_and_shows_mismatch()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        File.AppendAllText(path, "tampered");

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("mismatch", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Equal(DeliveryState.Mismatch, Status("<m1@example.co.jp>"));
    }

    [Fact]
    public void A_zip_removed_while_it_waited_shows_mismatch()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        File.Delete(path);

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("mismatch", (string)reply["state"]!);
    }

    [Fact]
    public void A_zip_mail_and_its_password_mail_both_opened_days_after_they_arrived_still_pair()
    {
        now = Received.AddDays(3);

        var zip = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)zip["state"]!);
        Assert.Equal("delivered", (string)reply["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void A_password_mail_received_more_than_24_hours_after_the_zip_mail_does_not_pair()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(received: Received.AddHours(25), passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Equal(DeliveryState.Waiting, Status("<m1@example.co.jp>"));
    }

    [Fact]
    public void A_zip_record_kept_more_than_24_hours_is_dropped()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        now = now.AddHours(24).AddMinutes(1);

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Equal(DeliveryState.None, Status("<m1@example.co.jp>"));
    }

    [Fact]
    public void Given_password_candidates_were_deleted_while_the_clock_ran_a_day_ahead_when_the_zip_mail_is_opened_and_the_password_mail_comes_again_then_the_zip_is_delivered()
    {
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));
        var lost = store.StateOf("<pw@example.co.jp>");

        var zip = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        var again = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal(DeliveryState.None, lost);
        Assert.Equal("waiting", (string)zip["state"]!);
        Assert.Equal("delivered", (string)again["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void Given_the_waiting_record_of_a_zip_was_deleted_while_the_clock_ran_a_day_ahead_when_the_password_mail_comes_then_it_waits_until_the_zip_mail_comes_again()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));

        var password = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        var deliveredByThePasswordAlone = DeliveryFolder.Exists;
        var zipAgain = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal("waiting", (string)password["state"]!);
        Assert.False(deliveredByThePasswordAlone);
        Assert.Equal("delivered", (string)zipAgain["state"]!);
        Assert.Equal(SampleFiles, DeliveredFiles());
    }

    [Fact]
    public void Given_two_zips_wait_for_one_password_mail_and_the_record_of_one_was_deleted_while_the_clock_ran_ahead_when_the_password_mail_and_then_that_zip_mail_come_then_that_zip_still_waits()
    {
        var first = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        now = now.AddHours(2);
        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", SaveEncryptedZip("ppap-aes256-utf8.zip"))));
        TheTimerLooksWhileTheClockReads(now.AddHours(22).AddMinutes(1));
        var afterTheLook = (Status("<m1@example.co.jp>"), Status("<m2@example.co.jp>"));

        var password = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        var firstAgain = Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        var passwordAgain = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal((DeliveryState.None, DeliveryState.Waiting), afterTheLook);
        Assert.Equal("delivered", (string)password["state"]!);
        Assert.Equal(DeliveryState.Delivered, Status("<m2@example.co.jp>"));
        Assert.Equal("waiting", (string)firstAgain["state"]!);
        Assert.Equal("delivered", (string)passwordAgain["state"]!);
        Assert.Equal(DeliveryState.Waiting, Status("<m1@example.co.jp>"));
    }

    [Fact]
    public void Given_two_zips_wait_for_one_password_mail_and_both_records_were_deleted_while_the_clock_ran_a_day_ahead_when_the_three_mails_come_again_then_the_zip_that_comes_second_still_waits()
    {
        var first = SaveEncryptedZip();
        var second = SaveEncryptedZip("ppap-aes256-utf8.zip");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", second)));
        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));
        var afterTheLook = (Status("<m1@example.co.jp>"), Status("<m2@example.co.jp>"));

        var password = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        var firstAgain = Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        var secondAgain = Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", second)));
        var passwordAgain = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal((DeliveryState.None, DeliveryState.None), afterTheLook);
        Assert.Equal("waiting", (string)password["state"]!);
        Assert.Equal("delivered", (string)firstAgain["state"]!);
        Assert.Equal("waiting", (string)secondAgain["state"]!);
        Assert.Equal("delivered", (string)passwordAgain["state"]!);
        Assert.Equal(DeliveryState.Waiting, Status("<m2@example.co.jp>"));
    }

    [Fact]
    public void Given_two_zips_wait_for_one_password_mail_when_the_password_mail_comes_then_both_zips_are_delivered()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", SaveEncryptedZip("ppap-aes256-utf8.zip"))));

        var password = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)password["state"]!);
        Assert.Equal(DeliveryState.Delivered, Status("<m1@example.co.jp>"));
        Assert.Equal(DeliveryState.Delivered, Status("<m2@example.co.jp>"));
    }

    [Fact]
    public void Given_a_zip_waits_when_its_record_is_deleted_while_the_clock_runs_a_day_ahead_then_its_mail_shows_no_state_and_the_zip_file_stays()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        var before = Status("<m1@example.co.jp>");

        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));

        Assert.Equal((DeliveryState.Waiting, DeliveryState.None, true), (before, Status("<m1@example.co.jp>"), File.Exists(path)));
    }

    [Fact]
    public void Given_no_candidate_opened_a_zip_when_its_record_is_deleted_while_the_clock_runs_a_day_ahead_then_its_mail_shows_no_state_and_the_zip_file_stays()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        Handler.Handle(PasswordMail(passwords: ["not-the-password"]));
        var before = Status("<m1@example.co.jp>");

        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));

        Assert.Equal((DeliveryState.ExtractFailed, DeliveryState.None, true), (before, Status("<m1@example.co.jp>"), File.Exists(path)));
    }

    [Fact]
    public void Given_a_zip_changed_while_it_waited_when_its_record_is_deleted_while_the_clock_runs_a_day_ahead_then_its_mail_shows_no_state_and_the_zip_file_stays()
    {
        var path = SaveEncryptedZip();
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        File.AppendAllText(path, "tampered");
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        var before = Status("<m1@example.co.jp>");

        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));

        Assert.Equal((DeliveryState.Mismatch, DeliveryState.None, true), (before, Status("<m1@example.co.jp>"), File.Exists(path)));
    }

    [Fact]
    public void Given_a_zip_still_waits_after_its_password_mail_was_used_for_another_zip_when_a_password_mail_not_yet_used_comes_then_the_zip_is_delivered()
    {
        var first = SaveEncryptedZip();
        var second = SaveEncryptedZip("ppap-aes256-utf8.zip");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", second)));
        TheTimerLooksWhileTheClockReads(now.AddDays(1).AddMinutes(1));
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", first)));
        var stillWaiting = Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>")), ("path", second)));

        var sentAgain = Handler.Handle(PasswordMail(messageId: "<pw2@example.co.jp>", received: Received.AddMinutes(30), passwords: ["Sample-Pass-2026"]));

        Assert.Equal("waiting", (string)stillWaiting["state"]!);
        Assert.Equal("delivered", (string)sentAgain["state"]!);
        Assert.Equal(DeliveryState.Delivered, Status("<m2@example.co.jp>"));
    }

    [Fact]
    public void A_file_downloaded_while_an_encrypted_zip_of_the_same_mail_waits_is_answered_with_the_state_status_gives()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveDownload("readme.txt", "hello\n"))));

        Assert.Equal(Status("<m1@example.co.jp>"), Enum.Parse<DeliveryState>((string)reply["state"]!, ignoreCase: true));
    }

    [Fact]
    public void An_encrypted_zip_downloaded_after_a_blocked_zip_of_the_same_mail_is_answered_with_the_state_status_gives()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveZip("climb.zip", "../outside.txt"))));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        Assert.Equal(Status("<m1@example.co.jp>"), Enum.Parse<DeliveryState>((string)reply["state"]!, ignoreCase: true));
    }

    [Fact]
    public void A_file_downloaded_again_while_an_encrypted_zip_of_the_same_mail_waits_is_answered_with_the_state_status_gives()
    {
        var path = SaveDownload("readme.txt", "hello\n");
        Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", path)));

        Assert.Equal(Status("<m1@example.co.jp>"), Enum.Parse<DeliveryState>((string)reply["state"]!, ignoreCase: true));
    }

    [Fact]
    public void Reopening_a_password_mail_whose_zip_came_first_and_was_delivered_leaves_its_state_as_it_was()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        var before = Status("<pw@example.co.jp>");

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal(before, Status("<pw@example.co.jp>"));
        Assert.Equal("delivered", (string)reply["state"]!);
    }

    [Fact]
    public void Reopening_a_password_mail_that_came_first_and_was_used_leaves_its_state_as_it_was()
    {
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(2))), ("path", SaveEncryptedZip())));
        var before = Status("<pw@example.co.jp>");

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal(before, Status("<pw@example.co.jp>"));
        Assert.Equal("delivered", (string)reply["state"]!);
    }

    [Fact]
    public void Reopening_a_password_mail_gives_the_most_pressing_state_of_the_zip_mail_it_opened()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveZip("抜け出す.zip", "../外.txt"))));

        var reply = Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));

        Assert.Equal("blocked", (string)reply["state"]!);
    }

    [Fact]
    public void A_password_mail_from_another_person_of_the_same_organization_in_another_conversation_opens_the_zip()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(conversation: "c2", from: "hanako@example.co.jp", passwords: ["Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
    }

    [Fact]
    public void A_password_mail_of_another_organization_that_came_first_is_not_tried_on_the_zip()
    {
        Handler.Handle(PasswordMail(conversation: "c2", from: "someone@other.example", passwords: ["Sample-Pass-2026"]));

        var reply = Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        Assert.Equal("waiting", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
    }

    [Fact]
    public void A_password_mail_whose_candidates_all_failed_is_not_recorded_as_having_opened_a_zip()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));
        Handler.Handle(PasswordMail(passwords: ["wrong"]));

        Assert.Empty(ledger.ZipMailsOpenedBy("<pw@example.co.jp>"));
    }

    private static string[] Wrong(int count) => Enumerable.Range(1, count).Select(i => $"wrong-{i}").ToArray();

    [Fact]
    public void The_tenth_candidate_is_still_tried()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(passwords: [.. Wrong(9), "Sample-Pass-2026"]));

        Assert.Equal("delivered", (string)reply["state"]!);
    }

    [Fact]
    public void Candidates_past_the_tenth_are_not_tried_and_only_their_number_is_logged()
    {
        Handler.Handle(Request("download", ("mail", Mail()), ("path", SaveEncryptedZip())));

        var reply = Handler.Handle(PasswordMail(passwords: [.. Wrong(10), "Sample-Pass-2026", "wrong-12"]));

        Assert.Equal("extractFailed", (string)reply["state"]!);
        Assert.False(DeliveryFolder.Exists);
        Assert.Contains(log, line => line.Contains(" 2 "));
        Assert.DoesNotContain(log, line => line.Contains("Sample-Pass-2026") || line.Contains("wrong-"));
    }

    [Fact]
    public void A_password_mail_that_came_first_keeps_only_its_first_ten_candidates()
    {
        Handler.Handle(PasswordMail(passwords: [.. Wrong(10), "Sample-Pass-2026"]));

        var kept = store.PasswordsFor(new MailKey("<any>", "c1", "", "", Received)).Single().Candidates;

        Assert.Equal(Wrong(10), kept);
    }

    [Fact]
    public void Candidates_of_several_waiting_password_mails_count_together_the_newest_mail_first()
    {
        Handler.Handle(PasswordMail(messageId: "<pw-old@example.co.jp>", received: Received.AddMinutes(1), passwords: ["Sample-Pass-2026"]));
        Handler.Handle(PasswordMail(messageId: "<pw-new@example.co.jp>", received: Received.AddMinutes(2), passwords: Wrong(10)));

        var reply = Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(3))), ("path", SaveEncryptedZip())));

        Assert.Equal("extractFailed", (string)reply["state"]!);
        Assert.Contains(log, line => line.Contains(" 1 "));
    }

    [Fact]
    public void Given_two_password_mails_waiting_when_the_candidate_of_one_opens_the_zip_then_reopening_the_other_waits_for_its_own_zip()
    {
        Handler.Handle(PasswordMail(messageId: "<pw-other@example.co.jp>", received: Received.AddMinutes(1), passwords: ["for-another-zip"]));
        Handler.Handle(PasswordMail(messageId: "<pw-this@example.co.jp>", received: Received.AddMinutes(2), passwords: ["Sample-Pass-2026"]));
        var delivered = Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(3))), ("path", SaveEncryptedZip())));

        var reopened = Handler.Handle(PasswordMail(messageId: "<pw-other@example.co.jp>", received: Received.AddMinutes(1), passwords: ["for-another-zip"]));

        Assert.Equal("delivered", (string)delivered["state"]!);
        Assert.Equal(["<m1@example.co.jp>"], ledger.ZipMailsOpenedBy("<pw-this@example.co.jp>"));
        Assert.Empty(ledger.ZipMailsOpenedBy("<pw-other@example.co.jp>"));
        Assert.Equal("waiting", (string)reopened["state"]!);
        Assert.Single(store.PasswordsFor(new MailKey("<any>", "c1", "", "", Received)));
    }

    [Fact]
    public void Given_one_of_two_waiting_password_mails_opened_its_zip_when_the_other_zip_mail_is_opened_and_the_other_password_mail_reopened_then_the_other_zip_is_delivered()
    {
        Handler.Handle(PasswordMail(messageId: "<pw-other@example.co.jp>", received: Received.AddMinutes(1), passwords: ["for-another-zip"]));
        Handler.Handle(PasswordMail(messageId: "<pw-this@example.co.jp>", received: Received.AddMinutes(2), passwords: ["Sample-Pass-2026"]));
        Handler.Handle(Request("download", ("mail", Mail(received: Received.AddMinutes(3))), ("path", SaveEncryptedZip())));
        var otherZip = Handler.Handle(Request("download", ("mail", Mail(messageId: "<m2@example.co.jp>", received: Received.AddMinutes(4))), ("path", SaveEncryptedZip("ppap-zipcrypto-another-password.zip"))));

        var reopened = Handler.Handle(PasswordMail(messageId: "<pw-other@example.co.jp>", received: Received.AddMinutes(1), passwords: ["for-another-zip"]));

        Assert.Equal("waiting", (string)otherZip["state"]!);
        Assert.Equal("delivered", (string)reopened["state"]!);
        Assert.True(File.Exists(Path.Combine(DeliveryFolder.FullName, "別件.txt")));
        Assert.Equal(DeliveryState.Delivered, Status("<m2@example.co.jp>"));
        Assert.Equal(["<m2@example.co.jp>"], ledger.ZipMailsOpenedBy("<pw-other@example.co.jp>"));
    }

    [Fact]
    public void Neither_the_body_nor_a_password_nor_the_sender_address_is_written_to_the_database()
    {
        Handler.Handle(PasswordMail(passwords: ["Sample-Pass-2026"]));
        store.Dispose();
        ledger.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var raw = File.ReadAllBytes(Path.Combine(temp.FullName, "ppapd.db"));

        foreach (var secret in new[] { "お世話になっております", "Sample-Pass-2026", "taro@example.co.jp" })
        {
            Assert.Equal(-1, raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secret)));
            Assert.Equal(-1, raw.AsSpan().IndexOf(Encoding.Unicode.GetBytes(secret)));
        }
    }

    [Fact]
    public void A_password_mail_without_candidates_is_answered_with_an_error()
    {
        var reply = Handler.Handle(PasswordMail(passwords: []));

        Assert.False((bool)reply["ok"]!);
    }

    private static readonly string[] SampleFiles = ["ppap-zipcrypto-utf8.zip", "readme.txt", "仕様書.txt", "図面/A-001_平面図.txt", "図面/A-002_立面図.txt"];

    /// <summary>A daemon on another PC: its own database, key and work folder, and the delivery rules of this one.</summary>
    private MessageHandler AnotherPc()
    {
        var home = temp.CreateSubdirectory("another-pc");
        var database = Path.Combine(home.FullName, "ppapd.db");
        var itsLedger = new DeliveryLedger(database);
        var itsStore = new PairingStore(database);
        ofAnotherPc.AddRange([itsLedger, itsStore]);
        return new MessageHandler(
            settings, itsLedger, itsStore, SenderHashes.LoadOrCreate(Path.Combine(home.FullName, "hmac.key")),
            new WorkFolders(home.CreateSubdirectory("work")), () => now, revealed.Add, log.Add);
    }

    /// <summary>This daemon after the user deleted its database: the same key, folders and rules, and a database made anew at the same place.</summary>
    private MessageHandler StartedAgainWithoutItsDatabase()
    {
        ledger.Dispose();
        store.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var left in temp.EnumerateFiles("ppapd.db*"))
        {
            left.Delete();
        }
        var database = Path.Combine(temp.FullName, "ppapd.db");
        var itsLedger = new DeliveryLedger(database);
        var itsStore = new PairingStore(database);
        ofAnotherPc.AddRange([itsLedger, itsStore]);
        return new MessageHandler(
            settings, itsLedger, itsStore, hashes, new WorkFolders(temp.CreateSubdirectory("work")), () => now, revealed.Add, log.Add);
    }

    private string[] DeliveredFiles() =>
        DeliveryFolder.EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(DeliveryFolder.FullName, file.FullName).Replace('\\', '/'))
            .Order(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// The daemon's timer looks at the waiting records once while the PC clock reads <paramref name="wrong"/>; the clock
    /// is then set back to what it read before.
    /// </summary>
    private void TheTimerLooksWhileTheClockReads(DateTimeOffset wrong)
    {
        var right = now;
        Action look = () => { };
        using var expiry = new WaitingRecordsExpiry(store, () => now, log.Add, (_, action) =>
        {
            look = action;
            return new MemoryStream();
        });
        now = wrong;
        look();
        now = right;
    }

    private DeliveryState Status(string messageId) =>
        Enum.Parse<DeliveryState>((string)Handler.Handle(Request("status", ("messageIds", new JsonArray(messageId))))["states"]![messageId]!, ignoreCase: true);
    private static JsonObject Request(string type, params (string Name, JsonNode? Value)[] fields)
    {
        var request = new JsonObject { ["type"] = type, ["seq"] = 1 };
        foreach (var (name, value) in fields)
        {
            request[name] = value;
        }
        return request;
    }

    private static JsonObject Mail(
        string subject = "【P-12345】図面送付",
        string messageId = "<m1@example.co.jp>",
        string conversation = "c1",
        string from = "taro@example.co.jp",
        DateTimeOffset? received = null) => new()
    {
        ["messageId"] = messageId,
        ["conversationId"] = conversation,
        ["from"] = from,
        ["subject"] = subject,
        ["received"] = (received ?? Received).ToString("O"),
    };

    private static JsonObject PasswordMail(
        string conversation = "c1", DateTimeOffset? received = null, string messageId = "<pw@example.co.jp>",
        string from = "taro@example.co.jp", params string[] passwords)
    {
        var request = Request(
            "process",
            ("mail", Mail(subject: "パスワードのお知らせ", messageId: messageId, conversation: conversation, from: from, received: received ?? Received.AddMinutes(1))),
            ("body", "お世話になっております。パスワード：" + string.Join(" ", passwords)));
        request["passwords"] = new JsonArray(passwords.Select(password => (JsonNode)password).ToArray());
        return request;
    }

    private string SaveEncryptedZip(string sample = "ppap-zipcrypto-utf8.zip")
    {
        var path = Path.Combine(downloads.FullName, sample);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", sample), path, overwrite: true);
        return path;
    }

    private string SaveDownload(string name, string content)
    {
        var path = Path.Combine(downloads.FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string SaveZip(string name, params string[] entries)
    {
        var path = Path.Combine(downloads.FullName, name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var stream = archive.CreateEntry(entry).Open();
            stream.Write(Encoding.UTF8.GetBytes("sample\n"));
        }
        return path;
    }
}
