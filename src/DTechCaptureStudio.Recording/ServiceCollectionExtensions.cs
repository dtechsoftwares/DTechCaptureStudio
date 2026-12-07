using DTechCaptureStudio.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace DTechCaptureStudio.Recording;

/// <summary>DI registration for recording.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the recording service. Requires capture and infrastructure services.</summary>
    public static IServiceCollection AddDTechRecording(this IServiceCollection services)
    {
        services.AddSingleton<RecordingJournal>();
        services.AddSingleton<IRecordingService, RecordingService>();
        return services;
    }
}
