using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.App.Views;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Recording;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>Recordings library: browse, search, filter, sort, play, rename and delete.</summary>
public sealed partial class LibraryViewModel : PageViewModel, IDisposable
{
    private readonly LibraryService _library;
    private readonly IRecordingService _recorder;
    private readonly IDialogService _dialogs;
    private readonly ISystemClock _clock;
    private readonly INavigationService _navigation;
    private readonly ILogger<LibraryViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private List<LibraryItemViewModel> _all = [];
    private CancellationTokenSource? _thumbnails;

    public LibraryViewModel(
        LibraryService library, IRecordingService recorder, IDialogService dialogs, ISystemClock clock, INavigationService navigation,
        ILogger<LibraryViewModel> logger)
    {
        _library = library;
        _recorder = recorder;
        _dialogs = dialogs;
        _clock = clock;
        _navigation = navigation;
        _logger = logger;
        _recorder.Completed += OnRecordingCompleted;
    }

    /// <inheritdoc />
    public override string Title => "Recordings Library";

    public ObservableCollection<LibraryItemViewModel> Items { get; } = [];

    public IReadOnlyList<LibraryDateFilter> DateFilters { get; } = Enum.GetValues<LibraryDateFilter>();

    public IReadOnlyList<LibraryResolutionFilter> ResolutionFilters { get; } = Enum.GetValues<LibraryResolutionFilter>();

    public IReadOnlyList<LibraryDurationFilter> DurationFilters { get; } = Enum.GetValues<LibraryDurationFilter>();

    public IReadOnlyList<LibrarySort> Sorts { get; } = Enum.GetValues<LibrarySort>();

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial LibraryDateFilter DateFilter { get; set; }

    [ObservableProperty]
    public partial LibraryResolutionFilter ResolutionFilter { get; set; }

    [ObservableProperty]
    public partial LibraryDurationFilter DurationFilter { get; set; }

    [ObservableProperty]
    public partial LibrarySort Sort { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(OpenExternallyCommand), nameof(ShowInFolderCommand), nameof(StartRenameCommand),
        nameof(DeleteCommand), nameof(RemoveFromLibraryCommand), nameof(EditCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial LibraryItemViewModel? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmRenameCommand))]
    [NotifyPropertyChangedFor(nameof(RenameError))]
    public partial string RenameText { get; set; } = string.Empty;

    public string? RenameError => IsRenaming ? LibraryFileNames.Validate(RenameText) : null;

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public override void OnNavigatedTo() => _ = LoadAsync();

    public override void OnNavigatedFrom() => _thumbnails?.Cancel();

    partial void OnSearchChanged(string? value) => ApplyQuery();

    partial void OnDateFilterChanged(LibraryDateFilter value) => ApplyQuery();

    partial void OnResolutionFilterChanged(LibraryResolutionFilter value) => ApplyQuery();

    partial void OnDurationFilterChanged(LibraryDurationFilter value) => ApplyQuery();

    partial void OnSortChanged(LibrarySort value) => ApplyQuery();

    partial void OnSelectedChanged(LibraryItemViewModel? value) => IsRenaming = false;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            // Pick up videos saved to the recordings folder outside the app (or before it had a library).
            try
            {
                var (added, _) = await _library.ImportFolderAsync(_library.RecordingsFolder, _recorder.Current?.FilePath).ConfigureAwait(true);
                if (added > 0)
                {
                    HasError = false;
                    Status = $"Found {added} new video{(added == 1 ? string.Empty : "s")} in your recordings folder.";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogFolderSyncFailed(ex);
            }

            var entries = await _library.GetAllAsync().ConfigureAwait(true);
            long? selectedId = Selected?.Entry.Id;
            _all = entries.Select(e => new LibraryItemViewModel(e)).ToList();
            ApplyQuery();
            Selected = Items.FirstOrDefault(i => i.Entry.Id == selectedId);
            _ = LoadThumbnailsAsync();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or InvalidOperationException)
        {
            ShowError("The library could not be loaded.", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        string? folder = _dialogs.PickFolder("Add videos from a folder", _library.RecordingsFolder);
        if (folder is null)
        {
            return;
        }

        IsBusy = true;
        Status = "Reading videos…";
        try
        {
            var (added, skipped) = await _library.ImportFolderAsync(folder).ConfigureAwait(true);
            HasError = false;
            Status = skipped == 0
                ? $"Added {added} video{(added == 1 ? string.Empty : "s")}."
                : $"Added {added}; skipped {skipped} that Windows cannot read.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            ShowError("Import failed.", ex);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync().ConfigureAwait(true);
    }

    private bool CanUseFile() => Selected is { Exists: true };

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void Play() => new PlayerWindow(Selected!.Entry.FilePath, Selected.Title) { Owner = System.Windows.Application.Current.MainWindow }.Show();

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void OpenExternally() => _dialogs.OpenWithDefaultApp(Selected!.Entry.FilePath);

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void ShowInFolder() => _dialogs.ShowInFolder(Selected!.Entry.FilePath);

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void Edit()
    {
        EditorRequest.Path = Selected!.Entry.FilePath;
        _navigation.NavigateTo(PageKey.Editor);
    }

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void StartRename()
    {
        RenameText = Selected!.Title;
        IsRenaming = true;
        OnPropertyChanged(nameof(RenameError));
    }

    [RelayCommand]
    private void CancelRename() => IsRenaming = false;

    private bool CanConfirmRename() => IsRenaming && LibraryFileNames.Validate(RenameText) is null;

    [RelayCommand(CanExecute = nameof(CanConfirmRename))]
    private async Task ConfirmRenameAsync()
    {
        var item = Selected!;
        var result = await _library.RenameAsync(item.Entry, RenameText).ConfigureAwait(true);
        if (result.Succeeded)
        {
            item.Entry = result.Entry!;
            IsRenaming = false;
            HasError = false;
            Status = $"Renamed to {item.FileName}.";
            ApplyQuery();
            Selected = item;
        }
        else
        {
            HasError = true;
            Status = result.Error;
        }
    }

    private bool CanRemove() => Selected is not null;

    /// <summary>Moves the video to the Recycle Bin after the user confirms, and removes it from the library.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task DeleteAsync()
    {
        var item = Selected!;
        if (!item.Exists)
        {
            await RemoveFromLibraryAsync().ConfigureAwait(true);
            return;
        }

        if (!_dialogs.Confirm("Delete recording",
                $"Move \"{item.FileName}\" to the Recycle Bin?\n\nYou can restore it from the Recycle Bin later."))
        {
            return;
        }

        await RemoveAsync(item, deleteFile: true).ConfigureAwait(true);
    }

    /// <summary>Forgets the recording but leaves the video file where it is.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveFromLibraryAsync()
    {
        var item = Selected!;
        if (!_dialogs.Confirm("Remove from library", $"Remove \"{item.Title}\" from the library?\n\nThe video file is not deleted."))
        {
            return;
        }

        await RemoveAsync(item, deleteFile: false).ConfigureAwait(true);
    }

    public void Dispose()
    {
        _recorder.Completed -= OnRecordingCompleted;
        _thumbnails?.Cancel();
        _thumbnails?.Dispose();
    }

    private async Task RemoveAsync(LibraryItemViewModel item, bool deleteFile)
    {
        try
        {
            var result = await _library.RemoveAsync(item.Entry, deleteFile).ConfigureAwait(true);
            if (!result.Succeeded)
            {
                HasError = true;
                Status = result.Error;
                return;
            }

            _all.Remove(item);
            ApplyQuery();
            HasError = false;
            Status = deleteFile ? $"Moved {item.FileName} to the Recycle Bin." : $"Removed {item.Title} from the library.";
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            ShowError("The recording could not be removed.", ex);
        }
    }

    private void ApplyQuery()
    {
        var query = new LibraryQuery(Search, DateFilter, ResolutionFilter, DurationFilter, Sort);
        var byId = _all.ToDictionary(i => i.Entry.Id);
        var shown = query.Apply(_all.Select(i => i.Entry), _clock.Now).Select(e => byId[e.Id]).ToList();
        var selected = Selected;
        Items.Clear();
        foreach (var item in shown)
        {
            Items.Add(item);
        }

        if (selected is not null && Items.Contains(selected))
        {
            Selected = selected;
        }

        long total = shown.Sum(i => i.Entry.SizeBytes);
        Summary = shown.Count == _all.Count
            ? $"{_all.Count} recording{(_all.Count == 1 ? string.Empty : "s")} · {LibraryItemViewModel.FormatSize(total)}"
            : $"{shown.Count} of {_all.Count} recordings · {LibraryItemViewModel.FormatSize(total)}";
    }

    private async Task LoadThumbnailsAsync()
    {
        _thumbnails?.Cancel();
        _thumbnails?.Dispose();
        _thumbnails = new CancellationTokenSource();
        var token = _thumbnails.Token;
        foreach (var item in _all.ToList())
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                string? path = await _library.EnsureThumbnailAsync(item.Entry, token).ConfigureAwait(true);
                if (path is not null)
                {
                    item.Entry = item.Entry with { ThumbnailPath = path };
                    item.Thumbnail = LoadImage(path);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static BitmapImage LoadImage(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void OnRecordingCompleted(object? sender, RecordingResult result) => _dispatcher.InvokeAsync(LoadAsync);

    private void ShowError(string message, Exception ex)
    {
        LogError(ex, message);
        HasError = true;
        Status = $"{message} ({ex.Message})";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the recordings folder")]
    private partial void LogFolderSyncFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private partial void LogError(Exception exception, string message);
}

/// <summary>Hands a file from the library to the editor page.</summary>
public static class EditorRequest
{
    /// <summary>File the editor should open next, or null.</summary>
    public static string? Path { get; set; }
}
