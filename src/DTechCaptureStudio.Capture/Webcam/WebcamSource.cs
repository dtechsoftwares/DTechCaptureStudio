using DTechCaptureStudio.Platform.Windows.Media;
using Microsoft.Extensions.Logging;
using SharpGen.Runtime;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Capture.Webcam;

/// <summary>A camera Windows can open.</summary>
public sealed record WebcamInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One camera frame as top-down BGRA pixels.</summary>
public sealed record WebcamFrame(int Width, int Height, byte[] Pixels)
{
    public int Stride => Width * 4;
}

/// <summary>
/// Reads a camera with the Media Foundation source reader, letting Windows convert whatever the camera sends
/// (MJPEG, YUY2, NV12) to 32-bit RGB. Frames arrive on a background thread through <see cref="FrameArrived"/>.
/// </summary>
public sealed partial class WebcamSource : IDisposable
{
    private const int FirstVideoStream = unchecked((int)0xFFFFFFFC);

    private readonly ILogger _logger;
    private readonly IDisposable _mfLease;
    private readonly IMFMediaSource _mediaSource;
    private readonly IMFSourceReader _reader;
    private readonly int _stride;
    private Thread? _thread;
    private volatile bool _stop;

    private WebcamSource(IDisposable lease, IMFMediaSource source, IMFSourceReader reader, int width, int height, int stride, ILogger logger)
    {
        _mfLease = lease;
        _mediaSource = source;
        _reader = reader;
        Width = width;
        Height = height;
        _stride = stride;
        _logger = logger;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Raised for each frame on the camera thread.</summary>
    public event EventHandler<WebcamFrame>? FrameArrived;

    /// <summary>Raised once if the camera stops delivering (unplugged or taken by another app).</summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>Cameras connected now.</summary>
    public static IReadOnlyList<WebcamInfo> ListCameras()
    {
        using var lease = MediaFoundationRuntime.Acquire();
        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(CaptureDeviceAttributeKeys.SourceType, CaptureDeviceAttributeKeys.SourceTypeVidcap);
        using var devices = MediaFactory.MFEnumDeviceSources(attributes);
        var list = new List<WebcamInfo>();
        foreach (var device in devices)
        {
            string? name = device.GetAllocatedString(CaptureDeviceAttributeKeys.FriendlyName);
            string? id = device.GetAllocatedString(CaptureDeviceAttributeKeys.SourceTypeVidcapSymbolicLink);
            if (id is not null)
            {
                list.Add(new WebcamInfo(id, name ?? "Camera"));
            }
        }

        return list;
    }

    /// <summary>Opens a camera (or the first one when <paramref name="id"/> is null) at its default resolution.</summary>
    public static WebcamSource Open(string? id, ILogger logger)
    {
        var lease = MediaFoundationRuntime.Acquire();
        IMFMediaSource? mediaSource = null;
        try
        {
            using var attributes = MediaFactory.MFCreateAttributes(1);
            attributes.Set(CaptureDeviceAttributeKeys.SourceType, CaptureDeviceAttributeKeys.SourceTypeVidcap);
            using (var devices = MediaFactory.MFEnumDeviceSources(attributes))
            {
                var device = devices.FirstOrDefault(d => id is null || d.GetAllocatedString(CaptureDeviceAttributeKeys.SourceTypeVidcapSymbolicLink) == id)
                    ?? throw new InvalidOperationException(id is null ? "No camera is connected." : "The selected camera is no longer connected.");
                mediaSource = device.ActivateObject<IMFMediaSource>();
            }

            using var readerAttributes = MediaFactory.MFCreateAttributes(1);
            readerAttributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u);
            var reader = MediaFactory.MFCreateSourceReaderFromMediaSource(mediaSource, readerAttributes);
            using (var type = MediaFactory.MFCreateMediaType())
            {
                type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
                type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
                reader.SetCurrentMediaType(FirstVideoStream, type);
            }

            using var current = reader.GetCurrentMediaType(FirstVideoStream);
            ulong size = current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            int width = (int)(size >> 32);
            int height = (int)(size & 0xFFFFFFFF);
            int stride = width * 4;
            try
            {
                stride = unchecked((int)current.GetUInt32(MediaTypeAttributeKeys.DefaultStride));
            }
            catch (SharpGenException)
            {
                // No stride attribute: RGB32 from the video processor is top-down with no padding.
            }

            LogOpened(logger, width, height);
            return new WebcamSource(lease, mediaSource, reader, width, height, stride, logger);
        }
        catch
        {
            mediaSource?.Dispose();
            lease.Dispose();
            throw;
        }
    }

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Webcam" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(TimeSpan.FromSeconds(2));
        _reader.Dispose();
        // Releasing the source reader already shuts the media source down (the reader owns it by default);
        // a second Shutdown returns MF_E_SHUTDOWN.
        _mediaSource.Dispose();
        _mfLease.Dispose();
    }

    private void Run()
    {
        try
        {
            while (!_stop)
            {
                using var sample = _reader.ReadSample(FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
                if ((flags & SourceReaderFlag.EndOfStream) != 0 || (flags & SourceReaderFlag.Error) != 0)
                {
                    throw new InvalidOperationException("The camera stopped sending video.");
                }

                if (sample is null)
                {
                    continue;
                }

                FrameArrived?.Invoke(this, Copy(sample));
            }
        }
        catch (Exception ex) when (ex is SharpGenException or InvalidOperationException)
        {
            if (!_stop)
            {
                LogFailed(_logger, ex);
                Failed?.Invoke(this, ex);
            }
        }
    }

    private unsafe WebcamFrame Copy(IMFSample sample)
    {
        using var buffer = sample.ConvertToContiguousBuffer();
        buffer.Lock(out nint data, out _, out int length);
        try
        {
            int rowBytes = Width * 4;
            var pixels = new byte[rowBytes * Height];
            int absStride = Math.Abs(_stride);
            for (int y = 0; y < Height; y++)
            {
                // A negative stride means the image is stored bottom-up.
                int sourceRow = _stride < 0 ? Height - 1 - y : y;
                long offset = (long)sourceRow * absStride;
                if (offset + rowBytes > length)
                {
                    break;
                }

                new ReadOnlySpan<byte>((byte*)data + offset, rowBytes).CopyTo(pixels.AsSpan(y * rowBytes));
            }

            // RGB32 has an undefined alpha byte; make every pixel opaque.
            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 0xFF;
            }

            return new WebcamFrame(Width, Height, pixels);
        }
        finally
        {
            buffer.Unlock();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Camera opened at {Width}x{Height}")]
    private static partial void LogOpened(ILogger logger, int width, int height);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Camera stopped")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
