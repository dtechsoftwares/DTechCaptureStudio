using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;

namespace DTechCaptureStudio.Recording;

/// <summary>Where a recording session is in its life.</summary>
public enum RecordingState
{
    Starting,
    Recording,
    Paused,
    Stopping,
    Completed,
    Failed,
}

/// <summary>Why a recording ended.</summary>
public enum RecordingStopReason
{
    UserStopped,
    TargetClosed,
    LowDiskSpace,
    CaptureFailed,
    EncoderFailed,
}

/// <summary>What the user asked to record.</summary>
/// <param name="Target">Monitor, window, region or desktop.</param>
/// <param name="Capture">Capture back end and options.</param>
/// <param name="Resolution">Output size rule; never upscales.</param>
/// <param name="FramesPerSecond">Constant output frame rate.</param>
/// <param name="Quality">Quality preset.</param>
/// <param name="Codec">H.264 or HEVC.</param>
/// <param name="Audio">System sound and microphone; null records video only.</param>
public sealed record RecordingRequest(
    CaptureTarget Target,
    CaptureOptions Capture,
    ResolutionPreset Resolution,
    int FramesPerSecond,
    RecordingQualityPreset Quality,
    VideoCodec Codec,
    DTechCaptureStudio.Core.Audio.AudioRequest? Audio = null);

/// <summary>Live numbers for the recording UI.</summary>
public sealed record RecordingProgress(
    RecordingState State,
    TimeSpan Duration,
    long FramesWritten,
    long FramesMissed,
    long CaptureDropped,
    long FileSizeBytes);

/// <summary>A finished recording.</summary>
public sealed record RecordingResult(RecordingEntry Entry, RecordingStopReason Reason, Exception? Error, long FramesMissed);

/// <summary>Output decided once the capture size is known.</summary>
public sealed record RecordingPlan(VideoEncoderSettings Settings, string FilePath, bool Fragmented = false);
