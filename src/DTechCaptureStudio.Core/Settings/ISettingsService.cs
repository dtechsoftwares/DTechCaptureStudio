namespace DTechCaptureStudio.Core.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/>.</summary>
public interface ISettingsService
{
    /// <summary>The settings currently in effect. Never null.</summary>
    AppSettings Current { get; }

    /// <summary>Raised after settings were saved successfully.</summary>
    event EventHandler<AppSettings>? Changed;

    /// <summary>Loads settings from storage, falling back to defaults when the file is missing or unreadable.</summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Normalizes and persists <paramref name="settings"/>, then makes them current.</summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
