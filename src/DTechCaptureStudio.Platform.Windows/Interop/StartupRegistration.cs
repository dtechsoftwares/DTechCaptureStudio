using Microsoft.Win32;

namespace DTechCaptureStudio.Platform.Windows.Interop;

/// <summary>Per-user "start when I sign in" entry (HKCU Run). Needs no administrator rights.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DTechCaptureStudio";

    /// <summary>Command-line flag the entry passes so the app starts in the tray.</summary>
    public const string StartupArgument = "--startup";

    /// <summary>True when the entry exists and points at <paramref name="exePath"/>.</summary>
    public static bool IsEnabled(string exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string value && value.Contains(exePath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Adds or removes the entry for <paramref name="exePath"/>.</summary>
    public static void Set(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            key.SetValue(ValueName, $"\"{exePath}\" {StartupArgument}", RegistryValueKind.String);
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName);
        }
    }
}
