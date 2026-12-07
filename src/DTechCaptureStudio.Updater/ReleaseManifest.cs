using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Updates;

namespace DTechCaptureStudio.Updater;

/// <summary>The update package described by a manifest.</summary>
public sealed record ReleasePackage(
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>
/// Signed description of a release. The package's size and SHA-256 come from here, never from GitHub's own
/// metadata, so a tampered download is rejected even if the release page was altered.
/// </summary>
public sealed record ReleaseManifest(
    [property: JsonPropertyName("schema")] int Schema,
    [property: JsonPropertyName("product")] string Product,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("channel")] UpdateChannel Channel,
    [property: JsonPropertyName("releasedUtc")] DateTimeOffset ReleasedUtc,
    [property: JsonPropertyName("minimumWindowsBuild")] int MinimumWindowsBuild,
    [property: JsonPropertyName("notes")] string Notes,
    [property: JsonPropertyName("package")] ReleasePackage Package)
{
    public const string ProductId = "DTechCaptureStudio";
    public const int CurrentSchema = 1;
    public const string FileName = "release-manifest.json";
    public const string SignatureFileName = "release-manifest.json.sig";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Parses and checks a manifest's contents. Throws <see cref="UpdateVerificationException"/> when invalid.</summary>
    public static ReleaseManifest Parse(byte[] json)
    {
        ReleaseManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ReleaseManifest>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new UpdateVerificationException("The release manifest is not valid JSON.", ex);
        }

        if (manifest is null || manifest.Schema != CurrentSchema || manifest.Product != ProductId)
        {
            throw new UpdateVerificationException("The release manifest is for a different product or format.");
        }

        if (!SemanticVersion.TryParse(manifest.Version, out _))
        {
            throw new UpdateVerificationException("The release manifest has an invalid version.");
        }

        var p = manifest.Package;
        if (p is null || p.Size <= 0 || p.Sha256 is not { Length: 64 } || !p.Sha256.All(char.IsAsciiHexDigit)
            || string.IsNullOrWhiteSpace(p.FileName) || p.FileName.IndexOfAny(['/', '\\']) >= 0 || !p.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateVerificationException("The release manifest's package details are invalid.");
        }

        return manifest;
    }
}

/// <summary>Signs and verifies manifests with ECDSA P-256 / SHA-256 over the exact manifest bytes.</summary>
public static class ManifestSignature
{
    /// <summary>Creates a new key pair. Keep the private key off GitHub and out of the app.</summary>
    public static (string PrivateKeyPem, string PublicKeyPem) CreateKeyPair()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    }

    /// <summary>Returns the base64 signature of <paramref name="manifest"/>.</summary>
    public static string Sign(byte[] manifest, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    /// <summary>True when <paramref name="signatureBase64"/> is a valid signature of <paramref name="manifest"/> by the trusted key.</summary>
    public static bool Verify(byte[] manifest, string signatureBase64, string publicKeyPem)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (string.IsNullOrWhiteSpace(signatureBase64) || string.IsNullOrWhiteSpace(publicKeyPem))
        {
            return false;
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        using var key = ECDsa.Create();
        key.ImportFromPem(publicKeyPem);
        return key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }
}

/// <summary>An update failed a security or integrity check.</summary>
public sealed class UpdateVerificationException : Exception
{
    public UpdateVerificationException()
    {
    }

    public UpdateVerificationException(string message)
        : base(message)
    {
    }

    public UpdateVerificationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
