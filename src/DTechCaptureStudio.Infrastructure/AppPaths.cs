using DTechCaptureStudio.Core.Abstractions;

namespace DTechCaptureStudio.Infrastructure;

/// <summary>
/// Default folder layout:
/// <list type="bullet">
/// <item>%LOCALAPPDATA%\DTechCaptureStudio\ for settings.json, capture-studio.db, logs\ and temp\</item>
/// <item>Videos\DTech Capture Studio\ for recordings</item>
/// <item>Pictures\DTech Capture Studio\ for screenshots</item>
/// </list>
/// </summary>
public sealed class AppPaths : IAppPaths
{
    /// <summary>Folder name used under the user's local application data, Videos and Pictures folders.</summary>
    public const string AppFolderName = "DTechCaptureStudio";

    private const string MediaFolderName = "DTech Capture Studio";

    /// <summary>Creates the default layout for the current user.</summary>
    public AppPaths()
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName),
            Path.Combine(GetFolderOrFallback(Environment.SpecialFolder.MyVideos), MediaFolderName),
            Path.Combine(GetFolderOrFallback(Environment.SpecialFolder.MyPictures), MediaFolderName))
    {
    }

    /// <summary>Creates a layout rooted at explicit folders (used by tests and portable mode).</summary>
    public AppPaths(string dataFolder, string recordingsFolder, string screenshotsFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordingsFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(screenshotsFolder);

        DataFolder = Path.GetFullPath(dataFolder);
        DefaultRecordingsFolder = Path.GetFullPath(recordingsFolder);
        DefaultScreenshotsFolder = Path.GetFullPath(screenshotsFolder);
    }

    /// <inheritdoc />
    public string DataFolder { get; }

    /// <inheritdoc />
    public string LogsFolder => Path.Combine(DataFolder, "logs");

    /// <inheritdoc />
    public string TempFolder => Path.Combine(DataFolder, "temp");

    /// <inheritdoc />
    public string ThumbnailsFolder => Path.Combine(DataFolder, "thumbnails");

    /// <inheritdoc />
    public string SettingsFilePath => Path.Combine(DataFolder, "settings.json");

    /// <inheritdoc />
    public string DatabaseFilePath => Path.Combine(DataFolder, "capture-studio.db");

    /// <inheritdoc />
    public string DefaultRecordingsFolder { get; }

    /// <inheritdoc />
    public string DefaultScreenshotsFolder { get; }

    /// <summary>Creates the data, log and temp folders if they do not exist.</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataFolder);
        Directory.CreateDirectory(LogsFolder);
        Directory.CreateDirectory(TempFolder);
    }

    private static string GetFolderOrFallback(Environment.SpecialFolder folder)
    {
        string path = Environment.GetFolderPath(folder);
        return string.IsNullOrEmpty(path)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : path;
    }
}
