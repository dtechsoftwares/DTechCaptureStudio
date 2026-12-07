using DTechCaptureStudio.Core.Capture;

namespace DTechCaptureStudio.Core.Recording;

/// <summary>Where captured video lands inside the encoded frame.</summary>
public static class VideoLayout
{
    /// <summary>
    /// Scales <paramref name="source"/> to fit inside <paramref name="output"/> keeping its aspect ratio, centred,
    /// with black bars on the remaining sides. Edges are even so chroma subsampling lines up.
    /// </summary>
    public static ScreenRect Letterbox(Resolution source, Resolution output)
    {
        if (!source.IsValid || !output.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(source), "Both sizes must be positive.");
        }

        double scale = Math.Min((double)output.Width / source.Width, (double)output.Height / source.Height);
        int width = Math.Clamp((int)Math.Round(source.Width * scale) & ~1, 2, output.Width);
        int height = Math.Clamp((int)Math.Round(source.Height * scale) & ~1, 2, output.Height);
        int x = ((output.Width - width) / 2) & ~1;
        int y = ((output.Height - height) / 2) & ~1;
        return new ScreenRect(x, y, width, height);
    }
}
