using DTechCaptureStudio.Platform.Windows.Media;
using SharpGen.Runtime;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Encoding;

/// <summary>Facts read from a video file's headers.</summary>
public sealed record VideoFileInfo(TimeSpan Duration, int Width, int Height, double FramesPerSecond, string VideoCodec, string? AudioCodec);

/// <summary>A decoded picture: top-down BGRA rows with no padding, alpha opaque.</summary>
public sealed record DecodedFrame(int Width, int Height, byte[] Pixels)
{
    public int Stride => Width * 4;
}

/// <summary>
/// Reads metadata and single frames from video files with the Media Foundation source reader, so any format
/// Windows can play (MP4 with H.264 or HEVC, and others with the right codecs installed) works.
/// </summary>
public static class VideoFileReader
{
    /// <summary>Reads duration, size, frame rate and codecs. Throws <see cref="InvalidDataException"/> for files with no video.</summary>
    public static VideoFileInfo Probe(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var lease = MediaFoundationRuntime.Acquire();
        using var reader = Open(path, videoProcessing: false);
        long duration = 0;
        try
        {
            object? value = reader.GetPresentationAttribute(SourceReaderIndex.MediaSource, PresentationDescriptionAttributeKeys.Duration).Value;
            duration = value switch { ulong u => (long)u, long l => l, _ => 0 };
        }
        catch (SharpGenException)
        {
            // Unknown duration (for example an unfinished file): reported as zero.
        }

        IMFMediaType video;
        try
        {
            video = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        }
        catch (SharpGenException ex)
        {
            throw new InvalidDataException("The file has no video track.", ex);
        }

        using (video)
        {
            ulong size = video.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            double fps = 0;
            try
            {
                ulong rate = video.GetUInt64(MediaTypeAttributeKeys.FrameRate);
                uint num = (uint)(rate >> 32);
                uint den = (uint)rate;
                fps = den == 0 ? 0 : Math.Round((double)num / den, 3);
            }
            catch (SharpGenException)
            {
                // No frame rate in the header.
            }

            return new VideoFileInfo(
                TimeSpan.FromTicks(duration), (int)(size >> 32), (int)(size & 0xFFFFFFFF), fps,
                CodecName(video.GetGUID(MediaTypeAttributeKeys.Subtype)), AudioCodecName(reader));
        }
    }

    /// <summary>
    /// Decodes the frame at or just after <paramref name="position"/>, scaled down to at most
    /// <paramref name="maxWidth"/> pixels wide. Returns null when the file has no frame there.
    /// </summary>
    public static unsafe DecodedFrame? ReadFrame(string path, TimeSpan position, int maxWidth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWidth, 16);
        using var lease = MediaFoundationRuntime.Acquire();
        using var reader = Open(path, videoProcessing: true);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using (var type = MediaFactory.MFCreateMediaType())
        {
            type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
            reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);
        }

        int width, height, stride;
        using (var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream))
        {
            ulong size = current.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            width = (int)(size >> 32);
            height = (int)(size & 0xFFFFFFFF);
            stride = width * 4;
            try
            {
                stride = unchecked((int)current.GetUInt32(MediaTypeAttributeKeys.DefaultStride));
            }
            catch (SharpGenException)
            {
                // Top-down with no padding.
            }
        }

        if (position > TimeSpan.Zero)
        {
            reader.SetCurrentPosition(position.Ticks);
        }

        // Seeking lands on the key frame before the position; read forward until the wanted time.
        for (int attempts = 0; attempts < 600; attempts++)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out long timestamp);
            if ((flags & (SourceReaderFlag.EndOfStream | SourceReaderFlag.Error)) != 0)
            {
                return null;
            }

            if (sample is null || timestamp < position.Ticks)
            {
                continue;
            }

            using var buffer = sample.ConvertToContiguousBuffer();
            buffer.Lock(out nint data, out _, out int length);
            try
            {
                return Scale(new ReadOnlySpan<byte>((void*)data, length), width, height, stride, maxWidth);
            }
            finally
            {
                buffer.Unlock();
            }
        }

        return null;
    }

    /// <summary>Nearest-neighbour downscale with a box filter on each output pixel.</summary>
    internal static DecodedFrame Scale(ReadOnlySpan<byte> source, int width, int height, int stride, int maxWidth)
    {
        int outW = Math.Min(width, maxWidth);
        int outH = Math.Max(1, (int)Math.Round(height * (outW / (double)width)));
        var pixels = new byte[outW * outH * 4];
        int absStride = Math.Abs(stride);
        for (int y = 0; y < outH; y++)
        {
            int y0 = y * height / outH;
            int y1 = Math.Max(y0 + 1, (y + 1) * height / outH);
            for (int x = 0; x < outW; x++)
            {
                int x0 = x * width / outW;
                int x1 = Math.Max(x0 + 1, (x + 1) * width / outW);
                int b = 0, g = 0, r = 0, n = 0;
                for (int sy = y0; sy < y1; sy++)
                {
                    int row = stride < 0 ? height - 1 - sy : sy;
                    int rowStart = row * absStride;
                    for (int sx = x0; sx < x1; sx++)
                    {
                        int i = rowStart + (sx * 4);
                        if (i + 3 >= source.Length)
                        {
                            continue;
                        }

                        b += source[i];
                        g += source[i + 1];
                        r += source[i + 2];
                        n++;
                    }
                }

                int o = ((y * outW) + x) * 4;
                if (n > 0)
                {
                    pixels[o] = (byte)(b / n);
                    pixels[o + 1] = (byte)(g / n);
                    pixels[o + 2] = (byte)(r / n);
                }

                pixels[o + 3] = 0xFF;
            }
        }

        return new DecodedFrame(outW, outH, pixels);
    }

    private static IMFSourceReader Open(string path, bool videoProcessing)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The video file was not found.", path);
        }

        using var attributes = MediaFactory.MFCreateAttributes(1);
        if (videoProcessing)
        {
            attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u);
        }

        try
        {
            return MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        }
        catch (SharpGenException ex)
        {
            throw new InvalidDataException("Windows cannot read this video file. It may be damaged or use an unsupported format.", ex);
        }
    }

    private static string? AudioCodecName(IMFSourceReader reader)
    {
        try
        {
            using var audio = reader.GetNativeMediaType(SourceReaderIndex.FirstAudioStream, 0);
            var subtype = audio.GetGUID(MediaTypeAttributeKeys.Subtype);
            return subtype == AudioFormatGuids.Aac ? "AAC"
                : subtype == AudioFormatGuids.Mp3 ? "MP3"
                : subtype == AudioFormatGuids.Pcm || subtype == AudioFormatGuids.Float ? "PCM"
                : "Other";
        }
        catch (SharpGenException)
        {
            return null;
        }
    }

    private static string CodecName(Guid subtype) =>
        subtype == MediaGuids.H264 ? "H.264"
        : subtype == MediaGuids.Hevc ? "HEVC"
        : subtype == VideoFormatGuids.FromFourCC(new Vortice.FourCC("AV01")) ? "AV1"
        : subtype == VideoFormatGuids.FromFourCC(new Vortice.FourCC("VP90")) ? "VP9"
        : "Other";
}
