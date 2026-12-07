namespace DTechCaptureStudio.Core.Storage;

/// <summary>Free and total space of the drive that holds a folder.</summary>
public sealed record StorageSnapshot(string Folder, string DriveName, long TotalBytes, long FreeBytes)
{
    /// <summary>Fraction of the drive in use, from 0 to 1.</summary>
    public double UsedFraction => TotalBytes <= 0 ? 0 : 1 - (double)FreeBytes / TotalBytes;
}

/// <summary>Reads drive capacity for recording folders.</summary>
public interface IStorageInfoService
{
    /// <summary>Returns capacity information for the drive containing <paramref name="folder"/>, or null if it cannot be read.</summary>
    StorageSnapshot? TryGetSnapshot(string folder);
}
