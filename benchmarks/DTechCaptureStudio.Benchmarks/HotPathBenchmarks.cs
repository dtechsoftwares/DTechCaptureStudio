using BenchmarkDotNet.Attributes;
using DTechCaptureStudio.Core.Library;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Media.Abstractions.Audio;
using DTechCaptureStudio.Updater;

namespace DTechCaptureStudio.Benchmarks;

/// <summary>Per-frame work on the capture thread: pacing plus the bounded hand-off to the encoder.</summary>
[MemoryDiagnoser]
public class FramePipelineBenchmarks
{
    private FrameChannel _channel = null!;

    [GlobalSetup]
    public void Setup() => _channel = new FrameChannel(8);

    [GlobalCleanup]
    public void Cleanup() => _channel.Dispose();

    /// <summary>One second of 60 fps frames through the pacer and channel (write then read).</summary>
    [Benchmark]
    public long OneSecondAt60Fps()
    {
        var pacer = new FramePacer(60, 0);
        long now = 0;
        long step = TimeSpan.TicksPerSecond / 240; // capture source delivering faster than the output rate
        for (int i = 0; i < 240; i++)
        {
            now += step;
            if (pacer.TryAdvance(now))
            {
                _channel.Write(new VideoFrame(1, new Resolution(1920, 1080), VideoPixelFormat.Bgra8, now, null));
                _channel.Reader.TryRead(out var frame);
                frame?.Dispose();
            }
        }

        return pacer.EmittedCount;
    }
}

/// <summary>Audio mixing of one 10 ms stereo 48 kHz block (what each WASAPI callback does).</summary>
[MemoryDiagnoser]
public class AudioMixBenchmarks
{
    private readonly float[] _mix = new float[960];
    private readonly float[] _source = new float[960];
    private readonly AudioRingBuffer _ring = new(48_000 * 2);

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        for (int i = 0; i < _source.Length; i++)
        {
            _source[i] = (float)(random.NextDouble() * 2 - 1);
        }
    }

    [Benchmark]
    public void MixTwoSources()
    {
        Array.Clear(_mix);
        AudioMath.MixInto(_mix, _source, 0.8f);
        AudioMath.MixInto(_mix, _source, 0.5f);
    }

    [Benchmark]
    public int RingBufferWriteRead()
    {
        _ring.Write(_source);
        return _ring.Read(_mix);
    }
}

/// <summary>Library filtering over a large collection (runs on every keystroke in the search box).</summary>
[MemoryDiagnoser]
public class LibraryBenchmarks
{
    private RecordingEntry[] _entries = [];
    private readonly DateTimeOffset _now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Params(1_000, 10_000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _entries = Enumerable.Range(0, Count).Select(i => new RecordingEntry(
            i, $@"C:\Videos\Recording {i:D5}.mp4", $"Recording {i:D5} meeting notes", _now.AddMinutes(-random.Next(0, 500_000)),
            TimeSpan.FromSeconds(random.Next(5, 7200)), i % 3 == 0 ? 3840 : 1920, i % 3 == 0 ? 2160 : 1080, 60, "mp4", "H264",
            "AAC", random.Next(1_000_000, 900_000_000), null, RecordingStatus.Completed)).ToArray();
    }

    [Benchmark]
    public int SearchAndSortBySize() =>
        new LibraryQuery("meeting 12", Sort: LibrarySort.Largest).Apply(_entries, _now).Count;

    [Benchmark]
    public int FilterLast30Days4K() =>
        new LibraryQuery(Date: LibraryDateFilter.Last30Days, Resolution: LibraryResolutionFilter.Uhd4KAndAbove).Apply(_entries, _now).Count;
}

/// <summary>Signed update manifest verification (runs once per update check).</summary>
public class UpdateBenchmarks
{
    private byte[] _manifest = [];
    private string _signature = "";
    private string _publicKey = "";

    [GlobalSetup]
    public void Setup()
    {
        var (privateKey, publicKey) = ManifestSignature.CreateKeyPair();
        _manifest = System.Text.Encoding.UTF8.GetBytes(new string('x', 2048));
        _signature = ManifestSignature.Sign(_manifest, privateKey);
        _publicKey = publicKey;
    }

    [Benchmark]
    public bool VerifyManifest() => ManifestSignature.Verify(_manifest, _signature, _publicKey);
}
