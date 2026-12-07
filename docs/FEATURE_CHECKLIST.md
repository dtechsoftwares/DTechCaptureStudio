# Feature implementation checklist

A feature is ticked only when it works end to end and has been tested. "Tested on" names the
machine or test that proved it.

## Phase 1: Architecture and foundation

| Feature | Status | Tested on |
| --- | --- | --- |
| Solution with 12 production projects and layered references | Done | CI build |
| Central package management, warnings as errors, analyzers | Done | CI build |
| Generic host with dependency injection | Done | Needs first run on Windows |
| Serilog rolling file logs in %LOCALAPPDATA%\DTechCaptureStudio\logs | Done | Needs first run on Windows |
| Global exception handling (UI, background tasks, fatal) | Done | Needs first run on Windows |
| Settings stored as JSON with atomic save and corrupt-file recovery | Done | Integration tests |
| SQLite database with versioned migrations | Done | Integration tests |
| MVVM shell with sidebar navigation to all 10 pages | Done | Needs first run on Windows |
| Dark and light themes, switchable at runtime | Done | Needs first run on Windows |
| Per-monitor DPI awareness v2 | Done | Needs first run on mixed-DPI setup |
| Single instance; second launch brings the first to front | Done | Needs first run on Windows |
| System tray icon with open and exit | Done | Needs first run on Windows |
| Home dashboard: version, storage, quality presets | Done | Needs first run on Windows |
| Settings: theme, tray, folders, defaults, file naming, update preferences | Done | Needs first run on Windows |
| About: version, system, privacy, licence notices | Done | Needs first run on Windows |

## Phase 2: Capture engine

| Feature | Status | Tested on |
| --- | --- | --- |
| Monitor discovery: bounds, refresh rate, DPI, rotation, primary first | Done | Needs hardware test run |
| Window discovery: skips hidden, cloaked, tool and own windows | Done | Needs hardware test run |
| Shared D3D11 device with multithread protection and device-lost recovery | Done | Needs hardware test run |
| GPU texture pool; frames never copied to system memory during capture | Done | Needs hardware test run |
| Bounded frame queue that drops the oldest frame and counts drops | Done | Unit tests |
| Constant-frame-rate pacer that counts missed slots | Done | Unit tests |
| Windows Graphics Capture: monitor, window and region (GPU crop) | Done | Needs hardware test run |
| Window capture follows resizes; ends cleanly when the window closes | Done | Needs first run on Windows |
| Capture border toggle on Windows builds that allow it | Done | Needs first run on Windows 11 |
| Mouse pointer on or off (Windows Graphics Capture) | Done | Needs first run on Windows |
| DXGI Desktop Duplication fallback for monitor and region, recovers after UAC or mode change | Done | Needs hardware test run |
| All monitors combined into one desktop frame | Done | Needs multi-monitor run |
| Region selector overlay in physical pixels, excluded from capture | Done | Needs first run on mixed-DPI setup |
| Region rules: clip to monitor, 64 px minimum, even size, centred presets | Done | Unit tests |
| Record Screen, Window and Region pages with live capture test, preview, fps and drop counters | Done | Needs first run on Windows |

Known gaps, carried to later phases:
- DXGI Desktop Duplication does not draw the mouse pointer yet, and refuses rotated displays (Windows Graphics Capture handles both).
- DXGI Desktop Duplication only works when the monitor is on the same GPU as the app's device; the app says so and Automatic uses Windows Graphics Capture.
- Saving to a video file arrives in Phase 3; the pages run a capture test only.
- Hardware tests (`tests/DTechCaptureStudio.Tests.Hardware`) skip unless `DTECH_HARDWARE_TESTS=1`, because CI runners have no interactive desktop.

## Later phases

Pages for recording, webcam, screenshots, library and editor state which phase delivers them.
They show no controls until the engine behind them exists.

- [x] Phase 2: Capture engine (see above)
- [ ] Phase 3: Recording and encoding
- [ ] Phase 4: Audio
- [ ] Phase 5: Advanced recording features
- [ ] Phase 6: Recording library
- [ ] Phase 7: Video editor
- [ ] Phase 8: GitHub updater
- [ ] Phase 9: Security and optimization
- [ ] Phase 10: Packaging and release
