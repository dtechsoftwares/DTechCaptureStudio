using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DTechCaptureStudio.Capture.Gpu;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>A saved screenshot.</summary>
public sealed record ScreenshotResult(string FilePath, int Width, int Height, bool CopiedToClipboard);

/// <summary>
/// Takes full-resolution screenshots through the same capture engine as recording (one frame, read back from
/// the GPU), saves them to the screenshots folder and optionally copies them to the clipboard.
/// </summary>
public sealed partial class ScreenshotService(
    ICaptureSourceFactory captureFactory, GraphicsDevice graphics, ISettingsService settings, IAppPaths paths, ILogger<ScreenshotService> logger)
{
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Captures <paramref name="target"/> and saves it. Call on the UI thread.</summary>
    public async Task<ScreenshotResult> CaptureAsync(CaptureTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        var options = settings.Current.Screenshots;
        CpuFrame pixels;
        var source = captureFactory.Create(target, new CaptureOptions(CaptureBackend.Automatic, options.IncludeCursor, ShowCaptureBorder: false, QueueCapacity: 2));
        await using (source.ConfigureAwait(true))
        {
            await source.StartAsync(cancellationToken).ConfigureAwait(true);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(FrameTimeout);
            VideoFrame frame;
            try
            {
                frame = await source.Frames.ReadAsync(timeout.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("No image arrived from the screen within 3 seconds. A minimized window cannot be captured.");
            }

            using (frame)
            {
                using var readback = new FrameReadback(graphics);
                pixels = readback.Read(frame);
            }
        }

        var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgr32, null, pixels.Pixels, pixels.Stride);
        bitmap.Freeze();
        string path = Save(bitmap, target, options);

        bool copied = false;
        if (options.CopyToClipboard)
        {
            try
            {
                Clipboard.SetImage(bitmap);
                copied = true;
            }
            catch (System.Runtime.InteropServices.COMException ex)
            {
                // Another program is holding the clipboard; the file is saved regardless.
                LogClipboardFailed(ex);
            }
        }

        LogSaved(path, pixels.Width, pixels.Height);
        return new ScreenshotResult(path, pixels.Width, pixels.Height, copied);
    }

    private string Save(BitmapSource bitmap, CaptureTarget target, ScreenshotSettings options)
    {
        string folder = settings.Current.Storage.ScreenshotsFolder ?? paths.DefaultScreenshotsFolder;
        Directory.CreateDirectory(folder);
        (BitmapEncoder encoder, string extension) = options.Format switch
        {
            ScreenshotFormat.Jpeg => ((BitmapEncoder)new JpegBitmapEncoder { QualityLevel = options.JpegQuality }, ".jpg"),
            ScreenshotFormat.Bmp => (new BmpBitmapEncoder(), ".bmp"),
            _ => (new PngBitmapEncoder(), ".png"),
        };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string baseName = RecordingFileNamer.BuildBaseName(
            "DTech Screenshot {date} {time}",
            new FileNameContext(DateTimeOffset.Now, target.ModeName, new Resolution(bitmap.PixelWidth, bitmap.PixelHeight)));
        string path = RecordingFileNamer.GetUniquePath(folder, baseName, extension);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        encoder.Save(stream);
        return path;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Screenshot saved: {Path} ({Width}x{Height})")]
    private partial void LogSaved(string path, int width, int height);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Copying the screenshot to the clipboard failed")]
    private partial void LogClipboardFailed(Exception exception);
}
