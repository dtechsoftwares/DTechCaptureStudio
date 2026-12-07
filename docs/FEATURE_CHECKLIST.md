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

## Phase 3: Recording and encoding

| Feature | Status | Tested on |
| --- | --- | --- |
| MP4 recording with Media Foundation; hardware encoders (NVIDIA, Intel, AMD) read GPU textures directly | Done | Needs hardware test run |
| Software encoder fallback when no hardware encoder exists | Done | Needs run on a PC without one |
| H.264 always; HEVC offered only when a hardware HEVC encoder is installed | Done | Needs hardware test run |
| Installed encoder detection shown on the record pages | Done | Needs first run on Windows |
| GPU scaling and BGRA to NV12 (BT.709) conversion, letterboxed, never upscaled | Done | Unit tests (layout); needs hardware run |
| Constant frame rate output; unchanged screens repeat the last frame | Done | Unit tests (timeline) |
| Pause and resume with no gap in the video | Done | Unit tests (timeline); needs first run |
| Sub-millisecond frame pacing with a high-resolution waitable timer | Done | Needs hardware test run |
| Quality presets: Standard, High, Very High, Professional (bitrate or constant quality) | Done | Unit tests |
| Countdown before recording (from Settings), cancellable | Done | Needs first run on Windows |
| Automatic unique file names from the naming pattern | Done | Unit tests (Phase 1) |
| Stops safely and keeps the file when the drive is nearly full (under 500 MB) or the window closes | Done | Needs first run on Windows |
| Finished recordings saved to the library database | Done | Integration tests |
| Recording timer, size and late-frame counter; Show in folder | Done | Needs first run on Windows |

Known gaps, carried to later phases:
- Audio (Phase 4). Recordings are video only for now, and the page says so.
- Lossless is listed but refused with an explanation until the FFmpeg encoder is added.
- If the app or PC crashes mid-recording, the MP4 is not finalized and will not play. Crash-safe (fragmented) MP4 is planned for Phase 9.
- Global hotkeys and a floating recording toolbar arrive in Phase 5.

## Phase 4: Audio

| Feature | Status | Tested on |
| --- | --- | --- |
| System sound (WASAPI loopback) from the default or a chosen output device | Done | Needs hardware test run |
| Microphone from the default or a chosen input device | Done | Needs first run with a mic |
| Device lists with the Windows default marked; refresh | Done | Needs first run on Windows |
| Any device format (float, 16/24/32-bit, mono to multichannel) converted to 48 kHz stereo | Done | Unit tests (conversion); needs hardware run |
| Mixer paced on the media clock; silence when loopback has nothing to play; drift trimming | Done | Unit tests (clock, ring buffer) |
| Per-source volume (0 to 200%), live mute and level meters while recording | Done | Needs first run on Windows |
| AAC track (96 to 192 kbps) in the MP4, aligned with video and pause | Done | Needs hardware test run |
| Unplugged device keeps the recording going with silence and shows a warning | Done | Needs first run on Windows |
| Audio choices remembered in settings | Done | Unit tests (settings) |

Known gaps, carried to later phases:
- Audio/video sync is designed to stay within one video frame but has not been measured on hardware yet.
- Noise suppression, echo cancellation and per-application audio capture are not included.

## Phase 5: Advanced recording features

| Feature | Status | Tested on |
| --- | --- | --- |
| Global shortcuts: start/stop, pause/resume, screenshot, drawing (defaults Ctrl+Shift+R/P/S/D) | Done | Unit tests (parsing, repair); needs first run on Windows |
| Shortcut editor in Settings: press a combination, Backspace to turn off, duplicate and conflict warnings | Done | Needs first run on Windows |
| Floating recording toolbar (time, pause/resume, stop, draw), hidden from recordings and screenshots | Done | Needs first run on Windows |
| Cursor highlight and click rings (left blue, right red) while recording | Done | Needs first run on Windows |
| Draw on screen (5 colours, highlighter, eraser, clear) over the monitor under the pointer | Done | Needs first run on Windows |
| Webcam: camera list, movable bubble (circle or rounded rectangle, 120 to 720 px), choice remembered | Done | Hardware test (first frame); needs first run |
| Camera-only recording (records the bubble window, with the microphone if enabled) | Done | Needs first run on Windows |
| Screenshots of a monitor, all monitors, a window or a region; PNG, JPEG (quality), BMP | Done | Needs first run on Windows |
| Screenshot delay, clipboard copy, optional pointer, app hides itself during the shot | Done | Needs first run on Windows |
| Multi-monitor: shortcuts act on the monitor under the pointer; all-monitor screenshots | Done | Needs a multi-monitor run |

Known gaps, carried to later phases:
- The bubble, cursor effects and drawings appear in screen and region recordings because they are real windows on screen. Window recordings show only the chosen window, so they do not include them.
- Camera-only recording captures the bubble at its on-screen size; enlarge the bubble for a sharper video. A direct camera-to-file path may follow.
- WebP screenshots are not included: Windows has a WebP decoder but no built-in encoder.

## Phase 6: Recordings library

| Feature | Status | Tested on |
| --- | --- | --- |
| Every finished recording is listed with title, date, duration, resolution, frame rate, codecs and size | Done | Integration tests (database) |
| Thumbnails decoded from the video (about a tenth of the way in), cached and recreated if missing | Done | Hardware test (frame decode); needs first run |
| Search (every word, title or file name), date, resolution and length filters, seven sort orders | Done | Unit tests |
| Built-in player: play/pause, seek, ±5 s, volume, full screen; or open in the default player | Done | Needs first run on Windows |
| Rename (file and library together, Windows name rules, rolled back if the library refuses) | Done | Unit and integration tests |
| Delete only after confirmation, to the Recycle Bin so it can be restored; or remove from the library only | Done | Needs first run on Windows |
| Missing files are flagged rather than hidden or silently dropped | Done | Needs first run on Windows |
| Add existing videos from a folder (metadata read from each file; unreadable files skipped and counted) | Done | Needs first run on Windows |
| Recorded MP4s are checked to be readable by Windows (duration, size, codec, audio, a decoded frame) | Done | Hardware test |

Known gaps, carried to later phases:
- HEVC playback needs Microsoft's HEVC Video Extensions, as for any Windows app.

## Phase 7: Video editor

| Feature | Status | Tested on |
| --- | --- | --- |
| Open any video Windows can read, or "Edit or export" from the library | Done | Needs first run on Windows |
| Preview with play/pause, seek, frame steps (←/→), in and out points (I/O) | Done | Needs first run on Windows |
| Keep selection (trim) and cut selection (remove a middle part), any number of times; undo all | Done | Unit tests (timeline) |
| Timeline bar shows the kept parts | Done | Needs first run on Windows |
| Crop in source pixels, resize by preset keeping aspect ratio, frame-rate change | Done | Unit tests (plan, sizing); hardware test |
| Volume 0 to 200% or remove sound | Done | Hardware test |
| Export presets: same as recording, web 1080p, small 720p, 4K HEVC | Done | Unit tests (sizing) |
| Real progress, cancel at any time; partial files are removed; original never changed | Done | Hardware test (cancel) |
| Fast export without re-encoding when only time is cut (cuts move to the nearest key frame) | Done | Hardware test |
| Exports are added to the library | Done | Needs first run on Windows |

Known gaps:
- Re-encoding runs at decode speed on the CPU path for cropping; very long 4K edits will take a while.
- No transitions, text overlays or multi-file timelines; the spec asks for trimming and export only.

## Phase 8: GitHub updater

| Feature | Status | Tested on |
| --- | --- | --- |
| Check GitHub Releases (manual, and automatic in the background at start-up), Stable/Beta/Development channels | Done | Unit tests (fake GitHub) |
| Signed release manifest (ECDSA P-256), version/tag/product/channel checks, unsigned or forged releases ignored | Done | Unit tests |
| Shows current and latest version, release date, notes and download size | Done | Needs first run on Windows |
| HTTPS download with progress and cancel; size and SHA-256 must match the signed manifest | Done | Unit tests |
| Package validation: must contain the app, no paths outside the install folder | Done | Unit tests |
| Separate update helper replaces files after the app closes, then restarts it | Done | Unit tests (folder swap); needs first run |
| Automatic rollback if the new version fails to start; manual "go back" | Done | Unit tests |
| Settings, database and recordings preserved; update history recorded and shown | Done | Unit tests (history) |
| Repository and public key configured in appsettings.json in the install folder; no secrets in the app | Done | Unit tests (options) |
| Release signing tool (keygen, sign, verify) | Done | Built; used by the release workflow |

Known gaps:
- Updates stay disabled until the owner creates the signing key and adds the public key (see docs/UPDATES.md).
- Installs that need administrator rights (Program Files) cannot be swapped by the helper; the installer
  in Phase 10 installs per user so updates need no elevation.

## Phase 9: Security and optimization

| Feature | Status | Tested on |
| --- | --- | --- |
| Crash-safe recordings (fragmented MP4, on by default, can be turned off in Settings) | Done | Builds; needs a hardware run with a forced crash |
| Crash recovery: a recording cut short by a crash is added to the library as Interrupted, file kept | Done | Integration tests (simulated crash) |
| Temp cleanup of old update downloads and helper copies, app's own temp folder only | Done | Integration tests |
| Benchmarks project for frame pacing, audio mixing, library filtering, manifest verification | Done | Run on Linux build agent; numbers in docs/PERFORMANCE.md |
| Security review and threat model | Done | docs/SECURITY.md |
| Vulnerable package check | Done | No known vulnerabilities (2026-12-07) |
| Library "open" only hands media files to the shell | Done | Code review |

Known gaps:
- CPU, GPU, memory and drift under real recording must still be measured on Windows hardware
  (list in docs/PERFORMANCE.md).
- No external security audit.

## Phase 10: Packaging and release

| Feature | Status | Tested on |
| --- | --- | --- |
| Self-contained win-x64 publish (no .NET install needed) | Done | Release workflow (Windows runner) |
| Standalone single-file update helper, so updates work without the app's runtime files | Done | Release workflow checks it is in the package |
| Per-user Inno Setup installer, Start menu and optional desktop shortcut, uninstall keeps user data | Done | Release workflow: silent install and uninstall |
| Updates keep the setup's uninstaller and refresh the version shown in Settings > Apps | Done | Unit test (uninstaller); registry part needs first run |
| GitHub release workflow: test, package, verify signed manifest, approval, publish to releases repo | Done | Package job on PR; publish job needs the owner's secrets |
| Optional Authenticode signing when a certificate is added | Done | Not run: no certificate yet |
| Release, code signing and install documentation | Done | docs/RELEASING.md, README |

Known gaps:
- No code-signing certificate yet, so SmartScreen warns on first run. The app does not claim a verified publisher.
- No release has been published yet: the owner must create the signing key, the releases repository and the
  secrets listed in docs/RELEASING.md.

## First-run fixes (after the first run on a real PC)

| Change | Status | Tested on |
| --- | --- | --- |
| Webcam page no longer crashes (slider bounds were the wrong type) | Done | Page test: failed before the fix on CI, passes after |
| Page test opens every page in dark and light themes on Windows CI | Done | CI (windows-latest) |
| An error shows one dialog at a time; the same error at most once a minute (all are logged) | Done | Code review; needs first run |
| Main window opens maximized and restores to its last size from the tray | Done | Needs first run |
| Closing the window while recording keeps recording in the tray | Done | Needs first run |
| Exit from the tray while recording asks, then stops and saves the recording first | Done | Needs first run |
| Tray menu: start/stop recording, take screenshot, recordings library | Done | Needs first run |
| "Recording saved" notice with file name, length and size | Done | Needs first run |
| Start with Windows (per user, opens in the tray) | Done | Needs first run |
| Library picks up videos already in the recordings folder | Done | Needs first run |
| Large on-screen 3-2-1 countdown (excluded from capture); main window minimizes while recording | Done | Needs confirmation on a real PC |
| Window list hides windows smaller than 64x64 | Done | Real PC (Intel Iris Xe): tiny window hidden, normal one listed |
| Recording stops with a clear message if no picture arrives in 5 s; no unplayable file is saved or listed | Done | Real PC: fake no-frame source stopped in ~6 s, state Failed |
| Full-screen recording plays (moov present, 10 s 1920x1200 30 fps) | Done | Real PC (Intel Iris Xe) |
| All 11 hardware tests pass (recording H.264/HEVC/audio, capture, region, export, webcam) | Done | Real PC (Intel Iris Xe, driver 32.0.101.7088) |
| Home shows recent recordings with Play and Show in folder; more quick actions; stale "arrives in Phase N" text removed | Done | Page test |

## Later phases

Pages for recording, webcam, screenshots, library and editor state which phase delivers them.
They show no controls until the engine behind them exists.

- [x] Phase 2: Capture engine (see above)
- [x] Phase 3: Recording and encoding (see above)
- [x] Phase 4: Audio (see above)
- [x] Phase 5: Advanced recording features (see above)
- [x] Phase 6: Recording library (see above)
- [x] Phase 7: Video editor (see above)
- [x] Phase 8: GitHub updater (see above)
- [x] Phase 9: Security and optimization (see above)
- [x] Phase 10: Packaging and release (see above)
