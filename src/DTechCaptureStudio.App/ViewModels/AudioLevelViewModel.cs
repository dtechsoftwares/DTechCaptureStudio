using CommunityToolkit.Mvvm.ComponentModel;
using DTechCaptureStudio.Audio;
using DTechCaptureStudio.Core.Audio;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>Level meter and mute switch for one audio source while recording.</summary>
public sealed partial class AudioLevelViewModel(string name, AudioDeviceKind kind, Action<bool> setMuted) : ObservableObject
{
    public string Name { get; } = kind == AudioDeviceKind.Output ? $"System sound: {name}" : $"Microphone: {name}";

    /// <summary>0 to 100.</summary>
    [ObservableProperty]
    public partial double Level { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool HasFailed { get; set; }

    public void Update(AudioLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        // Meters fall back slowly so short peaks stay visible.
        Level = Math.Max(level.Peak * 100, Level * 0.7);
        HasFailed = level.HasFailed;
    }

    partial void OnIsMutedChanged(bool value) => setMuted(value);
}
