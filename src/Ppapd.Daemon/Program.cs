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
    using var input = Console.OpenStandardInput();
    using var output = Console.OpenStandardOutput();
    return DaemonHost.Run(
        home, WorkFolders.Default, input, output, LoadSettings, () => DateTimeOffset.Now, WaitingRecordsExpiry.OnTimer, Reveal, Log);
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