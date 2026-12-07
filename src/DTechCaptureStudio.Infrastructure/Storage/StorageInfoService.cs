using DTechCaptureStudio.Core.Storage;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Infrastructure.Storage;

/// <summary>Reads drive capacity with <see cref="DriveInfo"/>.</summary>
public sealed partial class StorageInfoService : IStorageInfoService
{
    private readonly ILogger<StorageInfoService> _logger;

    public StorageInfoService(ILogger<StorageInfoService> logger) => _logger = logger;

    /// <inheritdoc />
    public StorageSnapshot? TryGetSnapshot(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root))
            {
                return null;
            }

            var drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                return null;
            }

            return new StorageSnapshot(folder, drive.Name, drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogDriveReadFailed(ex, folder);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read drive information for {Folder}")]
    private partial void LogDriveReadFailed(Exception exception, string folder);
}
