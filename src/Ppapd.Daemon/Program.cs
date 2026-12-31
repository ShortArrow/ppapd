using System.Diagnostics;
using Ppapd.Daemon;
using Ppapd.ZipExtraction;

if (!CallerCheck.IsAllowed(args, new DirectoryInfo(AppContext.BaseDirectory)))
{
    return CallerCheck.RefusedExitCode;
}

var home = Directory.CreateDirectory(Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ppapd"));
var logPath = Path.Combine(home.FullName, "ppapd.log");
var rulesPath = Path.Combine(home.FullName, "rules.yaml");
return StopOnFailure.Run(RunDaemon, Log);

int RunDaemon()
{
    var database = Path.Combine(home.FullName, "ppapd.db");
    using var ledger = new DeliveryLedger(database);
    using var store = new PairingStore(database);
    DaemonStartup.Run(WorkFolders.Default, store, DateTimeOffset.Now);
    var hashes = SenderHashes.LoadOrCreate(Path.Combine(home.FullName, "hmac.key"));
    var handler = new MessageHandler(LoadSettings, ledger, store, hashes, WorkFolders.Default, () => DateTimeOffset.Now, Reveal, Log);
    using var expiry = new WaitingRecordsExpiry(store, () => DateTimeOffset.Now, Log, WaitingRecordsExpiry.OnTimer);
    using var input = Console.OpenStandardInput();
    using var output = Console.OpenStandardOutput();
    MessageLoop.Run(input, output, request => expiry.Alone(() => handler.Handle(request)), Log);
    return 0;
}

Settings LoadSettings()
{
    if (!File.Exists(rulesPath))
    {
        throw new InvalidRulesException($"{rulesPath} does not exist.");
    }
    using var reader = File.OpenText(rulesPath);
    return RulesFile.Load(reader);
}

void Log(string line) => File.AppendAllText(logPath, $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}");

// Opened through the shell, not as an argument to explorer.exe, which splits its arguments at commas a project name may hold.
static void Reveal(DirectoryInfo folder) => Process.Start(new ProcessStartInfo(folder.FullName) { UseShellExecute = true })?.Dispose();