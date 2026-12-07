using System.Buffers;

namespace DTechCaptureStudio.Core.Library;

/// <summary>Checks names typed by the user for renaming a recording, using Windows file-name rules.</summary>
public static class LibraryFileNames
{
    /// <summary>Longest name accepted, without the extension.</summary>
    public const int MaxLength = 150;

    private static readonly SearchValues<char> Invalid = SearchValues.Create("<>:\"/\\|?*");

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Returns why <paramref name="name"/> cannot be used as a file name, or null when it can.</summary>
    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Type a name.";
        }

        if (name.Length > MaxLength)
        {
            return $"Use {MaxLength} characters or fewer.";
        }

        if (name.AsSpan().IndexOfAny(Invalid) >= 0 || name.Any(char.IsControl))
        {
            return "A name cannot contain < > : \" / \\ | ? or *.";
        }

        if (name.EndsWith('.') || name.EndsWith(' ') || name.StartsWith(' '))
        {
            return "A name cannot start with a space or end with a space or a dot.";
        }

        string stem = name.Split('.')[0];
        return Reserved.Contains(stem) ? $"\"{stem}\" is reserved by Windows." : null;
    }

    /// <summary>The full path after renaming <paramref name="filePath"/> to <paramref name="newName"/>, keeping folder and extension.</summary>
    public static string RenamedPath(string filePath, string newName)
    {
        ArgumentNullException.ThrowIfNull(filePath);
        string folder = Path.GetDirectoryName(filePath) ?? string.Empty;
        return Path.Combine(folder, newName.Trim() + Path.GetExtension(filePath));
    }
}
