using DTechCaptureStudio.Infrastructure;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Recording;

/// <summary>Starts recordings, names their files and adds finished ones to the library. One recording at a time.</summary>
public interface IRecordingService
{
    /// <summary>The recording in progress, if any.</summary>
    RecordingSession? Current { get; }

    /// <summary>Raised when a recording has ended and its library entry is saved.</summary>
    event EventHandler<RecordingResult>? Completed;

    /// <summary>Raised after a recording has started.</summary>
    event EventHandler<RecordingSession>? Started;

    /// <summary>Starts a recording. Throws with a user-readable message when it cannot start.</summary>
    Task<RecordingSession> StartAsync(RecordingRequest request, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IRecordingService" />
public sealed partial class RecordingService(
    ICaptureSourceFactory captureFactory,
    GraphicsDevice graphics,
    IMediaClock clock,
    ISettingsService settings,
    IAppPaths paths,
    IRecordingRepository library,
    ILoggerFactory loggerFactory,
    RecordingJournal? journal = null) : IRecordingService, IDisposable
{
    private readonly ILogger<RecordingService> _logger = loggerFactory.CreateLogger<RecordingService>();
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <inheritdoc />
    public RecordingSession? Current { get; private set; }

    /// <inheritdoc />
    public event EventHandler<RecordingResult>? Completed;

    /// <inheritdoc />
    public event EventHandler<RecordingSession>? Started;

    /// <inheritdoc />
    public async Task<RecordingSession> StartAsync(RecordingRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Current is not null)
            {
                throw new InvalidOperationException("A recording is already running.");
            }

            var current = settings.Current;
            string folder = current.Storage.RecordingsFolder ?? paths.DefaultRecordingsFolder;
            Directory.CreateDirectory(folder);
            EnsureFreeSpace(folder);

            var source = captureFactory.Create(request.Target, request.Capture);
            var session = new RecordingSession(
                source, graphics, clock,
                captureSize => Plan(request, captureSize, folder, current.Recording.FileNamePattern, current.Recording.CrashSafeFiles),
                loggerFactory, request.Audio);
            try
            {
                await session.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await session.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            Current = session;
            var size = session.Settings!.OutputSize;
            journal?.Begin(new JournalEntry(session.FilePath, session.StartedAt, size.Width, size.Height, session.Settings.FramesPerSecond,
                session.Settings.Codec.ToString(), session.HasAudio));
            _ = WatchAsync(session, request);
            Started?.Invoke(this, session);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    /// <summary>Output size for a capture: the preset's size fitted to the capture, never upscaled, even.</summary>
    public static Resolution OutputSizeFor(ResolutionPreset preset, Resolution captureSize)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return preset.Resolve(captureSize).MakeEven();
    }

    private static RecordingPlan Plan(RecordingRequest request, Resolution captureSize, string folder, string pattern, bool fragmented)
    {
        var output = OutputSizeFor(request.Resolution, captureSize);
        var encoder = VideoEncoderSettings.FromPreset(request.Quality, output, request.FramesPerSecond, request.Codec);
        string baseName = RecordingFileNamer.BuildBaseName(
            pattern, new FileNameContext(DateTimeOffset.Now, request.Target.ModeName, output, request.FramesPerSecond));
        return new RecordingPlan(encoder, RecordingFileNamer.GetUniquePath(folder, baseName, ".mp4"), fragmented);
    }

    private static void EnsureFreeSpace(string folder)
    {
        string? root = Path.GetPathRoot(Path.GetFullPath(folder));
        if (string.IsNullOrEmpty(root))
        {
            return;
        }

        long free = new DriveInfo(root).AvailableFreeSpace;
        if (free < RecordingSession.MinimumFreeBytes * 2)
        {
            throw new IOException($"Only {free / (1024 * 1024)} MB is free on {root}. Free up space or choose another recordings folder in Settings.");
        }
    }

    private async Task WatchAsync(RecordingSession session, RecordingRequest request)
    {
        var reason = await session.Completion.ConfigureAwait(false);
        var progress = session.GetProgress();
        var status = session.State == RecordingState.Failed
            ? RecordingStatus.Failed
            : reason == RecordingStopReason.UserStopped ? RecordingStatus.Completed : RecordingStatus.Interrupted;
        var encoder = session.Settings!;
        var entry = new RecordingEntry(
            0, session.FilePath, Path.GetFileNameWithoutExtension(session.FilePath), session.StartedAt,
            progress.Duration, encoder.OutputSize.Width, encoder.OutputSize.Height, encoder.FramesPerSecond,
            "mp4", encoder.Codec.ToString(), session.HasAudio ? "AAC" : null, progress.FileSizeBytes, null, status);
        var error = session.Error;

        try
        {
            if (error is NoPictureException && File.Exists(session.FilePath))
            {
                // Nothing was recorded. An empty file the app just created is removed; any other file is kept but
                // not listed as a video, because no player can open it.
                if (new FileInfo(session.FilePath).Length == 0)
                {
                    File.Delete(session.FilePath);
                }
            }
            else if (File.Exists(session.FilePath))
            {
                entry = await library.AddOrUpdateAsync(entry).ConfigureAwait(false);
                LogSaved(session.FilePath, status, request.Target.ModeName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            // The video file itself is safe; only the library entry is missing.
            LogLibraryFailed(ex, session.FilePath);
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
            journal?.End();
            Current = null;
        }

        Completed?.Invoke(this, new RecordingResult(entry, reason, error, progress.FramesMissed));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved {Path} to the library ({Status}, {Mode})")]
    private partial void LogSaved(string path, RecordingStatus status, string mode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not add {Path} to the library")]
    private partial void LogLibraryFailed(Exception exception, string path);
}
