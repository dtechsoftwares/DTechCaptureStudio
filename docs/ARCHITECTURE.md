# Architecture

The full architecture and technical plan (capture APIs, encoding, hardware acceleration, updater
design, roadmap and risks) is maintained in the DTech project document
"DTECH CAPTURE STUDIO: Architecture and Technical Plan". This file summarises what the code relies on.

## Layers

References only point downward. Engines never reference each other.

| Layer | Projects |
| --- | --- |
| Presentation | `DTechCaptureStudio.App` (WPF, composition root) |
| Features | `Recording`, `Editor`, `Updater` |
| Engines | `Capture`, `Audio`, `Encoding`, `Infrastructure` |
| Shared | `Platform.Windows` (interop), `Media.Abstractions` (frames, buffers, clock) |
| Foundation | `Core` (models, interfaces, settings, presets) |

Only the App registers concrete types in the DI container.

## Key decisions

- **GPU-resident pipeline.** Windows Graphics Capture (DXGI Desktop Duplication fallback) delivers
  Direct3D 11 textures; scaling, overlays and colour conversion run on the GPU; hardware encoders read
  the textures directly. One shared D3D11 device.
- **One master clock.** Every frame and audio buffer carries a QueryPerformanceCounter timestamp.
- **Bounded queues.** Pipeline stages are joined by fixed-capacity channels; under overload the oldest
  frame is dropped and counted, so memory never grows without limit.
- **Encoders.** Media Foundation hardware encoders first; FFmpeg only as an LGPL build loaded as DLLs.
  GPL components such as x264 and x265 must never be shipped.
- **Crash-safe output.** Record to fragmented MP4 or MKV, remux on stop.
- **Updates.** Velopack plus a DTech-signed release manifest; packages are verified against the signed
  manifest before installation.

## User data locations

| Data | Location |
| --- | --- |
| Settings | `%LOCALAPPDATA%\DTechCaptureStudio\settings.json` |
| Database | `%LOCALAPPDATA%\DTechCaptureStudio\capture-studio.db` |
| Logs | `%LOCALAPPDATA%\DTechCaptureStudio\logs\` (14 days kept) |
| Recordings | `Videos\DTech Capture Studio\` unless changed in Settings |
| Screenshots | `Pictures\DTech Capture Studio\` unless changed in Settings |

Nothing user-owned lives in the installation folder, so updates can replace it safely.

## Conventions

- MVVM with CommunityToolkit.Mvvm source generators; no logic in code-behind beyond window chrome.
- Logging through `ILogger<T>` with `[LoggerMessage]` source-generated methods.
- Async all the way; long operations take a `CancellationToken`.
- Database schema changes are new entries in `Migrations.All`; released migrations are never edited.
