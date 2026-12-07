using System.Windows;
using DTechCaptureStudio.Core.Settings;

namespace DTechCaptureStudio.App.Services;

/// <summary>Applies the light or dark colour palette at runtime.</summary>
public interface IThemeService
{
    /// <summary>The theme currently applied.</summary>
    AppTheme Current { get; }

    /// <summary>Swaps the colour dictionary. Styles use DynamicResource, so open windows update immediately.</summary>
    void Apply(AppTheme theme);
}

/// <inheritdoc />
public sealed class ThemeService : IThemeService
{
    private const string ColorsPrefix = "Themes/Colors.";

    /// <inheritdoc />
    public AppTheme Current { get; private set; } = AppTheme.Dark;

    /// <inheritdoc />
    public void Apply(AppTheme theme)
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/DTechCaptureStudio;component/{ColorsPrefix}{theme}.xaml", UriKind.Absolute),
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

        Current = theme;
    }
}
