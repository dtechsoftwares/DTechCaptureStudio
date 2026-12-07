namespace DTechCaptureStudio.Updater;

/// <summary>
/// Where releases come from and which key signs them. Read from appsettings.json next to the app, which sits in
/// the install folder; users' own settings cannot change it. The public key is not secret.
/// </summary>
public sealed class UpdaterOptions
{
    public const string SectionName = "Updates";

    /// <summary>GitHub account or organization that publishes releases.</summary>
    public string Owner { get; set; } = "dtechsoftwares";

    /// <summary>Repository whose GitHub Releases hold the installers and update packages.</summary>
    public string Repository { get; set; } = "DTechCaptureStudio-releases";

    /// <summary>GitHub API root. Only https is accepted.</summary>
    public string ApiBaseUrl { get; set; } = "https://api.github.com";

    /// <summary>PEM public key that release manifests must be signed with. Empty means updates are disabled.</summary>
    public string? ManifestPublicKeyPem { get; set; }

    /// <summary>Returns why the options cannot be used, or null.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(ManifestPublicKeyPem))
        {
            return "Updates are not set up in this build: no release signing key is configured.";
        }

        if (!Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var api) || api.Scheme != Uri.UriSchemeHttps)
        {
            return "The update server address must use https.";
        }

        bool ValidName(string s) => !string.IsNullOrWhiteSpace(s) && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
        return ValidName(Owner) && ValidName(Repository) ? null : "The update repository name is invalid.";
    }
}
