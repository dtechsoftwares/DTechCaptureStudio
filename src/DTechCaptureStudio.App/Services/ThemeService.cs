using System.Windows;
using System.Windows.Media;
using DTechCaptureStudio.Core.Settings;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace DTechCaptureStudio.App.Services;

/// <summary>Applies the light or dark colour palette at runtime.</summary>
public interface IThemeService
{
    /// <summary>The theme the user chose (may be <see cref="AppTheme.System"/>).</summary>
    AppTheme Current { get; }

    /// <summary>The palette actually showing: <see cref="AppTheme.Dark"/> or <see cref="AppTheme.Light"/>.</summary>
    AppTheme Effective { get; }

    /// <summary>
    /// Swaps our colour dictionary and the WPF UI control palette. Styles use DynamicResource, so open windows
    /// update immediately. With <see cref="AppTheme.System"/> it also follows later changes of the Windows app mode.
    /// </summary>
    void Apply(AppTheme theme);
}

/// <inheritdoc />
public sealed class ThemeService : IThemeService
{
    /// <summary>The brand accent, also handed to the WPF UI controls (focus rings, checked boxes, sliders).</summary>
    public static readonly Color Accent = Color.FromRgb(0x38, 0x84, 0xFF);

    private const string ColorsPrefix = "Themes/Colors.";
    private bool _listening;

    /// <inheritdoc />
    public AppTheme Current { get; private set; } = AppTheme.System;

    /// <inheritdoc />
    public AppTheme Effective { get; private set; } = AppTheme.Dark;

    /// <inheritdoc />
    public void Apply(AppTheme theme)
    {
        Current = theme;
        Effective = theme == AppTheme.System ? ReadWindowsAppMode() : theme;

        SwapColors(Effective);

        var fluent = Effective == AppTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark;
        ApplicationThemeManager.Apply(fluent, WindowBackdropType.None, updateAccent: false);
        ApplicationAccentColorManager.Apply(Accent, fluent, systemGlassColor: false, systemAccentColor: false);

        if (theme == AppTheme.System && !_listening)
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _listening = true;
        }
        else if (theme != AppTheme.System && _listening)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _listening = false;
        }
    }

    /// <summary>Windows stores the app mode as AppsUseLightTheme (1 = light, 0 = dark; missing means light).</summary>
    internal static AppTheme ReadWindowsAppMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0 ? AppTheme.Dark : AppTheme.Light;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || Current != AppTheme.System)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            return;
        }

        dispatcher.BeginInvoke(() =>
        {
            if (Current == AppTheme.System && ReadWindowsAppMode() != Effective)
            {
                Apply(AppTheme.System);
            }
        });
    }

    private static void SwapColors(AppTheme palette)
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/DTechCaptureStudio;component/{ColorsPrefix}{palette}.xaml", UriKind.Absolute),
        };

        int index = -1;
        for (int i = 0; i < dictionaries.Count; i++)
        {
            if (dictionaries[i].Source?.OriginalString.Contains(ColorsPrefix, StringComparison.OrdinalIgnoreCase) == true)
            {
                index = i;
                break;
            }
        }

        if (index >= 0)
        {
            dictionaries[index] = replacement;
        }
        else
        {
            dictionaries.Insert(0, replacement);
        }
    }
}
