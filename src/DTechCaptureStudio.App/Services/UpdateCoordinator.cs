using System.Net.Http;
using System.Diagnostics;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Recording;
using DTechCaptureStudio.Updater;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>
/// App-side update flow: checks (manual or automatic), downloads, hands over to the separate update helper,
/// and offers a rollback when the previous version is still on disk.
/// </summary>
public sealed partial class UpdateCoordinator(
    UpdateService updates, ISettingsService settings, IAppPaths paths, AppInfo appInfo, IRecordingService recorder,
    TrayIconService tray, ILogger<UpdateCoordinator> logger)
{
    private static readonly string[] HelperFiles =
    [
        "DTechCaptureStudio.UpdateHelper.exe", "DTechCaptureStudio.UpdateHelper.dll", "DTechCaptureStudio.UpdateHelper.runtimeconfig.json",
        "DTechCaptureStudio.UpdateHelper.deps.json", "DTechCaptureStudio.Updater.dll", "DTechCaptureStudio.Core.dll",
        "Microsoft.Extensions.Logging.Abstractions.dll", "Microsoft.Extensions.DependencyInjection.Abstractions.dll",
    ];

    /// <summary>Most recent check result, if any.</summary>
    public UpdateCheckResult? LastCheck { get; private set; }

    /// <summary>Update history, newest first.</summary>
    public UpdateHistory History { get; } = new(Path.Combine(paths.DataFolder, "update-history.json"));

    /// <summary>Folder the app runs from.</summary>
    public static string InstallDir => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    /// <summary>True when an earlier version was kept by the last update.</summary>
    public static bool CanRollBack => Directory.Exists(InstallDir + ".previous");

    /// <summary>Checks for an update on the configured channel.</summary>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        LastCheck = await updates.CheckAsync(appInfo.Version, settings.Current.Updates.Channel, cancellationToken).ConfigureAwait(true);
        return LastCheck;
    }

    /// <summary>Checks quietly a little after start-up when automatic checks are on, and tells the user through the tray.</summary>
    public async Task CheckInBackgroundAsync()
    {
        if (!settings.Current.Updates.CheckAutomatically)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(true);
            var result = await CheckAsync().ConfigureAwait(true);
            if (result.Update is { } update)
            {
                tray.Notify("Update available", $"DTECH CAPTURE STUDIO {update.Version} is ready to download. Open Updates to see what's new.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UpdateVerificationException or IOException or FormatException)
        {
            // Offline or GitHub unavailable: try again next start. Never interrupt the user for a background check.
            LogBackgroundCheckFailed(ex);
        }
    }

    /// <summary>Downloads and verifies the package.</summary>
    public Task<string> DownloadAsync(AvailableUpdate update, IProgress<double> progress, CancellationToken cancellationToken) =>
        updates.DownloadAsync(update, Path.Combine(paths.TempFolder, "updates", update.Version.ToString()), progress, cancellationToken);

    /// <summary>
    /// Starts the update helper from a temporary copy and returns true; the caller must then close the app.
    /// Returns false with a reason when the update cannot start now.
    /// </summary>
    public bool StartInstall(AvailableUpdate update, string packagePath, out string? reason) =>
        StartHelper(["install", "--package", packagePath, "--to", update.Version.ToString()], out reason);

    /// <summary>Starts the helper to restore the previous version; the caller must then close the app.</summary>
    public bool StartRollBack(out string? reason) => StartHelper(["rollback"], out reason);

    private bool StartHelper(string[] args, out string? reason)
    {
        if (recorder.Current is not null)
        {
            reason = "Stop the recording first.";
            return false;
        }

        try
        {
            string helperDir = Path.Combine(paths.TempFolder, "update-helper-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(helperDir);
            // Release builds ship a self-contained single-file helper in "updater", so it runs from temp without
            // the app's runtime files. Development builds use the framework-dependent helper next to the app.
            string standalone = Path.Combine(InstallDir, "updater", HelperFiles[0]);
            if (File.Exists(standalone))
            {
                File.Copy(standalone, Path.Combine(helperDir, HelperFiles[0]));
            }
            else
            {
                foreach (string file in HelperFiles)
                {
                    string source = Path.Combine(InstallDir, file);
                    if (File.Exists(source))
                    {
                        File.Copy(source, Path.Combine(helperDir, file));
                    }
                }
            }

            var info = new ProcessStartInfo(Path.Combine(helperDir, HelperFiles[0])) { UseShellExecute = false, WorkingDirectory = helperDir };
            foreach (string a in args)
            {
                info.ArgumentList.Add(a);
            }

            foreach (string a in (string[])["--install-dir", InstallDir, "--wait-pid", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                         "--history", History.FilePath, "--from", appInfo.Version])
            {
                info.ArgumentList.Add(a);
            }

            using var process = Process.Start(info) ?? throw new InvalidOperationException("The update helper did not start.");
            LogHelperStarted(args[0]);
            reason = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            LogHelperFailed(ex);
            History.Add(new UpdateHistoryEntry(DateTimeOffset.UtcNow, appInfo.Version, args[0] == "install" ? args[^1] : "previous", UpdateOutcome.Failed,
                $"The update helper could not start: {ex.Message}"));
            reason = $"The update helper could not start: {ex.Message}";
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Automatic update check failed")]
    private partial void LogBackgroundCheckFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Update helper started ({Command}); closing the app")]
    private partial void LogHelperStarted(string command);

    [LoggerMessage(Level = LogLevel.Error, Message = "Update helper could not start")]
    private partial void LogHelperFailed(Exception exception);
}
