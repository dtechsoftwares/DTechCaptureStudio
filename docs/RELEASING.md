# Releasing

Releases are built by `.github/workflows/release.yml` on a Windows runner and published to the separate
public repository **dtechsoftwares/DTechCaptureStudio-releases**, which is what the in-app updater reads.

## What a release contains

| File | Used by |
| --- | --- |
| `DTechCaptureStudio-<version>-setup-win-x64.exe` | People installing for the first time |
| `DTechCaptureStudio-<version>-win-x64.zip` | The in-app updater |
| `release-manifest.json` | The in-app updater: version, channel, notes, package size and SHA-256 |
| `release-manifest.json.sig` | ECDSA P-256 signature over the manifest |

The setup installs per user into `%LocalAppData%\Programs\DTechCaptureStudio` without administrator rights,
adds a Start menu shortcut (desktop shortcut optional) and an entry in Settings > Apps. Uninstall removes the
app files only. Settings, the library database and recordings are kept.

## One-time setup (owner)

1. **Create the releases repository.** Public, named `DTechCaptureStudio-releases`, under `dtechsoftwares`.
   It can be empty; the workflow adds releases to it.
2. **Create the update signing key** on your own PC (never on a shared machine):
   ```powershell
   dotnet run --project tools/DTechCaptureStudio.ReleaseTool -- keygen --private-key-out $HOME\dtech-release-key.pem
   ```
   Paste the printed public key into `src/DTechCaptureStudio.App/appsettings.json`,
   `Updates:ManifestPublicKeyPem`, and commit that. Keep the `.pem` file in a password manager.
3. **Add repository secrets** in this repository (Settings > Secrets and variables > Actions):
   - `DTECH_RELEASE_SIGNING_KEY`: the full contents of the private `.pem` file.
   - `RELEASES_REPO_TOKEN`: a fine-grained personal access token with **Contents: Read and write** on
     `DTechCaptureStudio-releases` only.
4. **Create an environment** named `release` (Settings > Environments). Add yourself as a required reviewer
   so nothing is published without your click.
5. Optional, once you have a certificate: add `CODE_SIGNING_PFX_BASE64` and `CODE_SIGNING_PFX_PASSWORD`
   (see Code signing below).

## Making a release

1. Update `VersionPrefix` in `Directory.Build.props` if you want local builds to show the new version.
2. Add release notes as `docs/release-notes/<version>.md` (optional; otherwise a one-line note is used).
3. Tag and push:
   ```powershell
   git tag v1.0.0
   git push origin v1.0.0
   ```
   Use `v1.1.0-beta.1` or `-rc.1` for the Beta channel. Any other pre-release suffix goes to Development.
   You can also run the workflow by hand from the Actions tab and type the version.
4. The workflow builds, runs all tests, packages, installs and uninstalls the setup silently as a check,
   verifies the signed manifest against the public key in `appsettings.json`, then waits for your approval
   on the `release` environment before creating the GitHub release in the releases repository.

The workflow refuses to publish if the manifest is unsigned, if the app has no public key, or if the two do
not match, so a release that installed apps could not verify never goes out.

## Building locally

```powershell
./build/package.ps1 -Version 1.0.0
```

Without `DTECH_RELEASE_SIGNING_KEY` set, this produces the setup and zip but no manifest. The output goes to
`artifacts/`. Inno Setup 6 is installed through Chocolatey if it is missing.

## Code signing

The app and installer are **not code-signed** today. Windows SmartScreen will show "Windows protected your
PC" and "Unknown publisher" the first time someone runs the setup. Nothing in the setup, the app or this
documentation claims a verified publisher, and nothing should until a certificate is in place.

To sign:

1. Buy an OV or EV code-signing certificate issued to DTech Softwares (or use Azure Trusted Signing if your
   business qualifies). Since 2023, certificates are issued on hardware tokens or cloud HSMs; a cloud HSM or
   Azure Trusted Signing is easiest to use from GitHub Actions.
2. For a `.pfx`-based certificate: store it base64-encoded as `CODE_SIGNING_PFX_BASE64` and its password as
   `CODE_SIGNING_PFX_PASSWORD`. `build/package.ps1` then signs `DTechCaptureStudio.exe`, the update helper
   and the setup with SHA-256 and a timestamp.
3. For a cloud HSM or Azure Trusted Signing, replace the `Sign-Files` function in `build/package.ps1` with the
   provider's signing command. Nothing else changes.

Signing the update manifest (above) and Authenticode code signing are separate. The manifest signature is
what protects automatic updates and is required for every release.

## Before every release

- [ ] CI is green on `main`.
- [ ] `dotnet list DTechCaptureStudio.slnx package --vulnerable --include-transitive` is clean (CI checks it).
- [ ] The hardware tests pass on a real Windows PC (`DTECH_HARDWARE_TESTS=1`, see README).
- [ ] Release notes written.
- [ ] After publishing, install the previous version, check for updates in the app and update to the new one.
