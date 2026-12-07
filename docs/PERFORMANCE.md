# Performance

## Design choices that keep recording light

- Frames stay on the GPU from capture to encoder (WGC/DXGI texture, GPU scale and colour conversion,
  Media Foundation hardware encoder). No per-frame copy to system memory while recording.
- The capture thread hands frames to the encoder through a bounded channel of 8 frames. When the encoder
  falls behind, the oldest frame is dropped and counted instead of memory growing without limit.
- Audio uses preallocated ring buffers; mixing does not allocate.
- Thumbnails are generated once and cached in `thumbnails`; library filtering runs in memory.
- Webcam preview frames are dropped when the UI has not shown the previous one yet.

## Measured (benchmarks project)

Run: `dotnet run -c Release --project benchmarks/DTechCaptureStudio.Benchmarks -- --filter '*'`

Numbers below were measured on 2026-12-07 with BenchmarkDotNet 0.15.8, ShortRun job, on a Linux build agent
(Intel Xeon 2.30 GHz, 4 cores, .NET 10.0.15). They cover the managed hot paths only; GPU capture and encoding
cannot run on that machine and must be measured on Windows hardware.

| Benchmark | Mean | Allocated | Budget it fits in |
| --- | ---: | ---: | --- |
| Pace and hand off one second of 60 fps frames (240 source frames) | 3.4 µs | 3.3 KB | 1 s of video |
| Mix two audio sources, one 10 ms stereo block | 0.9 µs | 0 | 10 ms callback |
| Audio ring buffer write + read, one block | 0.14 µs | 0 | 10 ms callback |
| Library search + sort, 1,000 recordings | 0.18 ms | 25 KB | one keystroke |
| Library search + sort, 10,000 recordings | 1.9 ms | 248 KB | one keystroke |
| Library date + resolution filter, 10,000 recordings | 0.17 ms | 247 KB | one keystroke |
| Verify signed update manifest | 0.23 ms | n/a | one update check |

## Still to measure on Windows hardware

These need a real Windows PC with a GPU and are part of the first hardware test pass:

- CPU and GPU use while recording 1080p60 and 4K30 (target: under 10% CPU on a 4-core machine with a
  hardware encoder).
- Dropped frames over a 30 minute recording (target: under 0.5%).
- Memory over a 2 hour recording (target: flat, no growth).
- Audio/video drift at the end of a 1 hour recording (target: under 40 ms).
- Export speed of the editor for 1080p (stream copy vs re-encode).

The recording hardware tests (`DTECH_HARDWARE_TESTS=1`) already report dropped frames and output duration.
