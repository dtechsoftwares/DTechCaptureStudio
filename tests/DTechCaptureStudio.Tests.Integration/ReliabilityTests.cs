using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Infrastructure;
using DTechCaptureStudio.Infrastructure.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Integration;

public class ReliabilityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(RecordingJournal Journal, RecordingRepository Library, AppPaths Paths)> CreateAsync(TempFolder temp)
    {
        var paths = TestPaths.Create(temp);
        paths.EnsureCreated();
        var factory = new SqliteConnectionFactory($"Data Source={paths.DatabaseFilePath};Pooling=False");
        await new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);
        var library = new RecordingRepository(factory);
        return (new RecordingJournal(paths, library, NullLogger<RecordingJournal>.Instance), library, paths);
    }

    [Fact]
    public async Task Recording_left_open_by_a_crash_is_added_as_interrupted_and_kept()
    {
        using var temp = new TempFolder();
        var (journal, library, paths) = await CreateAsync(temp);
        string video = Path.Combine(paths.DataFolder, "crash.mp4");
        await File.WriteAllBytesAsync(video, new byte[4096], Ct);
        journal.Begin(new JournalEntry(video, DateTimeOffset.UtcNow, 1920, 1080, 30, "H264", HasAudio: true));

        // Simulate the next start after a crash: a new journal instance over the same data folder.
        var next = new RecordingJournal(paths, library, NullLogger<RecordingJournal>.Instance);
        var recovered = await next.RecoverAsync(Ct);

        Assert.NotNull(recovered);
        Assert.Equal(RecordingStatus.Interrupted, recovered.Status);
        Assert.Equal(4096, recovered.SizeBytes);
        Assert.True(File.Exists(video));
        Assert.False(File.Exists(next.FilePath));
        Assert.Null(await next.RecoverAsync(Ct));
        Assert.Single(await library.GetAllAsync(Ct));
    }

    [Fact]
    public async Task Clean_finish_leaves_nothing_to_recover()
    {
        using var temp = new TempFolder();
        var (journal, _, paths) = await CreateAsync(temp);
        string video = Path.Combine(paths.DataFolder, "ok.mp4");
        await File.WriteAllBytesAsync(video, new byte[10], Ct);

        journal.Begin(new JournalEntry(video, DateTimeOffset.UtcNow, 1280, 720, 60, "H264", HasAudio: false));
        journal.End();

        Assert.Null(await journal.RecoverAsync(Ct));
    }

    [Fact]
    public async Task Missing_or_empty_file_and_corrupt_journal_are_cleared_without_adding_anything()
    {
        using var temp = new TempFolder();
        var (journal, library, paths) = await CreateAsync(temp);

        journal.Begin(new JournalEntry(Path.Combine(paths.DataFolder, "gone.mp4"), DateTimeOffset.UtcNow, 1280, 720, 30, "H264", false));
        Assert.Null(await journal.RecoverAsync(Ct));

        string empty = Path.Combine(paths.DataFolder, "empty.mp4");
        await File.WriteAllBytesAsync(empty, [], Ct);
        journal.Begin(new JournalEntry(empty, DateTimeOffset.UtcNow, 1280, 720, 30, "H264", false));
        Assert.Null(await journal.RecoverAsync(Ct));
        Assert.True(File.Exists(empty));

        await File.WriteAllTextAsync(journal.FilePath, "{ not json", Ct);
        Assert.Null(await journal.RecoverAsync(Ct));
        Assert.False(File.Exists(journal.FilePath));
        Assert.Empty(await library.GetAllAsync(Ct));
    }

    [Fact]
    public void Temp_cleaner_removes_only_old_items_inside_its_folder()
    {
        using var temp = new TempFolder();
        string tempFolder = Path.Combine(temp.Path, "temp");
        string outside = Path.Combine(temp.Path, "recording.mp4");
        Directory.CreateDirectory(tempFolder);
        File.WriteAllText(outside, "keep");
        File.SetLastWriteTimeUtc(outside, DateTime.UtcNow.AddDays(-30));

        string oldFile = Path.Combine(tempFolder, "update-1.0.0.zip");
        string newFile = Path.Combine(tempFolder, "update-1.1.0.zip");
        string oldDir = Path.Combine(tempFolder, "update-helper-abc");
        string mixedDir = Path.Combine(tempFolder, "update-helper-def");
        File.WriteAllText(oldFile, "x");
        File.WriteAllText(newFile, "x");
        Directory.CreateDirectory(oldDir);
        File.WriteAllText(Path.Combine(oldDir, "a.dll"), "x");
        Directory.CreateDirectory(mixedDir);
        File.WriteAllText(Path.Combine(mixedDir, "old.dll"), "x");
        File.WriteAllText(Path.Combine(mixedDir, "fresh.dll"), "x");

        var old = DateTime.UtcNow.AddDays(-5);
        File.SetLastWriteTimeUtc(oldFile, old);
        File.SetLastWriteTimeUtc(Path.Combine(oldDir, "a.dll"), old);
        Directory.SetLastWriteTimeUtc(oldDir, old);
        File.SetLastWriteTimeUtc(Path.Combine(mixedDir, "old.dll"), old);
        Directory.SetLastWriteTimeUtc(mixedDir, old);

        int removed = TempCleaner.Clean(tempFolder, DateTime.UtcNow.AddDays(-2), NullLogger.Instance);

        Assert.Equal(2, removed);
        Assert.False(File.Exists(oldFile));
        Assert.False(Directory.Exists(oldDir));
        Assert.True(File.Exists(newFile));
        Assert.True(Directory.Exists(mixedDir));
        Assert.True(File.Exists(outside));
        Assert.Equal(0, TempCleaner.Clean(Path.Combine(temp.Path, "missing"), DateTime.UtcNow, NullLogger.Instance));
    }
}
