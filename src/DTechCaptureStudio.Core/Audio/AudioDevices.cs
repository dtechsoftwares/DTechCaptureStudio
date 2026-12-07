namespace DTechCaptureStudio.Core.Audio;

/// <summary>Whether a device plays sound (captured by loopback) or records it.</summary>
public enum AudioDeviceKind
{
    /// <summary>Speakers or headphones; recording one captures what the PC plays.</summary>
    Output,

    /// <summary>Microphone or line in.</summary>
    Input,
}

/// <summary>An active audio endpoint.</summary>
public sealed record AudioDeviceInfo(string Id, string Name, AudioDeviceKind Kind, bool IsDefault)
{
    public override string ToString() => IsDefault ? $"{Name} (default)" : Name;
}

/// <summary>Lists audio endpoints.</summary>
public interface IAudioDeviceService
{
    /// <summary>Active devices of <paramref name="kind"/>, default first.</summary>
    IReadOnlyList<AudioDeviceInfo> GetDevices(AudioDeviceKind kind);
}

/// <summary>One audio source to record.</summary>
/// <param name="Kind">Output (loopback) or input.</param>
/// <param name="DeviceId">Device id, or null for the Windows default.</param>
/// <param name="Volume">Gain, 0 to 2.</param>
public sealed record AudioSourceRequest(AudioDeviceKind Kind, string? DeviceId, double Volume);

/// <summary>Audio part of a recording; no sources means a silent video with no audio track.</summary>
public sealed record AudioRequest(IReadOnlyList<AudioSourceRequest> Sources, int BitrateKbps)
{
    public static AudioRequest None { get; } = new([], 192);

    public bool HasAudio => Sources.Count > 0;
}
