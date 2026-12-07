using System.Net.Http;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Updater;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>Updates page: current and latest version, notes, size, download and install, rollback and history.</summary>
public sealed partial class UpdatesViewModel : PageViewModel, IDisposable
{
    private readonly UpdateCoordinator _updates;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly ILogger<UpdatesViewModel> _logger;
    private CancellationTokenSource? _download;
    private string? _packagePath;

    public UpdatesViewModel(UpdateCoordinator updates, ISettingsService settings, IDialogService dialogs, AppInfo appInfo, ILogger<UpdatesViewModel> logger)
    {
        _updates = updates;
        _settings = settings;
        _dialogs = dialogs;
        _logger = logger;
        CurrentVersion = appInfo.Version;
    }

    /// <inheritdoc />
    public override string Title => "Updates";

    public string CurrentVersion { get; }

    public string Channel => _settings.Current.Updates.Channel.ToString();

    public ObservableCollection<UpdateHistoryEntry> History { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate), nameof(LatestVersion), nameof(ReleaseDate), nameof(ReleaseNotes), nameof(DownloadSize))]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    public partial AvailableUpdate? Update { get; set; }

    public bool HasUpdate => Update is not null;

    public string? LatestVersion => Update?.Version.ToString();

    public string? ReleaseDate => Update?.Manifest.ReleasedUtc.ToLocalTime().ToString("D", CultureInfo.CurrentCulture);

    public string? ReleaseNotes => Update is { } u ? (string.IsNullOrWhiteSpace(u.Manifest.Notes) ? "No release notes." : u.Manifest.Notes) : null;

    public string? DownloadSize => Update is { } u ? LibraryItemViewModel.FormatSize(u.Manifest.Package.Size) : null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand), nameof(DownloadCommand), nameof(InstallCommand), nameof(CancelDownloadCommand), nameof(RollBackCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsDownloaded { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Check for updates to see whether a newer version is available.";

    [ObservableProperty]
    public partial bool HasError { get; set; }

    public static bool CanRollBackNow => UpdateCoordinator.CanRollBack;

    public override void OnNavigatedTo()
    {
        Update = _updates.LastCheck?.Update;
        if (_updates.LastCheck is { } last)
        {
            Status = last.Message;
        }

        OnPropertyChanged(nameof(Channel));
        LoadHistory();
    }

    private bool CanCheck() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        IsBusy = true;
        HasError = false;
        Status = "Checking GitHub for updates…";
        try
        {
            var result = await _updates.CheckAsync().ConfigureAwait(true);
            Update = result.Update;
            IsDownloaded = false;
            Status = result.Message;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UpdateVerificationException or FormatException or IOException)
        {
            LogError(ex, "Update check failed");
            HasError = true;
            Status = ex is HttpRequestException or TaskCanceledException
                ? "Could not reach GitHub. Check your internet connection and try again."
                : $"The update check failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDownload() => Update is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        IsBusy = true;
        HasError = false;
        Progress = 0;
        _download = new CancellationTokenSource();
        try
        {
            Status = "Downloading…";
            _packagePath = await _updates.DownloadAsync(Update!, new Progress<double>(p =>
            {
                Progress = p * 100;
                Status = string.Create(CultureInfo.CurrentCulture, $"Downloading… {p:P0}");
            }), _download.Token).ConfigureAwait(true);
            IsDownloaded = true;
            Status = "Downloaded and verified (signature and SHA-256). Install when you are ready; the app will restart.";
        }
        catch (OperationCanceledException)
        {
            Status = "Download cancelled.";
        }
        catch (Exception ex) when (ex is HttpRequestException or UpdateVerificationException or IOException or UnauthorizedAccessException)
        {
            LogError(ex, "Update download failed");
            HasError = true;
            Status = ex is UpdateVerificationException
                ? $"The download was rejected: {ex.Message} Nothing was installed."
                : $"The download failed: {ex.Message}";
            _updates.History.Add(new UpdateHistoryEntry(DateTimeOffset.UtcNow, CurrentVersion, Update!.Version.ToString(),
                ex is UpdateVerificationException ? UpdateOutcome.VerificationFailed : UpdateOutcome.Failed, ex.Message));
            LoadHistory();
        }
        finally
        {
            _download.Dispose();
            _download = null;
            IsBusy = false;
        }
    }

    private bool CanCancelDownload() => IsBusy && _download is not null;

    [RelayCommand(CanExecute = nameof(CanCancelDownload))]
    private void CancelDownload() => _download?.Cancel();

    private bool CanInstall() => IsDownloaded && _packagePath is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private void Install()
    {
        if (!_dialogs.Confirm("Install update",
                $"Install version {LatestVersion}? DTECH CAPTURE STUDIO will close and restart. Your settings and recordings are kept, and the current version is kept so you can go back."))
        {
            return;
        }

        if (_updates.StartInstall(Update!, _packagePath!, out string? reason))
        {
            Application.Current.Shutdown(0);
            return;
        }

        HasError = true;
        Status = reason ?? "The update could not start.";
        LoadHistory();
    }

    private bool CanRollBack() => UpdateCoordinator.CanRollBack && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRollBack))]
    private void RollBack()
    {
        if (!_dialogs.Confirm("Go back to the previous version",
                "Restore the version that was installed before the last update? The app will close and restart. Settings and recordings are kept."))
        {
            return;
        }

        if (_updates.StartRollBack(out string? reason))
        {
            Application.Current.Shutdown(0);
            return;
        }

        HasError = true;
        Status = reason ?? "Going back could not start.";
    }

    public void Dispose()
    {
        _download?.Cancel();
        _download?.Dispose();
    }

    private void LoadHistory()
    {
        History.Clear();
        foreach (var entry in _updates.History.Read())
        {
            History.Add(entry);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private partial void LogError(Exception exception, string message);
}
