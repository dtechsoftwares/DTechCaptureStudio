using DTechCaptureStudio.Infrastructure;
using DTechCaptureStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Integration;

public class AppPathsTests
{
    [Fact]
    public void All_user_data_lives_under_the_data_folder()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);

        Assert.StartsWith(paths.DataFolder, paths.SettingsFilePath, StringComparison.Ordinal);
        Assert.StartsWith(paths.DataFolder, paths.DatabaseFilePath, StringComparison.Ordinal);
        Assert.StartsWith(paths.DataFolder, paths.LogsFolder, StringComparison.Ordinal);
        Assert.StartsWith(paths.DataFolder, paths.TempFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureCreated_creates_folders()
    {
        using var temp = new TempFolder();
        var paths = TestPaths.Create(temp);

        paths.EnsureCreated();

        Assert.True(Directory.Exists(paths.LogsFolder));
        Assert.True(Directory.Exists(paths.TempFolder));
    }

    [Fact]
    public void Default_layout_uses_app_folder_name()
    {
        var paths = new AppPaths();

        Assert.EndsWith(AppPaths.AppFolderName, paths.DataFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Storage_info_reads_drive_of_existing_folder()
    {
        using var temp = new TempFolder();
        var service = new StorageInfoService(NullLogger<StorageInfoService>.Instance);

        var snapshot = service.TryGetSnapshot(temp.Path);

        Assert.NotNull(snapshot);
        Assert.True(snapshot.TotalBytes > 0);
        Assert.InRange(snapshot.UsedFraction, 0, 1);
    }

    [Fact]
    public void Storage_info_returns_null_for_empty_path()
    {
        Assert.Null(new StorageInfoService(NullLogger<StorageInfoService>.Instance).TryGetSnapshot(" "));
    }
}
