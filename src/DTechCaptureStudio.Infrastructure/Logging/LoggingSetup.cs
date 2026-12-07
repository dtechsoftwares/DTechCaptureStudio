using System.Globalization;
using DTechCaptureStudio.Core.Abstractions;
using Serilog;
using Serilog.Events;

namespace DTechCaptureStudio.Infrastructure.Logging;

/// <summary>Builds the application's Serilog logger.</summary>
public static class LoggingSetup
{
    /// <summary>Daily log files kept before the oldest is deleted.</summary>
    public const int RetainedFileCount = 14;

    /// <summary>Size at which a log file rolls over to a new one.</summary>
    public const long FileSizeLimitBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Creates a logger that writes structured text to <c>logs\capture-studio-YYYYMMDD.log</c> on a
    /// background thread, so logging never blocks capture or the UI.
    /// </summary>
    public static Serilog.ILogger CreateLogger(IAppPaths paths, string appVersion)
    {
        Directory.CreateDirectory(paths.LogsFolder);

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("AppVersion", appVersion)
            .WriteTo.Async(sink => sink.File(
                Path.Combine(paths.LogsFolder, "capture-studio-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: RetainedFileCount,
                fileSizeLimitBytes: FileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                formatProvider: CultureInfo.InvariantCulture,
                shared: false,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"))
            .CreateLogger();
    }
}
