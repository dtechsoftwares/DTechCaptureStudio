using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DTechCaptureStudio.Updater;

/// <summary>A file attached to a GitHub release.</summary>
public sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("browser_download_url")] string DownloadUrl);

/// <summary>A GitHub release as the API reports it. Nothing here is trusted until the signed manifest checks out.</summary>
public sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset> Assets);

/// <summary>Reads releases and downloads assets from GitHub over HTTPS, anonymously.</summary>
public interface IReleaseSource
{
    Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(CancellationToken cancellationToken);

    Task<byte[]> DownloadSmallAsync(GitHubAsset asset, long maxBytes, CancellationToken cancellationToken);

    Task DownloadToFileAsync(GitHubAsset asset, string path, long expectedSize, IProgress<long>? progress, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class GitHubReleaseSource(HttpClient http, UpdaterOptions options) : IReleaseSource
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(CancellationToken cancellationToken)
    {
        var url = new Uri($"{options.ApiBaseUrl.TrimEnd('/')}/repos/{options.Owner}/{options.Repository}/releases?per_page=30");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return [];
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync<List<GitHubRelease>>(stream, cancellationToken: cancellationToken).ConfigureAwait(false) ?? [];
    }

    /// <inheritdoc />
    public async Task<byte[]> DownloadSmallAsync(GitHubAsset asset, long maxBytes, CancellationToken cancellationToken)
    {
        var uri = RequireHttps(asset.DownloadUrl);
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new UpdateVerificationException($"{asset.Name} is larger than expected.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new UpdateVerificationException($"{asset.Name} is larger than expected.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <inheritdoc />
    public async Task DownloadToFileAsync(GitHubAsset asset, string path, long expectedSize, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        var uri = RequireHttps(asset.DownloadUrl);
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > expectedSize)
            {
                throw new UpdateVerificationException("The download is larger than the signed manifest says.");
            }

            await target.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            progress?.Report(total);
        }
    }

    private static Uri RequireHttps(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : throw new UpdateVerificationException("Update files must be downloaded over https.");
}
