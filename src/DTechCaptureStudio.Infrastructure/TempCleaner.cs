using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Infrastructure;

/// <summary>
/// Removes the app's own leftovers (update downloads, helper copies) from its private temp folder. It never
/// looks outside that folder, so recordings and screenshots cannot be affected.
/// </summary>
public static partial class TempCleaner
{
    /// <summary>Deletes entries in <paramref name="tempFolder"/> last written before <paramref name="cutoffUtc"/>. Returns how many were removed.</summary>
    public static int Clean(string tempFolder, DateTime cutoffUtc, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (!Directory.Exists(tempFolder))
        {
            return 0;
        }

        int removed = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(tempFolder))
        {
            try
            {
                if (Directory.Exists(entry))
                {
                    if (Directory.GetLastWriteTimeUtc(entry) < cutoffUtc && NewestWriteUtc(entry) < cutoffUtc)
                    {
                        Directory.Delete(entry, recursive: true);
                        removed++;
                    }
                }
                else if (File.GetLastWriteTimeUtc(entry) < cutoffUtc)
                {
                    File.Delete(entry);
                    removed++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use (for example a running update helper); try again next start.
                LogSkipped(logger, ex, entry);
            }
        }

        return removed;
    }

    private static DateTime NewestWriteUtc(string folder) =>
        Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(File.GetLastWriteTimeUtc)
            .DefaultIfEmpty(DateTime.MinValue)
            .Max();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not remove temporary item {Path}")]
    private static partial void LogSkipped(ILogger logger, Exception exception, string path);
}
