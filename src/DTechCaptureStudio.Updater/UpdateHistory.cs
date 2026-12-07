using System.Text.Json;
using System.Text.Json.Serialization;

namespace DTechCaptureStudio.Updater;

/// <summary>What happened to an update attempt.</summary>
public enum UpdateOutcome
{
    Installed,
    Failed,
    RolledBack,
    VerificationFailed,
}

/// <summary>One line of the update history.</summary>
public sealed record UpdateHistoryEntry(DateTimeOffset TimeUtc, string FromVersion, string ToVersion, UpdateOutcome Outcome, string Message);

/// <summary>
/// Update history kept as a small JSON file in the user's data folder, so it survives updates. Written by both
/// the app and the update helper; the last 50 entries are kept.
/// </summary>
public sealed class UpdateHistory(string filePath)
{
    private const int MaxEntries = 50;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public string FilePath { get; } = filePath;

    /// <summary>Entries, newest first. A damaged file reads as empty rather than blocking updates.</summary>
    public IReadOnlyList<UpdateHistoryEntry> Read()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<UpdateHistoryEntry>>(File.ReadAllBytes(FilePath), Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Adds an entry at the top.</summary>
    public void Add(UpdateHistoryEntry entry)
    {
        var entries = Read().Prepend(entry).Take(MaxEntries).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        string temp = FilePath + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(entries, Options));
        File.Move(temp, FilePath, overwrite: true);
    }
}
