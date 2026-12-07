using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Storage;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>A quality preset with its estimated output for 1080p60, for the home dashboard.</summary>
public sealed record PresetSummary(string Name, string Description, string Estimate, bool IsDefault);

/// <summary>Home dashboard.</summary>
public sealed partial class HomeViewModel : PageViewModel
{
    private readonly INavigationService _navigation;
    private readonly ISettingsService _settings;
    private readonly IStorageInfoService _storage;
    private readonly IAppPaths _paths;
    private readonly IDialogService _dialogs;

    public HomeViewModel(
        INavigationService navigation,
        ISettingsService settings,
        IStorageInfoService storage,
        IAppPaths paths,
        IDialogService dialogs,
        AppInfo appInfo)
    {
        _navigation = navigation;
        _settings = settings;
        _storage = storage;
        _paths = paths;
        _dialogs = dialogs;
        AppInfo = appInfo;
    }

    /// <inheritdoc />
    public override string Title => "Home";

    public AppInfo AppInfo { get; }

    [ObservableProperty]
    public partial string Greeting { get; private set; } = "Welcome";

    [ObservableProperty]
    public partial string RecordingsFolder { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StorageSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial double StorageUsedPercent { get; private set; }

    [ObservableProperty]
    public partial bool IsStorageLow { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PresetSummary> Presets { get; private set; } = [];

    /// <summary>Refreshes storage and presets each time the dashboard is shown.</summary>
    public override void OnNavigatedTo()
    {
        Greeting = DateTime.Now.Hour switch
        {
            < 12 => "Good morning",
            < 18 => "Good afternoon",
            _ => "Good evening",
        };

        var current = _settings.Current;
        RecordingsFolder = current.Storage.RecordingsFolder ?? _paths.DefaultRecordingsFolder;

        var snapshot = _storage.TryGetSnapshot(RecordingsFolder);
        if (snapshot is null)
        {
            StorageSummary = "Drive information is not available for this folder.";
            StorageUsedPercent = 0;
            IsStorageLow = false;
        }
        else
        {
            StorageSummary = string.Create(
                CultureInfo.CurrentCulture,
                $"{FormatBytes(snapshot.FreeBytes)} free of {FormatBytes(snapshot.TotalBytes)} on {snapshot.DriveName}");
            StorageUsedPercent = snapshot.UsedFraction * 100;

            // Below 10 GB is roughly 20 minutes of 4K60 at Professional quality.
            IsStorageLow = snapshot.FreeBytes < 10L * 1024 * 1024 * 1024;
        }

        Presets = RecordingQualityPresets.All
            .Select(p => new PresetSummary(
                p.DisplayName,
                p.Description,
                DescribeEstimate(p),
                string.Equals(p.Id, current.Recording.QualityPresetId, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    [RelayCommand]
    private void Navigate(PageKey key) => _navigation.NavigateTo(key);

    [RelayCommand]
    private void OpenRecordingsFolder() => _dialogs.OpenFolder(RecordingsFolder);

    private static string DescribeEstimate(RecordingQualityPreset preset)
    {
        if (preset.RateControl == RateControlMode.Lossless)
        {
            return "Size depends on content";
        }

        var output = Resolution.FullHd1080;
        const int fps = 60;
        int kbps = preset.EstimateBitrateKbps(output, fps);
        long perMinute = preset.EstimateFileSizeBytes(output, fps, TimeSpan.FromMinutes(1));
        return string.Create(
            CultureInfo.CurrentCulture,
            $"About {kbps / 1000.0:0.#} Mbit/s, {FormatBytes(perMinute)} per minute at 1080p60");
    }

    internal static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{value:0.#} {units[unit]}");
    }
}
