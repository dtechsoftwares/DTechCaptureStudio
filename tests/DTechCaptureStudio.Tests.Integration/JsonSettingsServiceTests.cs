using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Infrastructure.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Integration;

public class JsonSettingsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_file_loads_defaults()
    {
        using var temp = new TempFolder();
        using var service = new JsonSettingsService(TestPaths.Create(temp), NullLogger<JsonSettingsService>.Instance);

        await service.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), service.Current);
    }

    [Fact]
    public async Task Saved_settings_survive_reload()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);
        var changed = new AppSettings
        {
            General = new GeneralSettings { Theme = AppTheme.Light, StartMinimized = true },
            Storage = new StorageSettings { RecordingsFolder = Path.Combine(temp.Path, "out") },
            Updates = new UpdateSettings { Channel = UpdateChannel.Beta },
        };

        using (var writer = new JsonSettingsService(paths, NullLogger<JsonSettingsService>.Instance))
        {
            await writer.SaveAsync(changed, Ct);
        }

        using var reader = new JsonSettingsService(paths, NullLogger<JsonSettingsService>.Instance);
        await reader.LoadAsync(Ct);

        Assert.Equal(changed.Normalize(), reader.Current);
        Assert.False(File.Exists(paths.SettingsFilePath + ".tmp"));
    }

    [Fact]
    public async Task Enums_are_written_as_readable_strings()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);
        using var service = new JsonSettingsService(paths, NullLogger<JsonSettingsService>.Instance);

        await service.SaveAsync(new AppSettings { General = new GeneralSettings { Theme = AppTheme.Light } }, Ct);

        string json = await File.ReadAllTextAsync(paths.SettingsFilePath, Ct);
        Assert.Contains("\"theme\": \"Light\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Corrupt_file_is_kept_aside_and_defaults_are_used()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);
        Directory.CreateDirectory(paths.DataFolder);
        await File.WriteAllTextAsync(paths.SettingsFilePath, "{ this is not json", Ct);
        using var service = new JsonSettingsService(paths, NullLogger<JsonSettingsService>.Instance);

        await service.LoadAsync(Ct);

        Assert.Equal(new AppSettings(), service.Current);
        Assert.False(File.Exists(paths.SettingsFilePath));
        Assert.Single(Directory.GetFiles(paths.DataFolder, "settings.corrupt-*.json"));
    }

    [Fact]
    public async Task Hand_edited_invalid_values_are_normalized_on_load()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);
        Directory.CreateDirectory(paths.DataFolder);
        await File.WriteAllTextAsync(paths.SettingsFilePath, """
            {
              // comments and trailing commas are tolerated
              "recording": { "countdownSeconds": 999, "qualityPresetId": "ultra" },
            }
            """, Ct);
        using var service = new JsonSettingsService(paths, NullLogger<JsonSettingsService>.Instance);

        await service.LoadAsync(Ct);

        Assert.Equal(RecordingSettings.MaxCountdownSeconds, service.Current.Recording.CountdownSeconds);
        Assert.Equal("high", service.Current.Recording.QualityPresetId);
        Assert.NotNull(service.Current.General);
    }

    [Fact]
    public async Task Save_raises_changed_with_normalized_settings()
    {
        using var temp = new TempFolder();
        using var service = new JsonSettingsService(TestPaths.Create(temp), NullLogger<JsonSettingsService>.Instance);
        AppSettings? raised = null;
        service.Changed += (_, s) => raised = s;

        await service.SaveAsync(new AppSettings { Recording = new RecordingSettings { CountdownSeconds = -1 } }, Ct);

        Assert.NotNull(raised);
        Assert.Equal(0, raised.Recording.CountdownSeconds);
        Assert.Same(raised, service.Current);
    }
}
