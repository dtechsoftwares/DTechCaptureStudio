namespace DTechCaptureStudio.Core.Recording;

/// <summary>Frame rates offered for recording.</summary>
public static class FrameRates
{
    /// <summary>Standard choices, in frames per second.</summary>
    public static IReadOnlyList<int> Standard { get; } = [15, 24, 25, 30, 50, 60, 90, 120];

    /// <summary>Lowest custom frame rate accepted.</summary>
    public const int MinCustom = 1;

    /// <summary>Highest custom frame rate accepted. Higher values are never sustainable for screen capture.</summary>
    public const int MaxCustom = 240;

    /// <summary>
    /// Returns the frame rates from <see cref="Standard"/> that a monitor refreshing at
    /// <paramref name="refreshRateHz"/> can actually produce. Recording faster than the display refreshes
    /// would only duplicate frames, so those rates are not offered.
    /// </summary>
    public static IReadOnlyList<int> SupportedFor(int refreshRateHz)
    {
        if (refreshRateHz <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(refreshRateHz), refreshRateHz, "Refresh rate must be positive.");
        }

        // Displays report e.g. 59 or 119 Hz for 59.94 / 119.88 Hz modes; allow a 1 Hz tolerance.
        return Standard.Where(fps => fps <= refreshRateHz + 1).ToArray();
    }

    /// <summary>True when <paramref name="fps"/> is an accepted custom frame rate.</summary>
    public static bool IsValidCustom(int fps) => fps is >= MinCustom and <= MaxCustom;
}
