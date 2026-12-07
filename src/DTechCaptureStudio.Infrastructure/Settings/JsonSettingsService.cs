using System.Text.Json;
using System.Text.Json.Serialization;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Infrastructure.Settings;

/// <summary>
/// Stores <see cref="AppSettings"/> as JSON. Writes go to a temporary file that then replaces the real
/// one, so a crash or power loss during save never leaves a half-written settings file. A file that
/// cannot be read is kept aside as <c>settings.corrupt-*.json</c> for diagnosis and defaults are used.
/// </summary>
public sealed partial class JsonSettingsService : ISettingsService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly IAppPaths _paths;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AppSettings _current = new();

    public JsonSettingsService(IAppPaths paths, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    /// <inheritdoc />
    public AppSettings Current => Volatile.Read(ref _current);

    /// <inheritdoc />
    public event EventHandler<AppSettings>? Changed;

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            string path = _paths.SettingsFilePath;
            if (!File.Exists(path))
            {
                LogNoSettingsFile(path);
                Volatile.Write(ref _current, new AppSettings());
                return;
            }

            try
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                var loaded = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken)
                    ?? throw new JsonException("Settings file is empty.");
                Volatile.Write(ref _current, loaded.Normalize());
                LogSettingsLoaded(path);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                string backup = Path.Combine(
                    Path.GetDirectoryName(path)!,
                    $"settings.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
                File.Move(path, backup, overwrite: true);
                LogSettingsCorrupt(ex, backup);
                Volatile.Write(ref _current, new AppSettings());
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            string path = _paths.SettingsFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tempPath = path + ".tmp";

            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, normalized, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, path, overwrite: true);
            Volatile.Write(ref _current, normalized);
            LogSettingsSaved(path);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, normalized);
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Information, Message = "No settings file at {Path}; using defaults")]
    private partial void LogNoSettingsFile(string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Settings loaded from {Path}")]
    private partial void LogSettingsLoaded(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings file was unreadable and was moved to {Backup}; using defaults")]
    private partial void LogSettingsCorrupt(Exception exception, string backup);

    [LoggerMessage(Level = LogLevel.Information, Message = "Settings saved to {Path}")]
    private partial void LogSettingsSaved(string path);
}
