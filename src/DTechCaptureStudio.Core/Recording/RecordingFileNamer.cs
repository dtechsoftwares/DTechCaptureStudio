using System.Globalization;
using System.Text;

namespace DTechCaptureStudio.Core.Recording;

/// <summary>
/// Builds automatic file names for recordings and screenshots from a pattern such as
/// <c>"DTech {date} {time}"</c>. Supported tokens: <c>{date}</c> (yyyy-MM-dd), <c>{time}</c> (HH-mm-ss),
/// <c>{mode}</c> (e.g. Screen, Window), <c>{width}</c>, <c>{height}</c> and <c>{fps}</c>.
/// </summary>
public static class RecordingFileNamer
{
    /// <summary>Pattern used when none is configured.</summary>
    public const string DefaultPattern = "DTech Capture {date} {time}";

    private const int MaxBaseNameLength = 120;

    private static readonly string[] KnownTokens = ["{date}", "{time}", "{mode}", "{width}", "{height}", "{fps}"];

    // Windows forbids these in file names regardless of the OS the code runs on.
    private static readonly char[] InvalidChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// A pattern is valid when it is non-empty, contains a time-varying token (<c>{date}</c> or <c>{time}</c>)
    /// so names rarely collide, and has no unknown <c>{token}</c>.
    /// </summary>
    public static bool IsValidPattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return false;
        }

        if (!pattern.Contains("{date}", StringComparison.Ordinal) && !pattern.Contains("{time}", StringComparison.Ordinal))
        {
            return false;
        }

        string stripped = KnownTokens.Aggregate(pattern, (current, token) => current.Replace(token, string.Empty, StringComparison.Ordinal));
        return !stripped.Contains('{', StringComparison.Ordinal) && !stripped.Contains('}', StringComparison.Ordinal);
    }

    /// <summary>Expands <paramref name="context"/> into a safe base file name, without extension.</summary>
    public static string BuildBaseName(string pattern, FileNameContext context)
    {
        if (!IsValidPattern(pattern))
        {
            throw new ArgumentException($"File name pattern '{pattern}' is not valid.", nameof(pattern));
        }

        string name = pattern
            .Replace("{date}", context.Timestamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{time}", context.Timestamp.ToString("HH-mm-ss", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{mode}", context.Mode, StringComparison.Ordinal)
            .Replace("{width}", context.Size?.Width.ToString(CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.Ordinal)
            .Replace("{height}", context.Size?.Height.ToString(CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.Ordinal)
            .Replace("{fps}", context.FramesPerSecond?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.Ordinal);

        return Sanitize(name);
    }

    /// <summary>
    /// Returns a full path in <paramref name="folder"/> that does not exist yet, appending " (2)", " (3)"…
    /// when needed. <paramref name="exists"/> is injectable for testing; it defaults to <see cref="File.Exists"/>.
    /// </summary>
    public static string GetUniquePath(string folder, string baseName, string extension, Func<string, bool>? exists = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        exists ??= File.Exists;
        string ext = extension.StartsWith('.') ? extension : "." + extension;
        string safeBase = Sanitize(baseName);

        string candidate = Path.Combine(folder, safeBase + ext);
        for (int i = 2; exists(candidate); i++)
        {
            if (i > 10_000)
            {
                throw new IOException($"Could not find a free file name for '{safeBase}{ext}' in '{folder}'.");
            }

            candidate = Path.Combine(folder, $"{safeBase} ({i}){ext}");
        }

        return candidate;
    }

    /// <summary>Removes characters Windows does not allow and avoids reserved device names.</summary>
    public static string Sanitize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            builder.Append(char.IsControl(c) || Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c);
        }

        // Windows strips trailing dots and spaces, which can make two names collide.
        string result = builder.ToString().Trim().TrimEnd('.', ' ');
        while (result.Contains("  ", StringComparison.Ordinal))
        {
            result = result.Replace("  ", " ", StringComparison.Ordinal);
        }

        if (result.Length > MaxBaseNameLength)
        {
            result = result[..MaxBaseNameLength].TrimEnd('.', ' ');
        }

        if (result.Length == 0)
        {
            result = "Recording";
        }

        return ReservedNames.Contains(result) ? "_" + result : result;
    }
}

/// <summary>Values available to file name patterns.</summary>
public sealed record FileNameContext(DateTimeOffset Timestamp, string Mode, Resolution? Size = null, int? FramesPerSecond = null);
