# Security review

Reviewed in Phase 9 (December 2026) against the code on branch `phase-9/hardening`. This is a self-review by
the development team, not an external audit.

## What the app holds

| Data | Where | Protection |
| --- | --- | --- |
| Recordings and screenshots | Folders the user chooses (default: Videos and Pictures) | Normal Windows file permissions. Never uploaded. |
| Settings (`settings.json`) | `%LOCALAPPDATA%\DTechCaptureStudio` | Per-user folder. Holds no passwords, tokens or keys. |
| Library database (`capture-studio.db`) | Same folder | File paths, sizes and dates only. |
| Logs | `...\logs` | File names and errors. No frame data, no audio, no keystrokes. |
| Update public key, repository name | `appsettings.json` next to the app | Public values only. |

The app stores no secrets, so there is nothing to encrypt with DPAPI today. If a future feature needs to keep
a credential (for example a cloud upload token), it must be stored with DPAPI (`ProtectedData`, CurrentUser)
and never in `settings.json` as plain text.

## Threats considered

| Threat | Mitigation | Where |
| --- | --- | --- |
| Fake or tampered update | Manifest signed with ECDSA P-256; the private key never ships or lives in the repo. Checksums come only from the signed manifest, never from a file next to the package. | `Updater/ReleaseManifest.cs`, `docs/UPDATES.md` |
| Downgrade or wrong-product package | Version, tag, product id and channel inside the signed manifest are checked. | `Updater/UpdateService.cs` |
| Update over plain HTTP or a redirect to it | Only https URLs accepted for the API and every download. | `UpdaterOptions.Validate`, `GitHubReleaseSource` |
| Zip slip (paths escaping the install folder) | Every entry is resolved and rejected if it leaves the target folder. | `UpdatePackage.Validate` |
| Broken update leaves the app unusable | Old version kept; helper rolls back if the new one does not stay up for 20 s. | `Updater/Installer.cs` |
| SQL injection | All queries are parameterised (Dapper). The only interpolated part is a constant column list. | `Infrastructure/Data/RecordingRepository.cs` |
| Running a program by "opening" a library item | Only video and picture extensions are passed to the shell. | `App/Services/DialogService.cs` |
| Recording toolbar or app windows leaking into recordings | Toolbar uses `WDA_EXCLUDEFROMCAPTURE`. | `App/Overlays/RecordingToolbarWindow.cs` |
| Recording without the user knowing | Recording only starts from a user action or the user's own hotkey; tray icon and toolbar show it. | `App/Services/StudioController.cs` |
| Accidental data loss | Deleting from the library asks first and uses the Recycle Bin. Nothing is deleted automatically. The temp cleaner only touches the app's own temp folder. | `LibraryService`, `TempCleaner` |
| Vulnerable dependencies | `dotnet list package --vulnerable --include-transitive` reported no known vulnerabilities on 2026-12-07. Re-run before every release. | CI / release checklist |
| Secrets in the repository | None committed. The release signing key is a GitHub Actions secret in the release workflow only. | `.github/workflows` |

## Not yet done

- No external penetration test or code audit.
- The app is not code-signed until the owner buys a certificate (see `docs/RELEASING.md`). Until then Windows
  SmartScreen will warn on first run, and the installer must not claim a verified publisher.
- The update helper runs from the app's per-user temp folder. Any program running as the same user could
  already change the per-user install itself, so this adds no new privilege, but a signed helper would let
  the app check it before starting it.

## Reporting a problem

Please report security issues privately to DTech Softwares rather than opening a public issue.
