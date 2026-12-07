using System.Text;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Updates;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Updater;

/// <summary>A verified update that can be downloaded.</summary>
public sealed record AvailableUpdate(SemanticVersion Version, ReleaseManifest Manifest, GitHubAsset PackageAsset);

/// <summary>Result of an update check.</summary>
public sealed record UpdateCheckResult(AvailableUpdate? Update, string Message, int RejectedReleases);

/// <summary>
/// Finds, verifies and downloads updates. A release is only offered when its manifest is signed by the trusted
/// key, names this product, matches the release tag and channel, and is newer than the running version. The
/// downloaded package must match the signed size and SHA-256 and pass package validation.
/// </summary>
public sealed partial class UpdateService(IReleaseSource source, UpdaterOptions options, ILogger<UpdateService> logger)
{
    private const long MaxManifestBytes = 256 * 1024;

    /// <summary>Checks GitHub for the newest acceptable release on <paramref name="channel"/>.</summary>
    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, UpdateChannel channel, CancellationToken cancellationToken = default)
    {
        if (options.Validate() is { } problem)
        {
            return new UpdateCheckResult(null, problem, 0);
        }

        var current = SemanticVersion.Parse(currentVersion);
        var releases = await source.GetReleasesAsync(cancellationToken).ConfigureAwait(false);
        var candidates = releases
            .Where(r => !r.Draft && ChannelAllows(channel, r.Prerelease, r.TagName))
            .Select(r => (Release: r, Version: SemanticVersion.TryParse(r.TagName, out var v) ? v : null))
            .Where(x => x.Version is not null && x.Version > current)
            .OrderByDescending(x => x.Version)
            .ToList();

        int rejected = 0;
        foreach (var (release, version) in candidates)
        {
            try
            {
                var update = await VerifyReleaseAsync(release, version!, channel, cancellationToken).ConfigureAwait(false);
                return new UpdateCheckResult(update, $"Version {version} is available.", rejected);
            }
            catch (UpdateVerificationException ex)
            {
                rejected++;
                LogRejected(ex, release.TagName);
            }
        }

        string message = rejected > 0
            ? $"You have the latest version. {rejected} newer release(s) failed verification and were ignored."
            : releases.Count == 0 ? "No releases have been published yet." : "You have the latest version.";
        return new UpdateCheckResult(null, message, rejected);
    }

    /// <summary>
    /// Downloads the package to <paramref name="folder"/> and verifies it. Returns the package path. A file that
    /// fails verification is deleted.
    /// </summary>
    public async Task<string> DownloadAsync(AvailableUpdate update, string folder, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        Directory.CreateDirectory(folder);
        var package = update.Manifest.Package;
        string path = Path.Combine(folder, package.FileName);
        string partial = path + ".download";
        DeleteIfExists(partial);
        try
        {
            await source.DownloadToFileAsync(update.PackageAsset, partial, package.Size,
                progress is null ? null : new Progress<long>(b => progress.Report(Math.Clamp(b / (double)package.Size, 0, 1))), cancellationToken).ConfigureAwait(false);
            long size = new FileInfo(partial).Length;
            if (size != package.Size)
            {
                throw new UpdateVerificationException($"The download is {size:N0} bytes but the signed manifest says {package.Size:N0}.");
            }

            string hash = await UpdatePackage.ComputeSha256Async(partial, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(hash, package.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new UpdateVerificationException("The download does not match the signed SHA-256 checksum. It may be corrupted or tampered with.");
            }

            UpdatePackage.Validate(partial);
            File.Move(partial, path, overwrite: true);
            LogDownloaded(path, update.Version);
            return path;
        }
        catch
        {
            DeleteIfExists(partial);
            throw;
        }
    }

    /// <summary>Which releases each channel accepts.</summary>
    public static bool ChannelAllows(UpdateChannel channel, bool prerelease, string tag) => channel switch
    {
        UpdateChannel.Stable => !prerelease,
        UpdateChannel.Beta => !prerelease || tag.Contains("-beta", StringComparison.OrdinalIgnoreCase) || tag.Contains("-rc", StringComparison.OrdinalIgnoreCase),
        _ => true,
    };

    private async Task<AvailableUpdate> VerifyReleaseAsync(GitHubRelease release, SemanticVersion version, UpdateChannel channel, CancellationToken ct)
    {
        var manifestAsset = release.Assets.FirstOrDefault(a => a.Name == ReleaseManifest.FileName)
            ?? throw new UpdateVerificationException("The release has no signed manifest.");
        var signatureAsset = release.Assets.FirstOrDefault(a => a.Name == ReleaseManifest.SignatureFileName)
            ?? throw new UpdateVerificationException("The release manifest is not signed.");

        byte[] manifestBytes = await source.DownloadSmallAsync(manifestAsset, MaxManifestBytes, ct).ConfigureAwait(false);
        byte[] signatureBytes = await source.DownloadSmallAsync(signatureAsset, 4096, ct).ConfigureAwait(false);
        if (!ManifestSignature.Verify(manifestBytes, Encoding.ASCII.GetString(signatureBytes), options.ManifestPublicKeyPem!))
        {
            throw new UpdateVerificationException("The release manifest's signature is not from DTech Softwares.");
        }

        var manifest = ReleaseManifest.Parse(manifestBytes);
        if (SemanticVersion.Parse(manifest.Version) != version)
        {
            throw new UpdateVerificationException($"The signed manifest is for {manifest.Version}, not {release.TagName}.");
        }

        if (manifest.Channel > channel)
        {
            throw new UpdateVerificationException($"The release is for the {manifest.Channel} channel.");
        }

        if (manifest.MinimumWindowsBuild > Environment.OSVersion.Version.Build && OperatingSystem.IsWindows())
        {
            throw new UpdateVerificationException($"The release needs Windows build {manifest.MinimumWindowsBuild} or later.");
        }

        var packageAsset = release.Assets.FirstOrDefault(a => a.Name == manifest.Package.FileName)
            ?? throw new UpdateVerificationException("The release is missing its package.");
        return new AvailableUpdate(version, manifest, packageAsset);
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Release {Tag} was rejected")]
    private partial void LogRejected(Exception exception, string tag);

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloaded and verified {Path} ({Version})")]
    private partial void LogDownloaded(string path, SemanticVersion version);
}
