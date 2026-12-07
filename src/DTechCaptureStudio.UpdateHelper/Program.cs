using System.Diagnostics;
using DTechCaptureStudio.Updater;

namespace DTechCaptureStudio.UpdateHelper;

/// <summary>
/// Runs from a temporary copy so it can replace the install folder. Usage:
/// install --package ZIP --install-dir DIR --wait-pid PID --history FILE --from V --to V
/// rollback --install-dir DIR --wait-pid PID --history FILE --from V
/// </summary>
internal static class Program
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HealthWindow = TimeSpan.FromSeconds(20);

    public static int Main(string[] args)
    {
        var options = ParseArgs(args);
        string log = Path.Combine(Path.GetTempPath(), "DTechCaptureStudio-update.log");
        try
        {
            string command = args.Length > 0 ? args[0] : string.Empty;
            var history = new UpdateHistory(Require(options, "history"));
            var installer = new Installer(Require(options, "install-dir"), history, message => File.AppendAllText(log, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"));
            WaitForExit(int.Parse(Require(options, "wait-pid"), System.Globalization.CultureInfo.InvariantCulture));
            return command switch
            {
                "install" => installer.Install(Require(options, "package"), Require(options, "from"), Require(options, "to"), HealthWindow),
                "rollback" => installer.RollBack(Require(options, "from")),
                _ => throw new ArgumentException($"Unknown command \"{command}\"."),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or TimeoutException or FormatException
                                   or UpdateVerificationException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            File.AppendAllText(log, $"{DateTimeOffset.Now:O} FAILED {ex}{Environment.NewLine}");
            return 1;
        }
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.WaitForExit(CloseTimeout))
            {
                throw new TimeoutException("DTECH CAPTURE STUDIO did not close, so the update was not installed.");
            }
        }
        catch (ArgumentException)
        {
            // Already exited.
        }
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                result[args[i][2..]] = args[i + 1];
            }
        }

        return result;
    }

    private static string Require(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException($"--{name} is required.");
}
