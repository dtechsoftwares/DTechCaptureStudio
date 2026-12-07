using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DTechCaptureStudio.Core.Shortcuts;

/// <summary>Modifier keys, with the same values as Win32 MOD_* flags.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>
/// A global keyboard shortcut such as "Ctrl+Shift+R": at least one modifier (except for function keys and
/// Print Screen) plus one key, identified by its Windows virtual-key code.
/// </summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["PrintScreen"] = 0x2C,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Pause"] = 0x13,
    };

    /// <summary>True for a combination Windows can register and that will not clash with typing.</summary>
    public bool IsValid => VirtualKey > 0 && (Modifiers != HotkeyModifiers.None || IsFunctionKey || VirtualKey == 0x2C)
        && KeyName(VirtualKey) is not null;

    private bool IsFunctionKey => VirtualKey is >= 0x70 and <= 0x87;

    /// <summary>Parses text like "Ctrl+Shift+R", "Alt+F9" or "PrintScreen". Case and spaces are ignored.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        int key = 0;
        foreach (string raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            HotkeyModifiers? modifier = raw.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "SHIFT" => HotkeyModifiers.Shift,
                "ALT" => HotkeyModifiers.Alt,
                "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
                _ => null,
            };
            if (modifier is { } m)
            {
                modifiers |= m;
                continue;
            }

            if (key != 0 || ParseKey(raw) is not { } vk)
            {
                return false;
            }

            key = vk;
        }

        var result = new HotkeyGesture(modifiers, key);
        if (!result.IsValid)
        {
            return false;
        }

        gesture = result;
        return true;
    }

    /// <summary>Display and storage form, e.g. "Ctrl+Shift+R".</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName(VirtualKey) ?? "?");
        return string.Join('+', parts);
    }

    /// <summary>Name of a virtual key this type supports, or null.</summary>
    public static string? KeyName(int vk) => vk switch
    {
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F).ToString(CultureInfo.InvariantCulture),
        _ => NamedKeys.FirstOrDefault(p => p.Value == vk).Key,
    };

    private static int? ParseKey(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return char.ToUpperInvariant(name[0]);
        }

        if (name.Length is 2 or 3 && (name[0] is 'F' or 'f')
            && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 24)
        {
            return 0x6F + f;
        }

        return NamedKeys.TryGetValue(name, out int vk) ? vk : null;
    }
}

/// <summary>App actions that can have a global shortcut.</summary>
public enum HotkeyAction
{
    StartStopRecording,
    PauseResumeRecording,
    TakeScreenshot,
    ToggleDrawing,
}
