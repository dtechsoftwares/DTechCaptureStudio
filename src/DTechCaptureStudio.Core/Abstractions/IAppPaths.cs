namespace DTechCaptureStudio.Core.Abstractions;

/// <summary>
/// Well-known folders and files used by the application. Everything user-owned lives outside the
/// installation folder so that updates can replace the app without touching user data.
/// </summary>
public interface IAppPaths
{
    /// <summary>Root folder for settings, database and logs (per user, local).</summary>
    string DataFolder { get; }

    /// <summary>Folder for rolling log files.</summary>
    string LogsFolder { get; }

    /// <summary>Folder for temporary working files that may be deleted at any time when the app is not running.</summary>
    string TempFolder { get; }

    /// <summary>Full path of the user settings JSON file.</summary>
    string SettingsFilePath { get; }

    /// <summary>Full path of the SQLite database.</summary>
    string DatabaseFilePath { get; }

    /// <summary>Default folder for new recordings when the user has not chosen one.</summary>
    string DefaultRecordingsFolder { get; }

    /// <summary>Default folder for new screenshots when the user has not chosen one.</summary>
    string DefaultScreenshotsFolder { get; }

    /// <summary>Cached library thumbnails. Safe to delete; they are recreated.</summary>
    string ThumbnailsFolder { get; }
}
