using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Updates;
using DTechCaptureStudio.Updater;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Unit;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("1.0.0", "0.9.9")]
    [InlineData("1.10.0", "1.9.0")]
    [InlineData("1.0.0", "1.0.0-rc.1")]
    [InlineData("1.0.0-beta.11", "1.0.0-beta.2")]
    [InlineData("1.0.0-rc.1", "1.0.0-beta.9")]
    [InlineData("1.0.0-beta.1", "1.0.0-beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-alpha.1")]
    public void Newer_versions_compare_greater(string newer, string older)
    {
        Assert.True(SemanticVersion.Parse(newer) > SemanticVersion.Parse(older));
        Assert.True(SemanticVersion.Parse(older) < SemanticVersion.Parse(newer));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3+abc123", "1.2.3")]
    [InlineData(" 2.0.0-beta.4 ", "2.0.0-beta.4")]
    public void Parses_and_normalizes(string text, string expected) => Assert.Equal(expected, SemanticVersion.Parse(text).ToString());

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("01.2.3")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-be$ta")]
    public void Rejects_invalid(string text) => Assert.False(SemanticVersion.TryParse(text, out _));

    [Fact]
    public void Build_metadata_is_ignored_for_equality() => Assert.Equal(SemanticVersion.Parse("1.2.3+a"), SemanticVersion.Parse("1.2.3+b"));
}

public sealed class UpdaterTests : IDisposable
{
    private static readonly (string Private, string Public) Keys = ManifestSignature.CreateKeyPair();
    private readonly string _folder = Directory.CreateTempSubdirectory("dtech-upd-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string MakePackage(string name = "DTechCaptureStudio-1.1.0-win-x64.zip", bool withExe = true, string? evilEntry = null)
    {
        string path = Path.Combine(_folder, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (withExe)
        {
            using var w = new StreamWriter(zip.CreateEntry("DTechCaptureStudio.exe").Open());
            w.Write("new app");
        }

        using (var w = new StreamWriter(zip.CreateEntry("lib/data.txt").Open()))
        {
            w.Write("data");
        }

        if (evilEntry is not null)
        {
            using var w = new StreamWriter(zip.CreateEntry(evilEntry).Open());
            w.Write("x");
        }

        return path;
    }

    private static byte[] ManifestFor(string version, string package, UpdateChannel channel = UpdateChannel.Stable, string? sha = null, long? size = null)
    {
        var m = new ReleaseManifest(1, ReleaseManifest.ProductId, version, channel, DateTimeOffset.UtcNow, 0, "Notes",
            new ReleasePackage(Path.GetFileName(package), size ?? new FileInfo(package).Length,
                sha ?? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(package)))));
        return Encoding.UTF8.GetBytes(m.ToJson());
    }

    private sealed class FakeSource(params (GitHubRelease Release, Dictionary<string, byte[]> Files)[] releases) : IReleaseSource
    {
        private readonly Dictionary<string, byte[]> _files = releases.SelectMany(r => r.Files).ToDictionary(kv => kv.Key, kv => kv.Value);

        public Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GitHubRelease>>(releases.Select(r => r.Release).ToList());

        public Task<byte[]> DownloadSmallAsync(GitHubAsset asset, long maxBytes, CancellationToken cancellationToken) =>
            Task.FromResult(_files[asset.DownloadUrl]);

        public async Task DownloadToFileAsync(GitHubAsset asset, string path, long expectedSize, IProgress<long>? progress, CancellationToken cancellationToken) =>
            await File.WriteAllBytesAsync(path, _files[asset.DownloadUrl], cancellationToken);
    }

    private static (GitHubRelease, Dictionary<string, byte[]>) Release(string tag, byte[] manifest, string signature, string package, bool prerelease = false)
    {
        string p = $"https://example.test/{tag}/";
        var assets = new List<GitHubAsset>
        {
            new(ReleaseManifest.FileName, manifest.Length, p + "m"),
            new(ReleaseManifest.SignatureFileName, 100, p + "s"),
            new(Path.GetFileName(package), new FileInfo(package).Length, p + "z"),
        };
        return (new GitHubRelease(tag, prerelease, false, DateTimeOffset.UtcNow, assets),
            new Dictionary<string, byte[]> { [p + "m"] = manifest, [p + "s"] = Encoding.ASCII.GetBytes(signature), [p + "z"] = File.ReadAllBytes(package) });
    }

    private static UpdateService Service(IReleaseSource source, string? publicKey = null) =>
        new(source, new UpdaterOptions { ManifestPublicKeyPem = publicKey ?? Keys.Public }, NullLogger<UpdateService>.Instance);

    [Fact]
    public void Signature_round_trips_and_detects_tampering_and_wrong_keys()
    {
        byte[] data = Encoding.UTF8.GetBytes("{\"a\":1}");
        string sig = ManifestSignature.Sign(data, Keys.Private);
        Assert.True(ManifestSignature.Verify(data, sig, Keys.Public));
        Assert.False(ManifestSignature.Verify(Encoding.UTF8.GetBytes("{\"a\":2}"), sig, Keys.Public));
        Assert.False(ManifestSignature.Verify(data, sig, ManifestSignature.CreateKeyPair().PublicKeyPem));
        Assert.False(ManifestSignature.Verify(data, "not base64!", Keys.Public));
    }

    [Fact]
    public async Task Offers_the_newest_signed_release_and_downloads_it_verified()
    {
        string pkg = MakePackage();
        byte[] m = ManifestFor("1.1.0", pkg);
        var service = Service(new FakeSource(Release("v1.1.0", m, ManifestSignature.Sign(m, Keys.Private), pkg)));

        var result = await service.CheckAsync("1.0.0", UpdateChannel.Stable, TestContext.Current.CancellationToken);
        Assert.NotNull(result.Update);
        Assert.Equal("1.1.0", result.Update.Version.ToString());

        string downloaded = await service.DownloadAsync(result.Update, Path.Combine(_folder, "dl"), null, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(downloaded));
    }

    [Fact]
    public async Task Unsigned_or_wrongly_signed_releases_are_ignored()
    {
        string pkg = MakePackage();
        byte[] m = ManifestFor("1.1.0", pkg);
        string forged = ManifestSignature.Sign(m, ManifestSignature.CreateKeyPair().PrivateKeyPem);
        var service = Service(new FakeSource(Release("v1.1.0", m, forged, pkg)));

        var result = await service.CheckAsync("1.0.0", UpdateChannel.Stable, TestContext.Current.CancellationToken);
        Assert.Null(result.Update);
        Assert.Equal(1, result.RejectedReleases);
    }

    [Fact]
    public async Task Manifest_must_match_the_tag()
    {
        string pkg = MakePackage();
        byte[] m = ManifestFor("1.0.1", pkg);
        var service = Service(new FakeSource(Release("v9.0.0", m, ManifestSignature.Sign(m, Keys.Private), pkg)));
        Assert.Null((await service.CheckAsync("1.0.0", UpdateChannel.Stable, TestContext.Current.CancellationToken)).Update);
    }

    [Fact]
    public async Task Older_and_prerelease_versions_follow_the_channel()
    {
        string pkg = MakePackage();
        byte[] old = ManifestFor("0.9.0", pkg);
        byte[] beta = ManifestFor("1.2.0-beta.1", pkg, UpdateChannel.Beta);
        var source = new FakeSource(
            Release("v0.9.0", old, ManifestSignature.Sign(old, Keys.Private), pkg),
            Release("v1.2.0-beta.1", beta, ManifestSignature.Sign(beta, Keys.Private), pkg, prerelease: true));
        var ct = TestContext.Current.CancellationToken;

        Assert.Null((await Service(source).CheckAsync("1.0.0", UpdateChannel.Stable, ct)).Update);
        Assert.Equal("1.2.0-beta.1", (await Service(source).CheckAsync("1.0.0", UpdateChannel.Beta, ct)).Update?.Version.ToString());
    }

    [Fact]
    public async Task Download_with_the_wrong_checksum_is_rejected_and_deleted()
    {
        string pkg = MakePackage();
        byte[] m = ManifestFor("1.1.0", pkg, sha: new string('a', 64));
        var service = Service(new FakeSource(Release("v1.1.0", m, ManifestSignature.Sign(m, Keys.Private), pkg)));
        var ct = TestContext.Current.CancellationToken;
        var update = (await service.CheckAsync("1.0.0", UpdateChannel.Stable, ct)).Update!;

        string dl = Path.Combine(_folder, "dl");
        await Assert.ThrowsAsync<UpdateVerificationException>(() => service.DownloadAsync(update, dl, null, ct));
        Assert.Empty(Directory.GetFiles(dl));
    }

    [Fact]
    public async Task No_public_key_means_no_updates()
    {
        var result = await Service(new FakeSource(), publicKey: "").CheckAsync("1.0.0", UpdateChannel.Stable, TestContext.Current.CancellationToken);
        Assert.Null(result.Update);
        Assert.Contains("not set up", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_validation_refuses_unsafe_or_incomplete_zips()
    {
        UpdatePackage.Validate(MakePackage("ok.zip"));
        Assert.Throws<UpdateVerificationException>(() => UpdatePackage.Validate(MakePackage("noexe.zip", withExe: false)));
        Assert.Throws<UpdateVerificationException>(() => UpdatePackage.Validate(MakePackage("evil.zip", evilEntry: "../../evil.txt")));
        string notZip = Path.Combine(_folder, "bad.zip");
        File.WriteAllText(notZip, "nope");
        Assert.Throws<UpdateVerificationException>(() => UpdatePackage.Validate(notZip));
    }

    [Fact]
    public void Manifest_parse_rejects_bad_package_details()
    {
        string pkg = MakePackage();
        Assert.Throws<UpdateVerificationException>(() => ReleaseManifest.Parse(ManifestFor("1.0.0", pkg, sha: "xyz")));
        Assert.Throws<UpdateVerificationException>(() => ReleaseManifest.Parse(ManifestFor("1.0.0", pkg, size: 0)));
        Assert.Throws<UpdateVerificationException>(() => ReleaseManifest.Parse("not json"u8.ToArray()));
    }

    private (string Install, UpdateHistory History) MakeInstall()
    {
        string install = Path.Combine(_folder, "app");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "DTechCaptureStudio.exe"), "old app");
        return (install, new UpdateHistory(Path.Combine(_folder, "history.json")));
    }

    [Fact]
    public void Install_swaps_folders_keeps_previous_and_records_history()
    {
        var (install, history) = MakeInstall();
        var installer = new Installer(install, history, _ => { }, (_, _, _, _) => LaunchResult.Healthy);

        Assert.Equal(0, installer.Install(MakePackage(), "1.0.0", "1.1.0", TimeSpan.Zero));
        Assert.Equal("new app", File.ReadAllText(Path.Combine(install, "DTechCaptureStudio.exe")));
        Assert.Equal("old app", File.ReadAllText(Path.Combine(install + ".previous", "DTechCaptureStudio.exe")));
        Assert.False(Directory.Exists(install + ".staging"));
        Assert.Equal(UpdateOutcome.Installed, history.Read()[0].Outcome);
    }

    [Fact]
    public void Install_keeps_the_setup_uninstaller()
    {
        var (install, history) = MakeInstall();
        File.WriteAllText(Path.Combine(install, "unins000.exe"), "uninstaller");
        File.WriteAllText(Path.Combine(install, "unins000.dat"), "log");
        var installer = new Installer(install, history, _ => { }, (_, _, _, _) => LaunchResult.Healthy);

        Assert.Equal(0, installer.Install(MakePackage(), "1.0.0", "1.1.0", TimeSpan.Zero));

        Assert.Equal("uninstaller", File.ReadAllText(Path.Combine(install, "unins000.exe")));
        Assert.True(File.Exists(Path.Combine(install, "unins000.dat")));
    }

    [Fact]
    public void Failed_start_rolls_back_automatically()
    {
        var (install, history) = MakeInstall();
        var launches = new List<string?>();
        var installer = new Installer(install, history, _ => { }, (_, flag, _, _) =>
        {
            launches.Add(flag);
            return flag == "--after-update" ? LaunchResult.Failed : LaunchResult.Healthy;
        });

        Assert.Equal(2, installer.Install(MakePackage(), "1.0.0", "1.1.0", TimeSpan.Zero));
        Assert.Equal("old app", File.ReadAllText(Path.Combine(install, "DTechCaptureStudio.exe")));
        Assert.Equal(["--after-update", "--update-failed"], launches);
        Assert.Equal(UpdateOutcome.RolledBack, history.Read()[0].Outcome);
    }

    [Fact]
    public void Manual_rollback_restores_the_previous_version()
    {
        var (install, history) = MakeInstall();
        var installer = new Installer(install, history, _ => { }, (_, _, _, _) => LaunchResult.Healthy);
        installer.Install(MakePackage(), "1.0.0", "1.1.0", TimeSpan.Zero);

        Assert.Equal(0, installer.RollBack("1.1.0"));
        Assert.Equal("old app", File.ReadAllText(Path.Combine(install, "DTechCaptureStudio.exe")));
        Assert.Equal(1, installer.RollBack("1.0.0"));
    }

    [Fact]
    public void Unsafe_package_is_not_installed()
    {
        var (install, history) = MakeInstall();
        var installer = new Installer(install, history, _ => { }, (_, _, _, _) => LaunchResult.Healthy);
        Assert.Equal(1, installer.Install(MakePackage("evil.zip", evilEntry: "../outside.txt"), "1.0.0", "1.1.0", TimeSpan.Zero));
        Assert.Equal("old app", File.ReadAllText(Path.Combine(install, "DTechCaptureStudio.exe")));
        Assert.False(File.Exists(Path.Combine(_folder, "outside.txt")));
        Assert.Equal(UpdateOutcome.Failed, history.Read()[0].Outcome);
    }

    [Fact]
    public void Corrupt_history_reads_as_empty()
    {
        string file = Path.Combine(_folder, "h.json");
        File.WriteAllText(file, "{{{");
        var history = new UpdateHistory(file);
        Assert.Empty(history.Read());
        history.Add(new UpdateHistoryEntry(DateTimeOffset.UtcNow, "1", "2", UpdateOutcome.Installed, "ok"));
        Assert.Single(history.Read());
    }
}
