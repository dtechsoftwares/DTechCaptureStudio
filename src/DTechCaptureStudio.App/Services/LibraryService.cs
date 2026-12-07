using System.Windows.Media;
using System.Windows.Media.Imaging;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Platform.Windows.Interop;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>Result of renaming or deleting a recording: null error means success.</summary>
public sealed record LibraryActionResult(RecordingEntry? Entry, string? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Library operations that touch both the database and the files: import, thumbnails, rename and delete.
/// Files are only deleted when the caller passes the user's explicit choice, and then go to the Recycle Bin.
/// </summary>
public sealed partial class LibraryService(
    IRecordingRepository repository, ISettingsService settings, IAppPaths paths, ILogger<LibraryService> logger)
{
    private const int ThumbnailWidth = 320;

    /// <summary>File types the importer recognizes.</summary>
    public static IReadOnlyList<string> VideoExtensions { get; } = [".mp4", ".m4v", ".mov", ".mkv", ".wmv", ".avi"];

    /// <summary>All entries, newest first.</summary>
    public Task<IReadOnlyList<RecordingEntry>> GetAllAsync(CancellationToken cancellationToken = default) =>
        repository.GetAllAsync(cancellationToken);

    /// <summary>The folder recordings are saved to now.</summary>
    public string RecordingsFolder => settings.Current.Storage.RecordingsFolder ?? paths.DefaultRecordingsFolder;

    /// <summary>
    /// Adds videos in <paramref name="folder"/> (not subfolders) that the library does not know yet. Files
    /// Windows cannot read are skipped and counted. Returns (added, skipped).
    /// </summary>
    public async Task<(int Added, int Skipped)> ImportFolderAsync(string folder, CancellationToken cancellationToken = default) =>
        await ImportFolderAsync(folder, null, cancellationToken).ConfigureAwait(false);

    /// <summary>As above, but never touches <paramref name="skipFile"/> (the file being recorded right now).</summary>
    public async Task<(int Added, int Skipped)> ImportFolderAsync(string folder, string? skipFile, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(folder))
        {
            return (0, 0);
        }

        var known = (await repository.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Select(e => e.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0, skipped = 0;
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!VideoExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) || known.Contains(Path.GetFullPath(file))
                || (skipFile is not null && string.Equals(Path.GetFullPath(file), Path.GetFullPath(skipFile), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            try
            {
                var info = await Task.Run(() => VideoFileReader.Probe(file), cancellationToken).ConfigureAwait(false);
                if (info.Width <= 0 || info.Height <= 0)
                {
                    skipped++;
                    continue;
                }

                var fileInfo = new FileInfo(file);
                await repository.AddOrUpdateAsync(new RecordingEntry(
                    0, fileInfo.FullName, Path.GetFileNameWithoutExtension(file), new DateTimeOffset(fileInfo.CreationTimeUtc, TimeSpan.Zero),
                    info.Duration, info.Width, info.Height, info.FramesPerSecond > 0 ? info.FramesPerSecond : 30,
                    fileInfo.Extension.TrimStart('.').ToUpperInvariant(), info.VideoCodec, info.AudioCodec, fileInfo.Length, null,
                    RecordingStatus.Completed), cancellationToken).ConfigureAwait(false);
                added++;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
                                       or SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.COMException)
            {
                LogImportSkipped(ex, file);
                skipped++;
            }
        }

        return (added, skipped);
    }

    /// <summary>Adds one video file (for example an export) to the library, reading its details from the file.</summary>
    public async Task<RecordingEntry> AddFileAsync(string file, CancellationToken cancellationToken = default)
    {
        var info = await Task.Run(() => VideoFileReader.Probe(file), cancellationToken).ConfigureAwait(false);
        var fileInfo = new FileInfo(file);
        return await repository.AddOrUpdateAsync(new RecordingEntry(
            0, fileInfo.FullName, Path.GetFileNameWithoutExtension(file), DateTimeOffset.UtcNow,
            info.Duration, info.Width, info.Height, info.FramesPerSecond > 0 ? info.FramesPerSecond : 30,
            fileInfo.Extension.TrimStart('.').ToUpperInvariant(), info.VideoCodec, info.AudioCodec, fileInfo.Length, null,
            RecordingStatus.Completed), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the entry's thumbnail, creating it from a frame about a tenth of the way in if needed. Returns
    /// null when the video cannot be decoded; the reason is logged.
    /// </summary>
    public async Task<string?> EnsureThumbnailAsync(RecordingEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.ThumbnailPath is { } existing && File.Exists(existing))
        {
            return existing;
        }

        if (!File.Exists(entry.FilePath))
        {
            return null;
        }

        string path = Path.Combine(paths.ThumbnailsFolder, $"{entry.Id}.jpg");
        try
        {
            await Task.Run(() =>
            {
                var at = TimeSpan.FromTicks(Math.Min(entry.Duration.Ticks / 10, TimeSpan.FromSeconds(5).Ticks));
                var frame = VideoFileReader.ReadFrame(entry.FilePath, at, ThumbnailWidth)
                            ?? VideoFileReader.ReadFrame(entry.FilePath, TimeSpan.Zero, ThumbnailWidth)
                            ?? throw new InvalidDataException("The video has no frames.");
                var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null, frame.Pixels, frame.Stride);
                var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(paths.ThumbnailsFolder);
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
                encoder.Save(stream);
            }, cancellationToken).ConfigureAwait(false);
            await repository.UpdateThumbnailAsync(entry.Id, path, cancellationToken).ConfigureAwait(false);
            return path;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or FileNotFoundException
                                   or SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.COMException)
        {
            LogThumbnailFailed(ex, entry.FilePath);
            return null;
        }
    }

    /// <summary>Renames the video file (keeping folder and extension) and its library entry.</summary>
    public async Task<LibraryActionResult> RenameAsync(RecordingEntry entry, string newName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (LibraryFileNames.Validate(newName) is { } problem)
        {
            return new(null, problem);
        }

        string target = LibraryFileNames.RenamedPath(entry.FilePath, newName);
        string title = newName.Trim();
        if (string.Equals(target, entry.FilePath, StringComparison.Ordinal))
        {
            return new(entry, null);
        }

        bool caseOnly = string.Equals(target, entry.FilePath, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && File.Exists(target))
        {
            return new(null, "A file with that name already exists in the folder.");
        }

        if (!File.Exists(entry.FilePath))
        {
            return new(null, "The video file is missing, so it cannot be renamed.");
        }

        try
        {
            File.Move(entry.FilePath, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogRenameFailed(ex, entry.FilePath);
            return new(null, $"The file could not be renamed: {ex.Message}");
        }

        if (!await repository.UpdatePathAsync(entry.Id, target, title, cancellationToken).ConfigureAwait(false))
        {
            // Keep file and library in step: put the file back.
            File.Move(target, entry.FilePath);
            return new(null, "The library already has a recording with that name.");
        }

        return new(entry with { FilePath = target, Title = title }, null);
    }

    /// <summary>
    /// Removes the entry from the library. Only when <paramref name="deleteFile"/> is true (the user chose it)
    /// is the video moved to the Recycle Bin.
    /// </summary>
    public async Task<LibraryActionResult> RemoveAsync(RecordingEntry entry, bool deleteFile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (deleteFile && File.Exists(entry.FilePath))
        {
            try
            {
                RecycleBin.Send(entry.FilePath);
                LogRecycled(entry.FilePath);
            }
            catch (IOException ex)
            {
                LogDeleteFailed(ex, entry.FilePath);
                return new(null, ex.Message);
            }
        }

        await repository.RemoveAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        if (entry.ThumbnailPath is { } thumb && File.Exists(thumb))
        {
            try
            {
                File.Delete(thumb);
            }
            catch (IOException ex)
            {
                // Only a cached image; it is harmless if it stays.
                LogThumbnailFailed(ex, thumb);
            }
        }

        return new(entry, null);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Path} while importing")]
    private partial void LogImportSkipped(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not make a thumbnail for {Path}")]
    private partial void LogThumbnailFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Renaming {Path} failed")]
    private partial void LogRenameFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Moved {Path} to the Recycle Bin at the user's request")]
    private partial void LogRecycled(string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Deleting {Path} failed")]
    private partial void LogDeleteFailed(Exception exception, string path);
}
