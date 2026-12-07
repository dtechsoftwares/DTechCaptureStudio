namespace DTechCaptureStudio.App.ViewModels;

/// <summary>
/// Shown for pages whose engine is not built yet. It states plainly which phase delivers the feature,
/// instead of showing controls that do nothing.
/// </summary>
public sealed class PlannedFeatureViewModel : PageViewModel
{
    public PlannedFeatureViewModel(string title, string glyph, int phase, string summary, IReadOnlyList<string> capabilities)
    {
        Title = title;
        Glyph = glyph;
        Phase = phase;
        Summary = summary;
        Capabilities = capabilities;
    }

    /// <inheritdoc />
    public override string Title { get; }

    public string Glyph { get; }

    /// <summary>Roadmap phase that delivers this page.</summary>
    public int Phase { get; }

    public string PhaseLabel => $"Arrives in Phase {Phase}";

    public string Summary { get; }

    /// <summary>What the finished page will do.</summary>
    public IReadOnlyList<string> Capabilities { get; }
}
