# DTECH CAPTURE STUDIO

A professional Windows screen recording and video capture application by **DTech Softwares**.

> Status: **all 10 phases implemented, not yet tested on real Windows hardware.** Every feature that has
> been proved, and how, is listed in [the feature checklist](docs/FEATURE_CHECKLIST.md).

## Install

Download `DTechCaptureStudio-<version>-setup-win-x64.exe` from
[the releases repository](https://github.com/dtechsoftwares/DTechCaptureStudio-releases/releases) and run it.
It installs for the current user without administrator rights. The app is not yet code-signed, so Windows
SmartScreen may warn the first time; choose **More info > Run anyway**.

## Requirements

- Windows 10 22H2 or Windows 11, 64-bit
- To build: .NET 10 SDK (`global.json` pins 10.0.100 or later feature bands)

## Build and run

```powershell
dotnet build DTechCaptureStudio.slnx -c Release
dotnet test --solution DTechCaptureStudio.slnx -c Release
dotnet run --project src/DTechCaptureStudio.App -c Release
```

Visual Studio 2026 can open `DTechCaptureStudio.slnx` directly.

## Repository layout

```text
src/
  DTechCaptureStudio.App                 WPF application (composition root)
  DTechCaptureStudio.Core                Domain models, settings, presets, interfaces
  DTechCaptureStudio.Infrastructure      Settings storage, SQLite, logging, storage info
  DTechCaptureStudio.Media.Abstractions  Frame and audio buffer contracts (Phase 2)
  DTechCaptureStudio.Platform.Windows    Direct3D, DXGI, Media Foundation interop (Phase 2)
  DTechCaptureStudio.Capture             Screen, window, region and webcam capture (Phase 2)
  DTechCaptureStudio.Audio               WASAPI capture and mixing (Phase 4)
  DTechCaptureStudio.Encoding            Encoding and muxing (Phase 3)
  DTechCaptureStudio.Recording           Recording sessions and recovery (Phase 3)
  DTechCaptureStudio.Editor              Trimming and export (Phase 7)
  DTechCaptureStudio.Updater             Signed GitHub updates (Phase 8)
  DTechCaptureStudio.UpdateHelper        Separate process that swaps files during an update
tools/
  DTechCaptureStudio.ReleaseTool         Update signing key generation, manifest signing and checks
benchmarks/
  DTechCaptureStudio.Benchmarks          BenchmarkDotNet hot-path benchmarks
installer/                               Inno Setup per-user installer
build/package.ps1                        Publish, zip, installer, optional signing
tests/
  DTechCaptureStudio.Tests.Unit          Fast tests, no file system
  DTechCaptureStudio.Tests.Integration   File system and SQLite tests
  DTechCaptureStudio.Tests.Hardware      Real capture on a Windows desktop (opt-in)
docs/                                    Architecture, feature checklist, notices
```

Hardware tests need a signed-in Windows desktop and skip by default. Run them with:

```powershell
$env:DTECH_HARDWARE_TESTS = "1"
dotnet test --project tests/DTechCaptureStudio.Tests.Hardware
```

## Documentation

- [Architecture](docs/ARCHITECTURE.md)
- [Feature checklist](docs/FEATURE_CHECKLIST.md)
- [Updates and their trust model](docs/UPDATES.md)
- [Releasing, installer and code signing](docs/RELEASING.md)
- [Security review](docs/SECURITY.md)
- [Performance](docs/PERFORMANCE.md)
- [Third-party notices](docs/THIRD-PARTY-NOTICES.md)

## Licence

Proprietary. © 2026 DTech Softwares. All rights reserved.
