using System.Diagnostics;

namespace DTechCaptureStudio.Updater;

/// <summary>How a started app behaved during the health window.</summary>
public enum LaunchResult
{
    NotStarted,
    Healthy,
    Failed,
}

/// <summary>
/// Swaps the install folder for a new version and keeps the old one as "&lt;folder&gt;.previous" for rollback.
/// User data lives elsewhere (%LocalAppData%\DTechCaptureStudio and the Videos folder) and is never touched.
/// </summary>
public sealed class Installer(string installDir, UpdateHistory history, Action<string> log, Func<string, string?, string?, TimeSpan, LaunchResult>? launcher = null)
{
    private readonly Func<string, string?, string?, TimeSpan, LaunchResult> _launch = launcher ?? LaunchProcess;

    public string InstallDir { get; } = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar);

    public string PreviousDir => InstallDir + ".previous";

    public string StagingDir => InstallDir + ".staging";

    /// <summary>
    /// Installs the verified package, starts the new version and waits <paramref name="healthWindow"/>. If it
    /// exits with an error in that time, the previous version is restored and started. Returns 0 on success.
    /// </summary>
    public int Install(string packagePath, string fromVersion, string toVersion, TimeSpan healthWindow)
    {
        log($"Installing {toVersion} over {fromVersion} in {InstallDir}");
        DeleteDirectory(StagingDir);
        try
        {
            UpdatePackage.Extract(packagePath, StagingDir);
            CarryOverInstallerFiles();
        }
        catch (Exception ex) when (ex is UpdateVerificationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            DeleteDirectory(StagingDir);
            Record(fromVersion, toVersion, UpdateOutcome.Failed, $"The package could not be unpacked: {ex.Message}");
            Launch("--update-failed", toVersion, TimeSpan.Zero);
            return 1;
        }

        DeleteDirectory(PreviousDir);
        try
        {
            Directory.Move(InstallDir, PreviousDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeleteDirectory(StagingDir);
            Record(fromVersion, toVersion, UpdateOutcome.Failed, $"The app's files are in use: {ex.Message}");
            Launch("--update-failed", toVersion, TimeSpan.Zero);
            return 1;
        }

        try
        {
            Directory.Move(StagingDir, InstallDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Directory.Move(PreviousDir, InstallDir);
            DeleteDirectory(StagingDir);
            Record(fromVersion, toVersion, UpdateOutcome.Failed, $"The new files could not be put in place: {ex.Message}");
            Launch("--update-failed", toVersion, TimeSpan.Zero);
            return 1;
        }

        if (Launch("--after-update", fromVersion, healthWindow) != LaunchResult.Healthy)
        {
            log($"{toVersion} failed to start; rolling back");
            RestorePrevious();
            Record(fromVersion, toVersion, UpdateOutcome.RolledBack, $"Version {toVersion} did not start, so {fromVersion} was restored.");
            Launch("--update-failed", toVersion, TimeSpan.Zero);
            return 2;
        }

        Record(fromVersion, toVersion, UpdateOutcome.Installed, $"Updated from {fromVersion} to {toVersion}.");
        return 0;
    }

    /// <summary>Puts the previous version back (the user asked for it). Returns 0 on success.</summary>
    public int RollBack(string fromVersion)
    {
        if (!Directory.Exists(PreviousDir))
        {
            Record(fromVersion, "previous", UpdateOutcome.Failed, "There is no previous version to go back to.");
            Launch(null, null, TimeSpan.Zero);
            return 1;
        }

        RestorePrevious();
        Record(fromVersion, "previous", UpdateOutcome.RolledBack, $"Went back from {fromVersion} to the previous version at the user's request.");
        Launch("--rolled-back", fromVersion, TimeSpan.Zero);
        return 0;
    }

    /// <summary>
    /// Files the setup program put in the install folder (its uninstaller) are not part of the update package.
    /// Copy them into the new version so "Uninstall" in Windows Settings keeps working after an update.
    /// </summary>
    private void CarryOverInstallerFiles()
    {
        foreach (string pattern in InstallerOwnedFiles)
        {
            foreach (string file in Directory.EnumerateFiles(InstallDir, pattern))
            {
                string target = Path.Combine(StagingDir, Path.GetFileName(file));
                if (!File.Exists(target))
                {
                    File.Copy(file, target);
                }
            }
        }
    }

    /// <summary>Inno Setup's uninstaller and its data files.</summary>
    private static readonly string[] InstallerOwnedFiles = ["unins*.exe", "unins*.dat", "unins*.msg"];

    private void RestorePrevious()
    {
        string failed = InstallDir + ".failed";
        DeleteDirectory(failed);
        if (Directory.Exists(InstallDir))
        {
            Directory.Move(InstallDir, failed);
        }

        Directory.Move(PreviousDir, InstallDir);
        DeleteDirectory(failed);
    }

    private LaunchResult Launch(string? flag, string? value, TimeSpan healthWindow)
    {
        try
        {
            return _launch(Path.Combine(InstallDir, UpdatePackage.RequiredExecutable), flag, value, healthWindow);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            log($"Could not start the app: {ex.Message}");
            return LaunchResult.NotStarted;
        }
    }

    /// <summary>Starts the app; healthy unless it exits with an error within <paramref name="healthWindow"/>.</summary>
    private static LaunchResult LaunchProcess(string exe, string? flag, string? value, TimeSpan healthWindow)
    {
        if (!File.Exists(exe))
        {
            return LaunchResult.NotStarted;
        }

        var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        if (flag is not null)
        {
            info.ArgumentList.Add(flag);
            info.ArgumentList.Add(value ?? string.Empty);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            return LaunchResult.NotStarted;
        }

        return process.WaitForExit(healthWindow) && process.ExitCode != 0 ? LaunchResult.Failed : LaunchResult.Healthy;
    }

    private void Record(string from, string to, UpdateOutcome outcome, string message)
    {
        log(message);
        history.Add(new UpdateHistoryEntry(DateTimeOffset.UtcNow, from, to, outcome, message));
    }

    private void DeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"Could not delete {path}: {ex.Message}");
        }
    }
}
