using DTechCaptureStudio.Audio;
using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using DTechCaptureStudio.Platform.Windows.Timing;
using Microsoft.Extensions.Logging;
using SharpGen.Runtime;
using Vortice.Direct3D11;

namespace DTechCaptureStudio.Recording;

/// <summary>
/// One recording: pulls GPU frames from a capture source and writes the latest one to the encoder at every
/// constant-frame-rate slot (repeating the previous image when the screen did not change). Runs on its own
/// high-priority thread; pause removes time from the output; stop finalizes the MP4.
/// </summary>
public sealed partial class RecordingSession : IAsyncDisposable
{
    /// <summary>Recording stops before the drive fills up completely.</summary>
    public const long MinimumFreeBytes = 500L * 1024 * 1024;

    private static readonly TimeSpan DiskCheckInterval = TimeSpan.FromSeconds(2);

    private readonly ICaptureSource _source;
    private readonly GraphicsDevice _graphics;
    private readonly IMediaClock _clock;
    private readonly Func<Resolution, RecordingPlan> _plan;
    private bool _fragmented;
    private readonly ILogger _logger;
    private readonly Func<string, long?> _freeSpace;
    private readonly TaskCompletionSource<RecordingStopReason> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Thread? _thread;
    private RecordingTimeline? _timeline;
    private readonly ILoggerFactory _loggerFactory;
    private readonly AudioRequest _audio;
    private Mp4VideoWriter? _writer;
    private AudioMixer? _mixer;
    private volatile bool _paused;
    private volatile bool _stopRequested;
    private RecordingStopReason _stopReason = RecordingStopReason.UserStopped;
    private Exception? _error;
    private long _fileSize;

    public RecordingSession(
        ICaptureSource source, GraphicsDevice graphics, IMediaClock clock, Func<Resolution, RecordingPlan> plan,
        ILoggerFactory loggerFactory, AudioRequest? audio = null, Func<string, long?>? freeSpace = null)
    {
        _source = source;
        _graphics = graphics;
        _clock = clock;
        _plan = plan;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<RecordingSession>();
        _audio = audio ?? AudioRequest.None;
        _freeSpace = freeSpace ?? DefaultFreeSpace;
        _source.Ended += OnCaptureEnded;
    }

    /// <summary>Output file; known once started.</summary>
    public string FilePath { get; private set; } = string.Empty;

    /// <summary>Encoder settings; known once started.</summary>
    public VideoEncoderSettings? Settings { get; private set; }

    /// <summary>Wall-clock time the recording began.</summary>
    public DateTimeOffset StartedAt { get; private set; }

    public RecordingState State { get; private set; } = RecordingState.Starting;

    /// <summary>Raised on the recording thread when the session ends for any reason.</summary>
    public event EventHandler? Ended;

    /// <summary>Starts capture and the encoder. Throws if either cannot start; nothing is left running then.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _source.StartAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var plan = _plan(_source.FrameSize);
            Settings = plan.Settings;
            FilePath = plan.FilePath;
            _fragmented = plan.Fragmented;
        }
        catch
        {
            await _source.StopAsync().ConfigureAwait(false);
            throw;
        }

        StartedAt = DateTimeOffset.Now;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(started)) { IsBackground = true, Name = "Recording", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        try
        {
            await started.Task.ConfigureAwait(false);
        }
        catch
        {
            await _source.StopAsync().ConfigureAwait(false);
            throw;
        }
    }

    public void Pause()
    {
        if (State == RecordingState.Recording)
        {
            _paused = true;
            _mixer?.Pause();
            State = RecordingState.Paused;
            LogPaused();
        }
    }

    public void Resume()
    {
        if (State == RecordingState.Paused)
        {
            _paused = false;
            _mixer?.Resume();
            State = RecordingState.Recording;
            LogResumed();
        }
    }

    /// <summary>Stops, finalizes the file and returns why the session ended.</summary>
    public async Task<RecordingStopReason> StopAsync()
    {
        RequestStop(RecordingStopReason.UserStopped);
        return await _finished.Task.ConfigureAwait(false);
    }

    /// <summary>Completes when the session has ended and the file is closed.</summary>
    public Task<RecordingStopReason> Completion => _finished.Task;

    public Exception? Error => _error;

    /// <summary>True when the file has an audio track.</summary>
    public bool HasAudio => _audio.HasAudio;

    /// <summary>Live audio levels; empty for video-only recordings.</summary>
    public IReadOnlyList<AudioLevel> GetAudioLevels() => _mixer?.GetLevels() ?? [];

    /// <summary>Mutes or unmutes one audio source while recording.</summary>
    public void SetAudioMuted(int sourceIndex, bool muted) => _mixer?.SetMuted(sourceIndex, muted);

    public RecordingProgress GetProgress()
    {
        var timeline = _timeline;
        return new RecordingProgress(
            State,
            timeline?.RecordedDuration ?? TimeSpan.Zero,
            timeline?.FramesWritten ?? 0,
            timeline?.MissedSlots ?? 0,
            _source.GetStatistics().FramesDropped,
            Interlocked.Read(ref _fileSize));
    }

    public async ValueTask DisposeAsync()
    {
        RequestStop(RecordingStopReason.UserStopped);
        if (_thread is not null)
        {
            await _finished.Task.ConfigureAwait(false);
        }

        _source.Ended -= OnCaptureEnded;
        await _source.DisposeAsync().ConfigureAwait(false);
    }

    private static long? DefaultFreeSpace(string path)
    {
        string? root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root))
        {
            return null;
        }

        try
        {
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private void RequestStop(RecordingStopReason reason, Exception? error = null)
    {
        if (_stopRequested)
        {
            return;
        }

        _stopReason = reason;
        _error ??= error;
        _stopRequested = true;
    }

    private void OnCaptureEnded(object? sender, CaptureEndedEventArgs e) => RequestStop(
        e.Reason switch
        {
            CaptureEndReason.TargetClosed => RecordingStopReason.TargetClosed,
            CaptureEndReason.Stopped => RecordingStopReason.UserStopped,
            _ => RecordingStopReason.CaptureFailed,
        },
        e.Error);

    private void Run(TaskCompletionSource started)
    {
        VideoFrame? latest = null;
        try
        {
            using var timer = new HighResolutionTimer();
            try
            {
                if (_audio.HasAudio)
                {
                    _mixer = new AudioMixer(_audio, _clock, _loggerFactory, (pcm, frame) => _writer!.WriteAudio(pcm.Span, frame));
                }

                _writer = new Mp4VideoWriter(
                    _graphics, FilePath, Settings!, _logger,
                    _audio.HasAudio ? new Mp4VideoWriter.AudioTrackSettings(AudioMixer.SampleRate, AudioMixer.Channels, _audio.BitrateKbps) : null,
                    _fragmented);
            }
            catch (Exception ex) when (ex is SharpGenException or IOException or UnauthorizedAccessException or NotSupportedException
                                       or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                LogFailed(ex);
                RequestStop(RecordingStopReason.EncoderFailed, ex);
                started.SetException(ex);
                return;
            }

            long start = _clock.Now;
            _timeline = new RecordingTimeline(Settings!.FramesPerSecond, start);
            _mixer?.Start(start);
            State = RecordingState.Recording;
            started.SetResult();
            LogStarted(FilePath);

            var lastDiskCheck = DateTime.UtcNow;
            var startedUtc = DateTime.UtcNow;
            while (!_stopRequested)
            {
                while (_source.Frames.TryRead(out var frame))
                {
                    latest?.Dispose();
                    latest = frame;
                }

                long now = _clock.Now;
                if (_timeline.TryTick(now, _paused, out long index) && latest is not null)
                {
                    WriteFrame(latest, index);
                }

                // Without a single picture the MP4 cannot be finished, so stop early with a clear reason
                // instead of recording sound into a file no player can open.
                if (latest is null && !_paused && DateTime.UtcNow - startedUtc > NoPictureTimeout)
                {
                    LogNoPicture(NoPictureTimeout.TotalSeconds);
                    RequestStop(RecordingStopReason.CaptureFailed, new NoPictureException(
                        $"No picture arrived from what you chose to record in {NoPictureTimeout.TotalSeconds:0} seconds. " +
                        "If it is a window, make sure it is open on screen and not minimized, or record the screen or a region instead."));
                    break;
                }

                if (DateTime.UtcNow - lastDiskCheck > DiskCheckInterval)
                {
                    lastDiskCheck = DateTime.UtcNow;
                    CheckDisk();
                }

                timer.Sleep(_timeline.TimeUntilNext(_clock.Now));
            }
        }
        catch (Exception ex) when (ex is SharpGenException or IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            LogFailed(ex);
            RequestStop(RecordingStopReason.EncoderFailed, ex);
        }
        finally
        {
            latest?.Dispose();
            Finish();
        }
    }

    /// <summary>How long to wait for the first picture before giving up.</summary>
    private static readonly TimeSpan NoPictureTimeout = TimeSpan.FromSeconds(5);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No frame arrived from the capture source within {Seconds} s; stopping")]
    private partial void LogNoPicture(double seconds);

    private void WriteFrame(VideoFrame frame, long index)
    {
        using var texture = new ID3D11Texture2D(frame.NativeTexture);
        texture.AddRef();
        _writer!.WriteFrame(texture, frame.Size, index);
    }

    private void CheckDisk()
    {
        try
        {
            Interlocked.Exchange(ref _fileSize, new FileInfo(FilePath).Length);
        }
        catch (IOException ex)
        {
            LogSizeUnavailable(ex);
        }

        long? free = _freeSpace(FilePath);
        if (free is { } bytes && bytes < MinimumFreeBytes)
        {
            LogLowDisk(bytes);
            RequestStop(RecordingStopReason.LowDiskSpace);
        }
    }

    private void Finish()
    {
        State = RecordingState.Stopping;
        _ = _source.StopAsync();
        try
        {
            _mixer?.Stop();
            if (_writer is { FramesWritten: 0 })
            {
                // Media Foundation cannot write an MP4 header without at least one video frame.
                _error ??= new NoPictureException("The recording has no picture, so the video file could not be finished.");
                _stopReason = RecordingStopReason.CaptureFailed;
            }
            else
            {
                _writer?.Finish();
            }

            State = _stopReason is RecordingStopReason.EncoderFailed or RecordingStopReason.CaptureFailed
                ? RecordingState.Failed
                : RecordingState.Completed;
        }
        catch (SharpGenException ex)
        {
            LogFinalizeFailed(ex);
            _error ??= ex;
            _stopReason = RecordingStopReason.EncoderFailed;
            State = RecordingState.Failed;
        }
        finally
        {
            _mixer?.Dispose();
            _writer?.Dispose();
            try
            {
                if (File.Exists(FilePath))
                {
                    Interlocked.Exchange(ref _fileSize, new FileInfo(FilePath).Length);
                }
            }
            catch (IOException ex)
            {
                LogSizeUnavailable(ex);
            }

            LogEnded(_stopReason, _timeline?.RecordedDuration ?? TimeSpan.Zero, _timeline?.MissedSlots ?? 0);
            _finished.TrySetResult(_stopReason);
            Ended?.Invoke(this, EventArgs.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Recording started: {Path}")]
    private partial void LogStarted(string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recording paused")]
    private partial void LogPaused();

    [LoggerMessage(Level = LogLevel.Information, Message = "Recording resumed")]
    private partial void LogResumed();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Low disk space ({FreeBytes} bytes free); stopping the recording")]
    private partial void LogLowDisk(long freeBytes);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not read the recording's file size")]
    private partial void LogSizeUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Recording failed")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Finalizing the MP4 failed")]
    private partial void LogFinalizeFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recording ended ({Reason}): {Duration}, {Missed} missed frame slots")]
    private partial void LogEnded(RecordingStopReason reason, TimeSpan duration, long missed);
}

/// <summary>The capture source never delivered a frame, so there is no video to save.</summary>
public sealed class NoPictureException(string message) : InvalidOperationException(message);
