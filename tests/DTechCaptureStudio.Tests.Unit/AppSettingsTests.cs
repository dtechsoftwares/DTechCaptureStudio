using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;

namespace DTechCaptureStudio.Tests.Unit;

public class AppSettingsTests
{
    [Fact]
    public void Defaults_are_already_normal()
    {
        var defaults = new AppSettings();

        Assert.Equal(defaults, defaults.Normalize());
    }

    [Fact]
    public void Defaults_match_spec()
    {
        var s = new AppSettings();

        Assert.Equal(UpdateChannel.Stable, s.Updates.Channel);
        Assert.True(s.Updates.CheckAutomatically);
        Assert.Equal(RecordingQualityPresets.HighQuality.Id, s.Recording.QualityPresetId);
        Assert.Null(s.Storage.RecordingsFolder);
    }

    [Fact]
    public void Normalize_repairs_out_of_range_values()
    {
        var broken = new AppSettings
        {
            SchemaVersion = 0,
            General = new GeneralSettings { Theme = (AppTheme)99, Language = " " },
            Recording = new RecordingSettings { CountdownSeconds = 500, QualityPresetId = "nope", FileNamePattern = "{bad}" },
            Updates = new UpdateSettings { Channel = (UpdateChannel)42 },
        };

        var fixedUp = broken.Normalize();

        Assert.Equal(AppSettings.CurrentSchemaVersion, fixedUp.SchemaVersion);
        Assert.Equal(AppTheme.System, fixedUp.General.Theme);
        Assert.Equal("en", fixedUp.General.Language);
        Assert.Equal(RecordingSettings.MaxCountdownSeconds, fixedUp.Recording.CountdownSeconds);
        Assert.Equal(RecordingQualityPresets.HighQuality.Id, fixedUp.Recording.QualityPresetId);
        Assert.Equal(RecordingFileNamer.DefaultPattern, fixedUp.Recording.FileNamePattern);
        Assert.Equal(UpdateChannel.Stable, fixedUp.Updates.Channel);
    }

    [Fact]
    public void Normalize_keeps_valid_user_choices()
    {
        var custom = new AppSettings
        {
            General = new GeneralSettings { Theme = AppTheme.Light, MinimizeToTray = false },
            Storage = new StorageSettings { RecordingsFolder = @"D:\Videos" },
            Recording = new RecordingSettings { CountdownSeconds = 5, QualityPresetId = "professional", FileNamePattern = "Clip {time}" },
            Updates = new UpdateSettings { Channel = UpdateChannel.Beta, CheckAutomatically = false },
        };

        Assert.Equal(custom, custom.Normalize());
    }

    [Fact]
    public void Normalize_handles_null_sections_from_partial_json()
    {
        var partial = new AppSettings { General = null!, Storage = null!, Recording = null!, Updates = null! };

        var fixedUp = partial.Normalize();

        Assert.Equal(new AppSettings(), fixedUp);
    }

    [Fact]
    public void Negative_countdown_is_clamped_to_zero()
    {
        var s = new AppSettings { Recording = new RecordingSettings { CountdownSeconds = -3 } };

        Assert.Equal(0, s.Normalize().Recording.CountdownSeconds);
    }
}

public class AudioSettingsTests
{
    [Fact]
    public void Normalize_repairs_audio_values()
    {
        var settings = new DTechCaptureStudio.Core.Settings.AppSettings
        {
            Audio = new DTechCaptureStudio.Core.Settings.AudioSettings
            {
                SystemVolume = 7,
                MicrophoneVolume = double.NaN,
                BitrateKbps = 999,
                SystemDeviceId = "  ",
            },
        }.Normalize();

        Assert.Equal(2.0, settings.Audio.SystemVolume);
        Assert.Equal(1.0, settings.Audio.MicrophoneVolume);
        Assert.Equal(192, settings.Audio.BitrateKbps);
        Assert.Null(settings.Audio.SystemDeviceId);
    }

    [Fact]
    public void Missing_audio_section_gets_defaults()
    {
        var settings = (new DTechCaptureStudio.Core.Settings.AppSettings() with { Audio = null! }).Normalize();

        Assert.True(settings.Audio.RecordSystemAudio);
        Assert.False(settings.Audio.RecordMicrophone);
    }
}
