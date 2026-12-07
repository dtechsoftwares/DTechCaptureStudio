using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Storage;
using DTechCaptureStudio.Infrastructure.Data;
using DTechCaptureStudio.Infrastructure.Settings;
using DTechCaptureStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace DTechCaptureStudio.Infrastructure;

/// <summary>Registers infrastructure services.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Adds paths, settings, database and storage services.</summary>
    public static IServiceCollection AddDTechInfrastructure(this IServiceCollection services, IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        services.AddSingleton(paths);
        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton<ISettingsService, JsonSettingsService>();
        services.AddSingleton<IDbConnectionFactory, SqliteConnectionFactory>();
        services.AddSingleton<IDatabaseMigrator, MigrationRunner>();
        services.AddSingleton<IStorageInfoService, StorageInfoService>();
        services.AddSingleton<IRecordingRepository, RecordingRepository>();
        return services;
    }
}
