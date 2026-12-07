using System.Runtime.InteropServices;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Editing;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Platform.Windows.Graphics;
using DTechCaptureStudio.Platform.Windows.Media;
using Microsoft.Extensions.Logging;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Editor;

/// <summary>How far an export has got.</summary>
public readonly record struct ExportProgress(TimeSpan Done, TimeSpan Total)
{
    public double Fraction => Total <= TimeSpan.Zero ? 0 : Math.Clamp(Done.TotalSeconds / Total.TotalSeconds, 0, 1);
}

/// <summary>A finished export.</summary>
public sealed record ExportResult(string OutputPath, TimeSpan Duration, bool StreamCopied);

/// <summary>
/// Exports an <see cref="ExportPlan"/> to MP4. The normal path decodes the kept parts, crops on the CPU, then
/// scales and encodes on the GPU with the same encoder as recording. When only time is cut and the caller
/// allows it, the compressed streams are copied instead (fast, no quality loss, cuts land on key frames).
/// The output is written to a temporary file and only renamed into place when complete.
/// </summary>
public sealed partial class VideoExporter(GraphicsDevice graphics, ILogger<VideoExporter> logger)
{
    private const int AudioRate = 48000;
    private const int AudioChannels = 2;

    /// <summary>Runs the export. Throws <see cref="OperationCanceledException"/> when cancelled; nothing is left behind.</summary>
    public async Task<ExportResult> ExportAsync(ExportPlan plan, bool allowStreamCopy, IProgress<ExportProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var info = VideoFileReader.Probe(plan.SourcePath);
        var problems = plan.Validate(info.Width, info.Height);
        if (problems.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", problems), nameof(plan));
        }

        var sourceCodec = info.VideoCodec == "HEVC" ? VideoCodec.Hevc : VideoCodec.H264;
        bool copy = allowStreamCopy && info.VideoCodec is "H.264" or "HEVC" && plan.IsTimeOnly(info.Width, info.Height, sourceCodec);
        string partial = plan.OutputPath + ".partial";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(plan.OutputPath))!);
        DeleteQuietly(partial);
        LogStarted(plan.SourcePath, plan.OutputPath, copy);
        try
        {
            var duration = await Task.Run(
                () => copy
                    ? StreamCopy(plan, info, partial, progress, cancellationToken)
                    : Transcode(plan, info, partial, progress, cancellationToken),
                cancellationToken).ConfigureAwait(false);
            File.Move(partial, plan.OutputPath, overwrite: true);
            LogFinished(plan.OutputPath, duration);
            return new ExportResult(plan.OutputPath, duration, copy);
        }
        catch
        {
            DeleteQuietly(partial);
            throw;
        }
    }

    private TimeSpan Transcode(ExportPlan plan, VideoFileInfo info, string path, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        var crop = plan.Crop ?? new ScreenRect(0, 0, info.Width, info.Height);
        var cropSize = new Resolution(crop.Width, crop.Height);
        var outputSize = (plan.OutputSize ?? cropSize).MakeEven();
        var settings = VideoEncoderSettings.FromPreset(plan.Quality, outputSize, plan.FramesPerSecond, plan.Codec);
        bool withAudio = !plan.RemoveAudio && info.AudioCodec is not null;
        var total = TimeSpan.FromTicks(plan.Segments.Sum(s => s.Duration.Ticks));

        using var lease = MediaFoundationRuntime.Acquire();
        using var video = OpenVideoReader(plan.SourcePath, out int width, out int height, out int stride);
        using var audio = withAudio ? OpenAudioReader(plan.SourcePath) : null;
        using var writer = new Mp4VideoWriter(graphics, path, settings, logger,
            withAudio ? new Mp4VideoWriter.AudioTrackSettings(AudioRate, AudioChannels, 192) : null);
        using var texture = graphics.Device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)crop.Width,
            Height = (uint)crop.Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget,
        });
        var cropped = new byte[crop.Width * crop.Height * 4];

        long nextFrame = 0;
        long nextAudioFrame = 0;
        bool haveFrame = false;
        var offset = TimeSpan.Zero;
        foreach (var segment in plan.Segments)
        {
            // Video for this segment, converted to constant frame rate: each output slot shows the latest source frame.
            video.SetCurrentPosition(segment.Start.Ticks);
            long segmentEndSlot = FrameAt(offset + segment.Duration, plan.FramesPerSecond);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using var sample = video.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out long ts);
                if ((flags & SourceReaderFlag.Error) != 0)
                {
                    throw new InvalidDataException("The video could not be decoded.");
                }

                if ((flags & SourceReaderFlag.EndOfStream) != 0 || ts >= segment.End.Ticks)
                {
                    break;
                }

                if (sample is null || ts < segment.Start.Ticks)
                {
                    continue;
                }

                long slot = FrameAt(offset + TimeSpan.FromTicks(ts - segment.Start.Ticks), plan.FramesPerSecond);
                for (; haveFrame && nextFrame < slot && nextFrame < segmentEndSlot; nextFrame++)
                {
                    writer.WriteFrame(texture, cropSize, nextFrame);
                }

                CopyCrop(sample, width, height, stride, crop, cropped);
                using (graphics.EnterContext())
                {
                    graphics.Context.UpdateSubresource(cropped.AsSpan(), texture, 0, (uint)(crop.Width * 4), 0, null);
                }

                haveFrame = true;
                progress?.Report(new ExportProgress(offset + TimeSpan.FromTicks(ts - segment.Start.Ticks), total));
            }

            for (; haveFrame && nextFrame < segmentEndSlot; nextFrame++)
            {
                writer.WriteFrame(texture, cropSize, nextFrame);
            }

            if (audio is not null)
            {
                nextAudioFrame = WriteAudioSegment(audio, writer, segment, (long)Math.Round(offset.TotalSeconds * AudioRate), plan.Volume, ct);
            }

            offset += segment.Duration;
        }

        if (!haveFrame)
        {
            throw new InvalidDataException("No video frames were found in the kept parts.");
        }

        writer.Finish();
        progress?.Report(new ExportProgress(total, total));
        LogTranscoded(nextFrame, nextAudioFrame);
        return total;
    }

    private static long WriteAudioSegment(IMFSourceReader audio, Mp4VideoWriter writer, TimeRange segment, long firstFrame, double volume, CancellationToken ct)
    {
        audio.SetCurrentPosition(segment.Start.Ticks);
        long startSample = (long)Math.Round(segment.Start.TotalSeconds * AudioRate);
        long endSample = (long)Math.Round(segment.End.TotalSeconds * AudioRate);
        long written = 0;
        long limit = endSample - startSample;
        while (written < limit)
        {
            ct.ThrowIfCancellationRequested();
            using var sample = audio.ReadSample(SourceReaderIndex.FirstAudioStream, SourceReaderControlFlag.None, out _, out var flags, out long ts);
            if ((flags & (SourceReaderFlag.EndOfStream | SourceReaderFlag.Error)) != 0)
            {
                break;
            }

            if (sample is null)
            {
                continue;
            }

            short[] pcm = ReadPcm(sample);
            long sampleStart = (long)Math.Round(ts / (double)TimeSpan.TicksPerSecond * AudioRate);
            int frames = pcm.Length / AudioChannels;
            // Drop the part before the segment start and after its end.
            int skip = (int)Math.Clamp(startSample + written - sampleStart, 0, frames);
            int take = (int)Math.Min(frames - skip, limit - written);
            if (take <= 0)
            {
                continue;
            }

            var span = pcm.AsSpan(skip * AudioChannels, take * AudioChannels);
            if (Math.Abs(volume - 1.0) > 0.001)
            {
                for (int i = 0; i < span.Length; i++)
                {
                    span[i] = (short)Math.Clamp(span[i] * volume, short.MinValue, short.MaxValue);
                }
            }

            writer.WriteAudio(span, firstFrame + written);
            written += take;
        }

        return firstFrame + written;
    }

    private static TimeSpan StreamCopy(ExportPlan plan, VideoFileInfo info, string path, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        using var lease = MediaFoundationRuntime.Acquire();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(plan.SourcePath, null);
        bool hasAudio = info.AudioCodec is not null;
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        if (hasAudio)
        {
            reader.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);
        }

        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(TranscodeAttributeKeys.TranscodeContainertype, TranscodeContainerTypeGuids.Mpeg4);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(path, null, attributes);
        int videoOut, audioOut = -1;
        using (var videoType = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0))
        {
            videoOut = writer.AddStream(videoType);
            writer.SetInputMediaType(videoOut, videoType, null);
        }

        if (hasAudio)
        {
            using var audioType = reader.GetNativeMediaType(SourceReaderIndex.FirstAudioStream, 0);
            audioOut = writer.AddStream(audioType);
            writer.SetInputMediaType(audioOut, audioType, null);
        }

        writer.BeginWriting();
        var total = TimeSpan.FromTicks(plan.Segments.Sum(s => s.Duration.Ticks));
        long offset = 0;
        foreach (var segment in plan.Segments)
        {
            // Seeking lands on the key frame at or before the start; the segment begins there.
            reader.SetCurrentPosition(segment.Start.Ticks);
            long? baseTime = null;
            long lastEnd = segment.Start.Ticks;
            bool videoDone = false, audioDone = !hasAudio;
            while (!videoDone || !audioDone)
            {
                ct.ThrowIfCancellationRequested();
                using var sample = reader.ReadSample(SourceReaderIndex.AnyStream, SourceReaderControlFlag.None, out int stream, out var flags, out long ts);
                if ((flags & SourceReaderFlag.Error) != 0)
                {
                    throw new InvalidDataException("The video could not be read.");
                }

                if ((flags & SourceReaderFlag.EndOfStream) != 0 && stream < 0)
                {
                    break;
                }

                bool isVideo = IsVideoStream(reader, stream);
                if ((flags & SourceReaderFlag.EndOfStream) != 0 || (sample is not null && ts >= segment.End.Ticks))
                {
                    // This stream has reached the end of the segment (or of the file).
                    videoDone |= isVideo;
                    audioDone |= !isVideo;
                    continue;
                }

                if (sample is null)
                {
                    continue;
                }

                if (baseTime is null)
                {
                    if (!isVideo)
                    {
                        continue; // Start each segment on the video key frame.
                    }

                    baseTime = ts;
                }

                if (ts < baseTime.Value)
                {
                    continue;
                }

                long duration = sample.SampleDuration;
                sample.SampleTime = offset + (ts - baseTime.Value);
                writer.WriteSample(isVideo ? videoOut : audioOut, sample);
                lastEnd = Math.Max(lastEnd, ts + duration);
                if (isVideo)
                {
                    progress?.Report(new ExportProgress(TimeSpan.FromTicks(offset + (ts - baseTime.Value)), total));
                }
            }

            offset += Math.Max(0, Math.Min(lastEnd, segment.End.Ticks) - (baseTime ?? segment.Start.Ticks));
        }

        writer.Finalize();
        progress?.Report(new ExportProgress(total, total));
        return TimeSpan.FromTicks(offset);
    }

    private static bool IsVideoStream(IMFSourceReader reader, int stream)
    {
        using var type = reader.GetCurrentMediaType(stream);
        return type.GetGUID(MediaTypeAttributeKeys.MajorType) == MediaTypeGuids.Video;
    }

    private static IMFSourceReader OpenVideoReader(string path, out int width, out int height, out int stride)
    {
        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u);
        var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        try
        {
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
            using (var type = MediaFactory.MFCreateMediaType())
            {
                type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
                type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
                reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);
            }

            using var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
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

            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private static IMFSourceReader OpenAudioReader(string path)
    {
        var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        try
        {
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);
            using var type = MediaFactory.MFCreateMediaType();
            type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
            type.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Pcm);
            type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
            type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)AudioRate);
            type.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)AudioChannels);
            reader.SetCurrentMediaType(SourceReaderIndex.FirstAudioStream, type);
            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private static unsafe void CopyCrop(IMFSample sample, int width, int height, int stride, ScreenRect crop, byte[] target)
    {
        using var buffer = sample.ConvertToContiguousBuffer();
        buffer.Lock(out nint data, out _, out int length);
        try
        {
            int absStride = Math.Abs(stride);
            int rowBytes = crop.Width * 4;
            for (int y = 0; y < crop.Height; y++)
            {
                int sourceRow = crop.Y + y;
                int row = stride < 0 ? height - 1 - sourceRow : sourceRow;
                long start = ((long)row * absStride) + (crop.X * 4L);
                if (start + rowBytes > length)
                {
                    break;
                }

                new ReadOnlySpan<byte>((byte*)data + start, rowBytes).CopyTo(target.AsSpan(y * rowBytes, rowBytes));
            }
        }
        finally
        {
            buffer.Unlock();
        }
    }

    private static short[] ReadPcm(IMFSample sample)
    {
        using var buffer = sample.ConvertToContiguousBuffer();
        buffer.Lock(out nint data, out _, out int length);
        try
        {
            var pcm = new short[length / 2];
            Marshal.Copy(data, pcm, 0, pcm.Length);
            return pcm;
        }
        finally
        {
            buffer.Unlock();
        }
    }

    private static long FrameAt(TimeSpan outputTime, int fps) => (long)Math.Round(outputTime.TotalSeconds * fps);

    private void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Our own temporary file; report it, but the export result does not depend on it.
            LogCleanupFailed(ex, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Export started: {Source} -> {Output} (stream copy: {Copy})")]
    private partial void LogStarted(string source, string output, bool copy);

    [LoggerMessage(Level = LogLevel.Information, Message = "Export finished: {Output} ({Duration})")]
    private partial void LogFinished(string output, TimeSpan duration);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Transcoded {Frames} video frames and {AudioFrames} audio frames")]
    private partial void LogTranscoded(long frames, long audioFrames);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the temporary file {Path}")]
    private partial void LogCleanupFailed(Exception exception, string path);
}
