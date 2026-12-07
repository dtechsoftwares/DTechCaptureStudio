using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Shortcuts;

namespace DTechCaptureStudio.Tests.Unit;

public class HotkeyGestureTests
{
    [Theory]
    [InlineData("Ctrl+Shift+R", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x52, "Ctrl+Shift+R")]
    [InlineData(" shift + ctrl + r ", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x52, "Ctrl+Shift+R")]
    [InlineData("Alt+F9", HotkeyModifiers.Alt, 0x78, "Alt+F9")]
    [InlineData("F10", HotkeyModifiers.None, 0x79, "F10")]
    [InlineData("PrintScreen", HotkeyModifiers.None, 0x2C, "PrintScreen")]
    [InlineData("Win+Alt+5", HotkeyModifiers.Windows | HotkeyModifiers.Alt, 0x35, "Alt+Win+5")]
    public void Parses_and_formats(string text, HotkeyModifiers modifiers, int vk, string canonical)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(modifiers, gesture.Value.Modifiers);
        Assert.Equal(vk, gesture.Value.VirtualKey);
        Assert.Equal(canonical, gesture.Value.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("R")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+R+T")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Banana")]
    public void Rejects_invalid_shortcuts(string text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    [Fact]
    public void Settings_repair_keeps_disabled_and_fixes_invalid()
    {
        var settings = new AppSettings
        {
            Shortcuts = new ShortcutSettings { StartStopRecording = "", PauseResumeRecording = "nonsense", TakeScreenshot = "ctrl+alt+s" },
        }.Normalize();

        Assert.Equal(string.Empty, settings.Shortcuts.StartStopRecording);
        Assert.Equal("Ctrl+Shift+P", settings.Shortcuts.PauseResumeRecording);
        Assert.Equal("Ctrl+Alt+S", settings.Shortcuts.TakeScreenshot);
    }
}
