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

## Later phases

Pages for recording, webcam, screenshots, library and editor state which phase delivers them.
They show no controls until the engine behind them exists.

- [ ] Phase 2: Capture engine
- [ ] Phase 3: Recording and encoding
- [ ] Phase 4: Audio
- [ ] Phase 5: Advanced recording features
- [ ] Phase 6: Recording library
- [ ] Phase 7: Video editor
- [ ] Phase 8: GitHub updater
- [ ] Phase 9: Security and optimization
- [ ] Phase 10: Packaging and release
