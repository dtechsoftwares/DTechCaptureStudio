using System.Globalization;
using System.Text;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Updates;
using DTechCaptureStudio.Updater;

namespace DTechCaptureStudio.ReleaseTool;

/// <summary>
/// keygen --private-key-out FILE
///     Creates a signing key pair. Keep FILE secret (a password manager or a GitHub Actions secret); paste the
///     printed public key into src/DTechCaptureStudio.App/appsettings.json.
/// sign --package ZIP --version 1.2.3 --channel Stable --notes NOTES.md --out FOLDER [--min-windows-build 19045]
///     Writes release-manifest.json and release-manifest.json.sig. The private key is read from the
///     DTECH_RELEASE_SIGNING_KEY environment variable, or from --private-key FILE.
/// verify --folder FOLDER --public-key FILE
///     Checks a signed manifest and the package next to it.
/// </summary>
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var o = ParseArgs(args);
        try
        {
            switch (args.FirstOrDefault())
            {
                case "keygen":
                    return KeyGen(Require(o, "private-key-out"));
                case "sign":
                    return await SignAsync(o).ConfigureAwait(false);
                case "verify":
                    return await VerifyAsync(Require(o, "folder"), File.ReadAllText(Require(o, "public-key"))).ConfigureAwait(false);
                default:
                    Console.Error.WriteLine("Commands: keygen, sign, verify. See the source for options.");
                    return 2;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or FormatException or UpdateVerificationException or System.Security.Cryptography.CryptographicException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int KeyGen(string privateKeyPath)
    {
        if (File.Exists(privateKeyPath))
        {
            throw new IOException($"{privateKeyPath} already exists; refusing to overwrite a signing key.");
        }

        var (privateKey, publicKey) = ManifestSignature.CreateKeyPair();
        File.WriteAllText(privateKeyPath, privateKey);
        Console.WriteLine($"Private key written to {privateKeyPath}. Keep it secret and out of the repository.");
        Console.WriteLine("Public key (put this in appsettings.json, Updates:ManifestPublicKeyPem):");
        Console.WriteLine(publicKey);
        return 0;
    }

    private static async Task<int> SignAsync(Dictionary<string, string> o)
    {
        string package = Require(o, "package");
        string version = SemanticVersion.Parse(Require(o, "version")).ToString();
        var channel = Enum.Parse<UpdateChannel>(Require(o, "channel"), ignoreCase: true);
        string notes = o.TryGetValue("notes", out var notesPath) ? await File.ReadAllTextAsync(notesPath).ConfigureAwait(false) : string.Empty;
        string outDir = Require(o, "out");
        int minBuild = o.TryGetValue("min-windows-build", out var b) ? int.Parse(b, CultureInfo.InvariantCulture) : 19045;
        string privateKey = Environment.GetEnvironmentVariable("DTECH_RELEASE_SIGNING_KEY") is { Length: > 0 } fromEnv
            ? fromEnv
            : await File.ReadAllTextAsync(Require(o, "private-key")).ConfigureAwait(false);

        UpdatePackage.Validate(package);
        var manifest = new ReleaseManifest(
            ReleaseManifest.CurrentSchema, ReleaseManifest.ProductId, version, channel, DateTimeOffset.UtcNow, minBuild, notes,
            new ReleasePackage(Path.GetFileName(package), new FileInfo(package).Length, await UpdatePackage.ComputeSha256Async(package).ConfigureAwait(false)));
        byte[] bytes = Encoding.UTF8.GetBytes(manifest.ToJson());
        Directory.CreateDirectory(outDir);
        await File.WriteAllBytesAsync(Path.Combine(outDir, ReleaseManifest.FileName), bytes).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(outDir, ReleaseManifest.SignatureFileName), ManifestSignature.Sign(bytes, privateKey)).ConfigureAwait(false);
        Console.WriteLine($"Signed manifest for {version} ({channel}) written to {outDir}.");
        return 0;
    }

    private static async Task<int> VerifyAsync(string folder, string publicKey)
    {
        byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(folder, ReleaseManifest.FileName)).ConfigureAwait(false);
        string signature = await File.ReadAllTextAsync(Path.Combine(folder, ReleaseManifest.SignatureFileName)).ConfigureAwait(false);
        if (!ManifestSignature.Verify(bytes, signature, publicKey))
        {
            throw new UpdateVerificationException("The signature does not match the public key.");
        }

        var manifest = ReleaseManifest.Parse(bytes);
        string package = Path.Combine(folder, manifest.Package.FileName);
        if (File.Exists(package))
        {
            string hash = await UpdatePackage.ComputeSha256Async(package).ConfigureAwait(false);
            if (hash != manifest.Package.Sha256 || new FileInfo(package).Length != manifest.Package.Size)
            {
                throw new UpdateVerificationException("The package does not match the manifest.");
            }
        }

        Console.WriteLine($"OK: {manifest.Version} ({manifest.Channel}), package {manifest.Package.FileName}.");
        return 0;
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                result[args[i][2..]] = args[i + 1];
            }
        }

        return result;
    }

    private static string Require(Dictionary<string, string> o, string name) =>
        o.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v) ? v : throw new ArgumentException($"--{name} is required.");
}
