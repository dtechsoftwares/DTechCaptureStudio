using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>Pixel layout of a frame texture.</summary>
public enum VideoPixelFormat
{
    /// <summary>8-bit BGRA, the normal SDR desktop format.</summary>
    Bgra8,

    /// <summary>16-bit float RGBA (scRGB), delivered for HDR displays.</summary>
    Rgba16Float,
}

/// <summary>
/// A captured frame that lives on the GPU. The texture belongs to a pool owned by the capture source;
/// disposing the frame returns it. Consumers must dispose every frame they read, and must not keep the
/// native pointer after disposing.
/// </summary>
public sealed class VideoFrame : IDisposable
{
    private Action<VideoFrame>? _release;

    public VideoFrame(nint nativeTexture, Resolution size, VideoPixelFormat format, long timestamp, Action<VideoFrame>? release)
    {
        if (nativeTexture == 0)
        {
            throw new ArgumentException("Texture pointer must not be null.", nameof(nativeTexture));
        }

        NativeTexture = nativeTexture;
        Size = size;
        Format = format;
        Timestamp = timestamp;
        _release = release;
    }

    /// <summary>The ID3D11Texture2D pointer. Valid until the frame is disposed.</summary>
    public nint NativeTexture { get; }

    /// <summary>Frame size in pixels.</summary>
    public Resolution Size { get; }

    /// <summary>Pixel format of the texture.</summary>
    public VideoPixelFormat Format { get; }

    /// <summary>Capture time on the <see cref="IMediaClock"/>, in 100 ns ticks.</summary>
    public long Timestamp { get; }

    /// <summary>True once the frame was returned to its pool.</summary>
    public bool IsDisposed => _release is null;

    /// <summary>Returns the texture to its pool. Safe to call more than once.</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(this);
}
