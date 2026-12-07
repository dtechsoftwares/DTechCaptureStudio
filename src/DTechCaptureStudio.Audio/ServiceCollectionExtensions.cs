using DTechCaptureStudio.Core.Audio;
using Microsoft.Extensions.DependencyInjection;

namespace DTechCaptureStudio.Audio;

/// <summary>DI registration for audio.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDTechAudio(this IServiceCollection services)
    {
        services.AddSingleton<IAudioDeviceService, AudioDeviceService>();
        return services;
    }
}
