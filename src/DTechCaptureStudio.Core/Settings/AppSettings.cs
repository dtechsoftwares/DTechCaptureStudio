using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Core.Settings;

/// <summary>Colour theme of the user interface.</summary>
public enum AppTheme
{
    Dark,
    Light,
}

/// <summary>Release channel the updater follows.</summary>
public enum UpdateChannel
{
    Stable,
    Beta,
    Development,
}

/// <summary>Root of all persisted user settings.</summary>
public sealed record AppSettings
{
    /// <summary>Settings schema version, used to migrate older settings files.</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>The schema version written by this build.</summary>
    public const int CurrentSchemaVersion = 1;

    public GeneralSettings General { get; init; } = new();

    public StorageSettings Storage { get; init; } = new();

    public RecordingSettings Recording { get; init; } = new();

    public UpdateSettings Updates { get; init; } = new();

    /// <summary>
    /// Returns a copy with out-of-range values replaced by defaults, so that a hand-edited or
    /// older settings file can never put the app into an invalid state.
    /// </summary>
    public AppSettings Normalize()
    {
        var defaults = new AppSettings();

        // Sections can be null when they are missing from a hand-edited JSON file.
        var general = General ?? defaults.General;
        var storage = Storage ?? defaults.Storage;
        var recording = Recording ?? defaults.Recording;
        var updates = Updates ?? defaults.Updates;

        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            General = general with
            {
                Theme = Enum.IsDefined(general.Theme) ? general.Theme : defaults.General.Theme,
                Language = string.IsNullOrWhiteSpace(general.Language) ? defaults.General.Language : general.Language,
            },
            Storage = storage with
            {
                RecordingsFolder = string.IsNullOrWhiteSpace(storage.RecordingsFolder) ? null : storage.RecordingsFolder,
                ScreenshotsFolder = string.IsNullOrWhiteSpace(storage.ScreenshotsFolder) ? null : storage.ScreenshotsFolder,
            },
            Recording = recording with
            {
                CountdownSeconds = Math.Clamp(recording.CountdownSeconds, 0, RecordingSettings.MaxCountdownSeconds),
                QualityPresetId = RecordingQualityPresets.Find(recording.QualityPresetId)?.Id ?? defaults.Recording.QualityPresetId,
                FileNamePattern = RecordingFileNamer.IsValidPattern(recording.FileNamePattern)
                    ? recording.FileNamePattern
                    : RecordingFileNamer.DefaultPattern,
            },
            Updates = updates with
            {
                Channel = Enum.IsDefined(updates.Channel) ? updates.Channel : UpdateChannel.Stable,
            },
        };
    }
}

/// <summary>General application behaviour.</summary>
public sealed record GeneralSettings
{
    public AppTheme Theme { get; init; } = AppTheme.Dark;

    /// <summary>When true, closing the main window hides it to the system tray instead of exiting.</summary>
    public bool MinimizeToTray { get; init; } = true;

    /// <summary>When true, the app starts hidden in the system tray.</summary>
    public bool StartMinimized { get; init; }

    /// <summary>UI language as an IETF tag. Only "en" ships in 1.0.</summary>
    public string Language { get; init; } = "en";
}

/// <summary>Where files are written. Null means "use the default folder".</summary>
public sealed record StorageSettings
{
    public string? RecordingsFolder { get; init; }

    public string? ScreenshotsFolder { get; init; }
}

/// <summary>Recording defaults.</summary>
public sealed record RecordingSettings
{
    /// <summary>Largest countdown the UI offers, in seconds.</summary>
    public const int MaxCountdownSeconds = 10;

    /// <summary>Countdown before recording starts, in seconds. 0 disables it.</summary>
    public int CountdownSeconds { get; init; } = 3;

    /// <summary>Id of the default <see cref="RecordingQualityPreset"/>.</summary>
    public string QualityPresetId { get; init; } = RecordingQualityPresets.HighQuality.Id;

    /// <summary>Pattern for automatic file names. See <see cref="RecordingFileNamer"/>.</summary>
    public string FileNamePattern { get; init; } = RecordingFileNamer.DefaultPattern;
}

/// <summary>Updater behaviour.</summary>
public sealed record UpdateSettings
{
    public bool CheckAutomatically { get; init; } = true;

    public UpdateChannel Channel { get; init; } = UpdateChannel.Stable;
}
