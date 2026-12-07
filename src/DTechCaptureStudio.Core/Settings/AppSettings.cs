using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Core.Settings;

/// <summary>Colour theme of the user interface.</summary>
public enum AppTheme
{
    Dark,
    Light,

    /// <summary>Follow the Windows app mode (Settings > Personalisation > Colours).</summary>
    System,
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

    /// <summary>System sound and microphone defaults.</summary>
    public AudioSettings Audio { get; init; } = new();

    /// <summary>Global keyboard shortcuts.</summary>
    public ShortcutSettings Shortcuts { get; init; } = new();

    /// <summary>Screenshot defaults.</summary>
    public ScreenshotSettings Screenshots { get; init; } = new();

    /// <summary>Cursor highlight, click rings and webcam overlay defaults.</summary>
    public OverlaySettings Overlays { get; init; } = new();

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
        var audio = Audio ?? defaults.Audio;
        var shortcuts = Shortcuts ?? defaults.Shortcuts;
        var screenshots = Screenshots ?? defaults.Screenshots;
        var overlays = Overlays ?? defaults.Overlays;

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
            Audio = audio with
            {
                SystemDeviceId = string.IsNullOrWhiteSpace(audio.SystemDeviceId) ? null : audio.SystemDeviceId,
                MicrophoneDeviceId = string.IsNullOrWhiteSpace(audio.MicrophoneDeviceId) ? null : audio.MicrophoneDeviceId,
                SystemVolume = AudioSettings.ClampVolume(audio.SystemVolume),
                MicrophoneVolume = AudioSettings.ClampVolume(audio.MicrophoneVolume),
                BitrateKbps = AudioSettings.SupportedBitratesKbps.Contains(audio.BitrateKbps) ? audio.BitrateKbps : defaults.Audio.BitrateKbps,
            },
            Shortcuts = new ShortcutSettings
            {
                StartStopRecording = ShortcutSettings.Repair(shortcuts.StartStopRecording, defaults.Shortcuts.StartStopRecording),
                PauseResumeRecording = ShortcutSettings.Repair(shortcuts.PauseResumeRecording, defaults.Shortcuts.PauseResumeRecording),
                TakeScreenshot = ShortcutSettings.Repair(shortcuts.TakeScreenshot, defaults.Shortcuts.TakeScreenshot),
                ToggleDrawing = ShortcutSettings.Repair(shortcuts.ToggleDrawing, defaults.Shortcuts.ToggleDrawing),
            },
            Screenshots = screenshots with
            {
                Format = Enum.IsDefined(screenshots.Format) ? screenshots.Format : defaults.Screenshots.Format,
                DelaySeconds = Math.Clamp(screenshots.DelaySeconds, 0, ScreenshotSettings.MaxDelaySeconds),
                JpegQuality = Math.Clamp(screenshots.JpegQuality, 10, 100),
            },
            Overlays = overlays with
            {
                WebcamShape = Enum.IsDefined(overlays.WebcamShape) ? overlays.WebcamShape : defaults.Overlays.WebcamShape,
                WebcamSize = Math.Clamp(overlays.WebcamSize, OverlaySettings.MinWebcamSize, OverlaySettings.MaxWebcamSize),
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
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>When true, closing the main window hides it to the system tray instead of exiting.</summary>
    public bool MinimizeToTray { get; init; } = true;

    /// <summary>When true, the app starts hidden in the system tray.</summary>
    public bool StartMinimized { get; init; }

    /// <summary>When true, the app starts in the tray when the user signs in to Windows.</summary>
    public bool StartWithWindows { get; init; }

    /// <summary>UI language as an IETF tag. Only "en" ships in 1.0.</summary>
    public string Language { get; init; } = "en";
}

/// <summary>Where files are written. Null means "use the default folder".</summary>
/// <summary>Global shortcut text for each action; empty disables the shortcut.</summary>
public sealed record ShortcutSettings
{
    public string StartStopRecording { get; init; } = "Ctrl+Shift+R";

    public string PauseResumeRecording { get; init; } = "Ctrl+Shift+P";

    public string TakeScreenshot { get; init; } = "Ctrl+Shift+S";

    public string ToggleDrawing { get; init; } = "Ctrl+Shift+D";

    /// <summary>Shortcut text for <paramref name="action"/>.</summary>
    public string For(Shortcuts.HotkeyAction action) => action switch
    {
        Shortcuts.HotkeyAction.StartStopRecording => StartStopRecording,
        Shortcuts.HotkeyAction.PauseResumeRecording => PauseResumeRecording,
        Shortcuts.HotkeyAction.TakeScreenshot => TakeScreenshot,
        _ => ToggleDrawing,
    };

    /// <summary>Keeps empty (disabled) or valid shortcuts in canonical form; anything else returns the default.</summary>
    public static string Repair(string? value, string fallback)
    {
        if (value is null)
        {
            return fallback;
        }

        if (value.Length == 0)
        {
            return string.Empty;
        }

        return Shortcuts.HotkeyGesture.TryParse(value, out var gesture) ? gesture.Value.ToString() : fallback;
    }
}

/// <summary>Image format for screenshots.</summary>
public enum ScreenshotFormat
{
    Png,
    Jpeg,
    Bmp,
}

/// <summary>Screenshot defaults.</summary>
public sealed record ScreenshotSettings
{
    public const int MaxDelaySeconds = 10;

    public ScreenshotFormat Format { get; init; } = ScreenshotFormat.Png;

    public int JpegQuality { get; init; } = 92;

    public int DelaySeconds { get; init; }

    public bool CopyToClipboard { get; init; } = true;

    public bool IncludeCursor { get; init; }
}

/// <summary>Shape of the webcam overlay.</summary>
public enum WebcamShape
{
    Circle,
    RoundedRectangle,
}

/// <summary>On-screen overlays that appear in screen recordings.</summary>
public sealed record OverlaySettings
{
    public const int MinWebcamSize = 120;
    public const int MaxWebcamSize = 720;

    public bool HighlightCursor { get; init; }

    public bool ShowClicks { get; init; } = true;

    public string? WebcamDeviceId { get; init; }

    public WebcamShape WebcamShape { get; init; } = WebcamShape.Circle;

    /// <summary>Width of the webcam overlay in device-independent pixels.</summary>
    public int WebcamSize { get; init; } = 240;
}

/// <summary>Audio capture defaults.</summary>
public sealed record AudioSettings
{
    /// <summary>AAC bitrates the Windows encoder accepts for 48 kHz stereo.</summary>
    public static IReadOnlyList<int> SupportedBitratesKbps { get; } = [96, 128, 160, 192];

    /// <summary>Highest volume factor (200%).</summary>
    public const double MaxVolume = 2.0;

    /// <summary>Record what the PC plays (loopback).</summary>
    public bool RecordSystemAudio { get; init; } = true;

    /// <summary>Output device to capture; null follows the Windows default.</summary>
    public string? SystemDeviceId { get; init; }

    /// <summary>System sound gain, 0 to <see cref="MaxVolume"/>.</summary>
    public double SystemVolume { get; init; } = 1.0;

    /// <summary>Record a microphone.</summary>
    public bool RecordMicrophone { get; init; }

    /// <summary>Input device to capture; null follows the Windows default.</summary>
    public string? MicrophoneDeviceId { get; init; }

    /// <summary>Microphone gain, 0 to <see cref="MaxVolume"/>.</summary>
    public double MicrophoneVolume { get; init; } = 1.0;

    /// <summary>AAC bitrate.</summary>
    public int BitrateKbps { get; init; } = 192;

    /// <summary>Clamps a gain to 0..<see cref="MaxVolume"/>, treating NaN as 1.</summary>
    public static double ClampVolume(double volume) => double.IsNaN(volume) ? 1.0 : Math.Clamp(volume, 0, MaxVolume);
}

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

    /// <summary>
    /// Write fragmented MP4, which stays playable up to the last few seconds if the PC or app crashes.
    /// Some older editors do not open fragmented MP4; turn this off for those.
    /// </summary>
    public bool CrashSafeFiles { get; init; } = true;

    /// <summary>Minimizes the main window while recording, so it is not in the way (restored when recording ends).</summary>
    public bool MinimizeWhileRecording { get; init; } = true;
}

/// <summary>Updater behaviour.</summary>
public sealed record UpdateSettings
{
    public bool CheckAutomatically { get; init; } = true;

    public UpdateChannel Channel { get; init; } = UpdateChannel.Stable;
}
