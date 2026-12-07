using System.Text.Json;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Library;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Infrastructure;

/// <summary>What the journal remembers about a recording in progress.</summary>
public sealed record JournalEntry(string FilePath, DateTimeOffset StartedAt, int Width, int Height, int FramesPerSecond, string Codec, bool HasAudio);

/// <summary>
/// Notes the file being recorded so that, after a crash or power loss, the next start can add the partial
/// recording to the library as "Interrupted" instead of leaving it unknown. The file itself is never changed
/// or deleted here.
/// </summary>
public sealed partial class RecordingJournal(IAppPaths paths, IRecordingRepository library, ILogger<RecordingJournal> logger)
{
    public string FilePath { get; } = Path.Combine(paths.DataFolder, "active-recording.json");

    /// <summary>Records that <paramref name="entry"/> is being written.</summary>
    public void Begin(JournalEntry entry)
    {
        try
        {
            string temp = FilePath + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(entry));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Recording continues; only crash recovery is unavailable for it.
            LogJournalFailed(ex);
        }
    }

    /// <summary>The recording finished normally (or failed and was handled).</summary>
    public void End()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogJournalFailed(ex);
        }
    }

    /// <summary>
    /// If the last session ended without finishing its recording, adds that file to the library as interrupted
    /// and returns it. Returns null when there was nothing to recover.
    /// </summary>
    public async Task<RecordingEntry?> RecoverAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        JournalEntry? entry;
        try
        {
            entry = JsonSerializer.Deserialize<JournalEntry>(await File.ReadAllBytesAsync(FilePath, cancellationToken).ConfigureAwait(false));
        }
        catch (JsonException ex)
        {
            LogJournalFailed(ex);
            entry = null;
        }

        RecordingEntry? recovered = null;
        if (entry is not null && File.Exists(entry.FilePath))
        {
            var info = new FileInfo(entry.FilePath);
            if (info.Length > 0)
            {
                recovered = await library.AddOrUpdateAsync(new RecordingEntry(
                    0, info.FullName, Path.GetFileNameWithoutExtension(info.Name), entry.StartedAt.ToUniversalTime(),
                    TimeSpan.Zero, Math.Max(2, entry.Width), Math.Max(2, entry.Height), Math.Max(1, entry.FramesPerSecond), "mp4",
                    entry.Codec, entry.HasAudio ? "AAC" : null, info.Length, null, RecordingStatus.Interrupted), cancellationToken).ConfigureAwait(false);
                LogRecovered(info.FullName);
            }
        }

        End();
        return recovered;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recording journal could not be updated")]
    private partial void LogJournalFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recovered {Path} after an unexpected exit")]
    private partial void LogRecovered(string path);
}
