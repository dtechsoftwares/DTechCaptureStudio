using DTechCaptureStudio.Core.Audio;
using NAudio.CoreAudioApi;

namespace DTechCaptureStudio.Audio;

/// <summary>Lists active WASAPI endpoints.</summary>
public sealed class AudioDeviceService : IAudioDeviceService
{
    /// <inheritdoc />
    public IReadOnlyList<AudioDeviceInfo> GetDevices(AudioDeviceKind kind)
    {
        var flow = kind == AudioDeviceKind.Output ? DataFlow.Render : DataFlow.Capture;
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        if (enumerator.TryGetDefaultAudioEndpoint(flow, Role.Multimedia, out var defaultDevice))
        {
            using (defaultDevice)
            {
                defaultId = defaultDevice.ID;
            }
        }

        var list = new List<AudioDeviceInfo>();
        using var devices = enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active);
        foreach (var device in devices)
        {
            using (device)
            {
                list.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, kind, device.ID == defaultId));
            }
        }

        return list.OrderByDescending(d => d.IsDefault).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Opens a device by id, or the default one when <paramref name="id"/> is null.</summary>
    internal static MMDevice Open(AudioDeviceKind kind, string? id)
    {
        using var enumerator = new MMDeviceEnumerator();
        if (id is not null)
        {
            return enumerator.GetDevice(id);
        }

        var flow = kind == AudioDeviceKind.Output ? DataFlow.Render : DataFlow.Capture;
        return enumerator.TryGetDefaultAudioEndpoint(flow, Role.Multimedia, out var device)
            ? device
            : throw new InvalidOperationException(kind == AudioDeviceKind.Output
                ? "No speakers or headphones are enabled, so system sound cannot be recorded."
                : "No microphone is connected or enabled.");
    }
}
