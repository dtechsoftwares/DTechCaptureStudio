# Updates: how they work and how to set them up

## Trust model

- Releases are published as GitHub Releases in the repository named in `appsettings.json`
  (`Updates:Owner` and `Updates:Repository`, default `dtechsoftwares/DTechCaptureStudio-releases`).
  That file sits in the install folder, so a user's own settings cannot point the app somewhere else.
- Each release carries three assets: the package (`DTechCaptureStudio-<version>-win-x64.zip`),
  `release-manifest.json` and `release-manifest.json.sig`.
- The manifest lists the version, channel, release notes, and the package's exact size and SHA-256.
  It is signed with ECDSA P-256 / SHA-256. The app holds only the **public** key
  (`Updates:ManifestPublicKeyPem`) and accepts a release only when:
  1. the signature verifies with that key;
  2. the manifest is for this product, matches the release tag, and is newer than the installed version;
  3. the channel is allowed (Stable < Beta < Development);
  4. the downloaded package has exactly the signed size and SHA-256, and passes zip checks
     (contains `DTechCaptureStudio.exe`, no path escapes the install folder).
  GitHub's own size or checksum fields are never trusted.
- Downloads use HTTPS only. Nothing needs a GitHub token.
- Until a public key is configured, the app reports that updates are not set up and never installs anything.

## Installation and rollback

1. The app downloads and verifies the package, then starts `DTechCaptureStudio.UpdateHelper` from a
   temporary copy and closes.
2. The helper waits for the app to exit, unpacks the package to `<install>.staging`, moves the current
   install to `<install>.previous`, and moves the new version into place.
3. It starts the new version. If it exits with an error within 20 seconds, the previous version is
   restored and started, and the failure is recorded.
4. **Updates > Go back to the previous version** restores `<install>.previous` on request.
5. Settings, the database, logs and recordings live outside the install folder and are never touched.
   Every outcome is recorded in `update-history.json` in the data folder and shown on the Updates page.

## One-time key setup (owner only)

Run on your own PC, not in CI:

```
dotnet run --project tools/DTechCaptureStudio.ReleaseTool -- keygen --private-key-out C:\secure\dtech-release-key.pem
```

- Store the private key in a password manager and as the GitHub Actions secret
  `DTECH_RELEASE_SIGNING_KEY` on the source repository. Never commit it.
- Paste the printed public key into `src/DTechCaptureStudio.App/appsettings.json` as
  `ManifestPublicKeyPem` (keep the line breaks as `\n`), and commit that change.
- If the private key is ever exposed, create a new pair, ship a release signed with the **old** key that
  contains the **new** public key, then sign everything after it with the new key.

## Signing a release by hand

```
dotnet run --project tools/DTechCaptureStudio.ReleaseTool -- sign --package DTechCaptureStudio-1.0.0-win-x64.zip ^
  --version 1.0.0 --channel Stable --notes notes.md --out release --private-key C:\secure\dtech-release-key.pem
dotnet run --project tools/DTechCaptureStudio.ReleaseTool -- verify --folder release --public-key public.pem
```

The release workflow (see `docs/RELEASING.md`) does this automatically.
