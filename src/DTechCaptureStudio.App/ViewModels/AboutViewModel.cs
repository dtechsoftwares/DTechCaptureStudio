using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Abstractions;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>About page: version, environment, privacy statement and licences.</summary>
public sealed partial class AboutViewModel : PageViewModel
{
    private readonly IAppPaths _paths;
    private readonly IDialogService _dialogs;

    public AboutViewModel(AppInfo appInfo, IAppPaths paths, IDialogService dialogs)
    {
        AppInfo = appInfo;
        _paths = paths;
        _dialogs = dialogs;
        ThirdPartyNotices = LoadNotices();
    }

    /// <inheritdoc />
    public override string Title => "About";

    public AppInfo AppInfo { get; }

    public string DataFolder => _paths.DataFolder;

    /// <summary>Licence notices for bundled open-source components.</summary>
    public string ThirdPartyNotices { get; }

    [RelayCommand]
    private void OpenDataFolder() => _dialogs.OpenFolder(_paths.DataFolder);

    [RelayCommand]
    private void OpenLogsFolder() => _dialogs.OpenFolder(_paths.LogsFolder);

    private static string LoadNotices()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md");
        return File.Exists(path)
            ? File.ReadAllText(path)
            : "The third-party notices file is missing from this installation.";
    }
}
