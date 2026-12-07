using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Infrastructure.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Integration;

public class RecordingRepositoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<RecordingRepository> CreateAsync(TempFolder temp)
    {
        var factory = new SqliteConnectionFactory($"Data Source={Path.Combine(temp.Path, "lib.db")};Pooling=False");
        await new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);
        return new RecordingRepository(factory);
    }

    private static RecordingEntry Entry(string path, DateTimeOffset created, RecordingStatus status = RecordingStatus.Completed) =>
        new(0, path, Path.GetFileNameWithoutExtension(path), created, TimeSpan.FromSeconds(83.5), 1920, 1080, 60,
            "mp4", "H264", null, 12_345_678, null, status);

    [Fact]
    public async Task Added_entries_round_trip_newest_first()
    {
        using var temp = new TempFolder();
        var repository = await CreateAsync(temp);
        var older = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        var first = await repository.AddOrUpdateAsync(Entry(@"C:\v\a.mp4", older), Ct);
        var second = await repository.AddOrUpdateAsync(Entry(@"C:\v\b.mp4", older.AddHours(1), RecordingStatus.Interrupted), Ct);
        var all = await repository.GetAllAsync(Ct);

        Assert.True(first.Id > 0);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal([second.Id, first.Id], all.Select(e => e.Id));
        Assert.Equal(second with { }, all[0]);
        Assert.Equal(RecordingStatus.Interrupted, all[0].Status);
        Assert.Equal(TimeSpan.FromSeconds(83.5), all[1].Duration);
    }

    [Fact]
    public async Task Same_file_path_updates_instead_of_duplicating()
    {
        using var temp = new TempFolder();
        var repository = await CreateAsync(temp);
        var created = DateTimeOffset.UtcNow;

        var original = await repository.AddOrUpdateAsync(Entry(@"C:\v\a.mp4", created), Ct);
        var updated = await repository.AddOrUpdateAsync(Entry(@"C:\v\a.mp4", created) with { SizeBytes = 99 }, Ct);
        var all = await repository.GetAllAsync(Ct);

        Assert.Equal(original.Id, updated.Id);
        Assert.Single(all);
        Assert.Equal(99, all[0].SizeBytes);
    }

    [Fact]
    public async Task Rename_moves_path_and_title_and_refuses_a_taken_path()
    {
        using var temp = new TempFolder();
        var repository = await CreateAsync(temp);
        var a = await repository.AddOrUpdateAsync(Entry(@"C:\v\a.mp4", DateTimeOffset.UtcNow), Ct);
        var b = await repository.AddOrUpdateAsync(Entry(@"C:\v\b.mp4", DateTimeOffset.UtcNow), Ct);

        Assert.True(await repository.UpdatePathAsync(a.Id, @"C:\v\demo.mp4", "demo", Ct));
        Assert.False(await repository.UpdatePathAsync(b.Id, @"C:\v\demo.mp4", "demo", Ct));

        var renamed = await repository.GetByIdAsync(a.Id, Ct);
        Assert.Equal(@"C:\v\demo.mp4", renamed!.FilePath);
        Assert.Equal("demo", renamed.Title);
        Assert.Equal(@"C:\v\b.mp4", (await repository.GetByIdAsync(b.Id, Ct))!.FilePath);
    }

    [Fact]
    public async Task Thumbnail_and_remove_work_and_missing_ids_are_null()
    {
        using var temp = new TempFolder();
        var repository = await CreateAsync(temp);
        var a = await repository.AddOrUpdateAsync(Entry(@"C:\v\a.mp4", DateTimeOffset.UtcNow), Ct);

        await repository.UpdateThumbnailAsync(a.Id, @"C:\t\1.jpg", Ct);
        Assert.Equal(@"C:\t\1.jpg", (await repository.GetByIdAsync(a.Id, Ct))!.ThumbnailPath);

        await repository.RemoveAsync(a.Id, Ct);
        Assert.Null(await repository.GetByIdAsync(a.Id, Ct));
        Assert.Empty(await repository.GetAllAsync(Ct));
    }
}
