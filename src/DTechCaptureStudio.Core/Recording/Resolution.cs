namespace DTechCaptureStudio.Core.Recording;

/// <summary>A video frame size in pixels.</summary>
public readonly record struct Resolution(int Width, int Height)
{
    public static readonly Resolution Hd720 = new(1280, 720);
    public static readonly Resolution FullHd1080 = new(1920, 1080);
    public static readonly Resolution Qhd1440 = new(2560, 1440);
    public static readonly Resolution Uhd2160 = new(3840, 2160);

    /// <summary>Total pixels per frame.</summary>
    public long PixelCount => (long)Width * Height;

    /// <summary>True when both dimensions are positive.</summary>
    public bool IsValid => Width > 0 && Height > 0;

    /// <summary>
    /// Scales this source size down so that it fits inside <paramref name="target"/> while keeping the
    /// aspect ratio. A source that already fits is returned unchanged: recordings are never upscaled,
    /// so a 1080p source is never presented as 4K. Dimensions are rounded down to even numbers because
    /// 4:2:0 video encoders require them.
    /// </summary>
    public Resolution FitWithin(Resolution target)
    {
        if (!IsValid)
        {
            throw new InvalidOperationException($"Source resolution {this} is not valid.");
        }

        if (!target.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "Target resolution must be positive.");
        }

        if (Width <= target.Width && Height <= target.Height)
        {
            return MakeEven();
        }

        double scale = Math.Min((double)target.Width / Width, (double)target.Height / Height);
        int width = Math.Max(2, (int)Math.Floor(Width * scale));
        int height = Math.Max(2, (int)Math.Floor(Height * scale));
        return new Resolution(width, height).MakeEven();
    }

    /// <summary>Rounds both dimensions down to the nearest even number (minimum 2).</summary>
    public Resolution MakeEven() => new(Math.Max(2, Width & ~1), Math.Max(2, Height & ~1));

    /// <inheritdoc />
    public override string ToString() => $"{Width}x{Height}";
}
