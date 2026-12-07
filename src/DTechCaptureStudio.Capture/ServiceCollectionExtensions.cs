using DTechCaptureStudio.Capture.Discovery;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.DependencyInjection;

namespace DTechCaptureStudio.Capture;

/// <summary>DI registration for capture services.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the shared GPU device, clock, discovery services and the capture source factory.</summary>
    public static IServiceCollection AddDTechCapture(this IServiceCollection services)
    {
        services.AddSingleton<GraphicsDevice>();
        services.AddSingleton<IMediaClock, PerformanceCounterClock>();
        services.AddSingleton<IMonitorService, MonitorService>();
        services.AddSingleton<IWindowEnumerationService, WindowEnumerationService>();
        services.AddSingleton<ICaptureSourceFactory, CaptureSourceFactory>();
        return services;
    }
}
