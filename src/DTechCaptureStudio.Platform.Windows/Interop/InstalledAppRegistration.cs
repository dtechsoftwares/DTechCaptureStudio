using Microsoft.Win32;

namespace DTechCaptureStudio.Platform.Windows.Interop;

/// <summary>
/// The per-user entry the setup program writes under "Installed apps". The in-app updater replaces files
/// without running setup again, so it refreshes the version shown there itself.
/// </summary>
public static class InstalledAppRegistration
{
    /// <summary>Must match AppId in installer/DTechCaptureStudio.iss.</summary>
    public const string SetupAppId = "{B3013764-0E0C-44C5-A621-8622A3E6D8AD}";

    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + SetupAppId + "_is1";

    /// <summary>Updates DisplayVersion if the app was installed by setup. Returns false when there is no entry.</summary>
    public static bool UpdateDisplayVersion(string version)
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey, writable: true);
        if (key is null)
        {
            return false;
        }

        key.SetValue("DisplayVersion", version, RegistryValueKind.String);
        return true;
    }
}
