namespace DTechCaptureStudio.Core.Recording;

/// <summary>How the output size of a recording is chosen.</summary>
public enum ResolutionMode
{
    /// <summary>Keep the captured source size.</summary>
    Native,

    /// <summary>Fit the source inside a preset size, never upscaling.</summary>
    Preset,

    /// <summary>Fit the source inside a user-entered size, never upscaling.</summary>
    Custom,
}

/// <summary>A selectable output resolution, as shown in the recording workspace.</summary>
public sealed record ResolutionPreset(string Id, string DisplayName, ResolutionMode Mode, Resolution? MaxSize)
{
    public static readonly ResolutionPreset Native = new("native", "Native display resolution", ResolutionMode.Native, null);
    public static readonly ResolutionPreset Hd720 = new("720p", "720p HD", ResolutionMode.Preset, Resolution.Hd720);
    public static readonly ResolutionPreset FullHd1080 = new("1080p", "1080p Full HD", ResolutionMode.Preset, Resolution.FullHd1080);
    public static readonly ResolutionPreset Qhd1440 = new("1440p", "1440p QHD", ResolutionMode.Preset, Resolution.Qhd1440);
    public static readonly ResolutionPreset Uhd2160 = new("2160p", "2160p 4K UHD", ResolutionMode.Preset, Resolution.Uhd2160);

    /// <summary>All built-in presets in display order. Custom sizes are created with <see cref="CreateCustom"/>.</summary>
    public static IReadOnlyList<ResolutionPreset> BuiltIn { get; } = [Native, Hd720, FullHd1080, Qhd1440, Uhd2160];

    /// <summary>Creates a custom preset. The size must be positive.</summary>
    public static ResolutionPreset CreateCustom(Resolution size)
    {
        if (!size.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Custom resolution must be positive.");
        }

        return new ResolutionPreset("custom", $"Custom ({size})", ResolutionMode.Custom, size.MakeEven());
    }

    /// <summary>Returns the size a source of <paramref name="source"/> pixels is recorded at under this preset.</summary>
    public Resolution Resolve(Resolution source) =>
        MaxSize is { } max ? source.FitWithin(max) : source.MakeEven();
}
