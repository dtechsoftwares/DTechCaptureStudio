using System.Reflection;
using System.Runtime.InteropServices;

namespace DTechCaptureStudio.App.Services;

/// <summary>Version and environment information shown in the UI and written to logs.</summary>
public sealed class AppInfo
{
    public AppInfo()
    {
        var assembly = typeof(AppInfo).Assembly;
        string informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";

        // The SDK appends "+<commit sha>" to the informational version; show only the version part.
        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        Version = plus >= 0 ? informational[..plus] : informational;
        BuildMetadata = plus >= 0 ? informational[(plus + 1)..] : null;
        Runtime = RuntimeInformation.FrameworkDescription;
        OperatingSystem = RuntimeInformation.OSDescription;
        Architecture = RuntimeInformation.ProcessArchitecture.ToString();
    }

    /// <summary>Product name.</summary>
    public string ProductName { get; } = "DTECH CAPTURE STUDIO";

    /// <summary>Publisher name.</summary>
    public string Publisher { get; } = "DTech Softwares";

    /// <summary>Semantic version of this build, e.g. 0.1.0.</summary>
    public string Version { get; }

    /// <summary>Source revision the build came from, when known.</summary>
    public string? BuildMetadata { get; }

    /// <summary>.NET runtime description.</summary>
    public string Runtime { get; }

    /// <summary>Operating system description.</summary>
    public string OperatingSystem { get; }

    /// <summary>Process architecture.</summary>
    public string Architecture { get; }
}
