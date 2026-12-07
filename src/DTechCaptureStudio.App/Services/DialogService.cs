using System.Windows;
using Microsoft.Win32;

namespace DTechCaptureStudio.App.Services;

/// <summary>Shows system dialogs. Abstracted so view models stay testable.</summary>
public interface IDialogService
{
    /// <summary>Lets the user pick a folder. Returns null when cancelled.</summary>
    string? PickFolder(string title, string? initialFolder);

    /// <summary>Shows an error message.</summary>
    void ShowError(string title, string message);

    /// <summary>Opens a folder in File Explorer, creating it first if needed.</summary>
    void OpenFolder(string folder);

    /// <summary>Opens Explorer with <paramref name="file"/> selected.</summary>
    void ShowInFolder(string file);
}

/// <inheritdoc />
public sealed class DialogService : IDialogService
{
    /// <inheritdoc />
    public string? PickFolder(string title, string? initialFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false,
        };

        if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }

        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    /// <inheritdoc />
    public void ShowError(string title, string message) =>
        MessageBox.Show(Application.Current.MainWindow!, message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    /// <inheritdoc />
    public void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            ArgumentList = { folder },
            UseShellExecute = false,
        });
    }

    /// <inheritdoc />
    public void ShowInFolder(string file)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{file}\"",
            UseShellExecute = false,
        });
    }
}
