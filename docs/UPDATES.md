# Updates, signing and rollback

## Release artifacts

Each GitHub release (`vX.Y.Z`) contains:

| File | Purpose |
|---|---|
| `VoiceSyncX-Setup-X.Y.Z.exe` | Branded installer (first install, repair) |
| `VoiceSyncX-X.Y.Z-win-x64.zip` | Update package (complete app folder) |
| `manifest.json` | Version, notes, package URL, size and SHA-256 |
| `manifest.json.sig` | ECDSA P-256 / SHA-256 signature over the exact bytes of `manifest.json` |
| `SHA256SUMS.txt` | Hashes of all files, for manual verification |

The app reads `https://github.com/amirhb259/voicesync-x/releases/latest/download/manifest.json`
(and `.sig`), at most every 6 hours (configurable, can be turned off) and on demand.

## Verification chain

1. Download `manifest.json` (≤ 1 MB) and `manifest.json.sig` (≤ 64 KB).
2. Verify the signature with the public keys compiled into the app
   (`src/VoiceSyncX.Update/UpdateKeys.cs`). Unknown key, wrong algorithm, malformed or invalid
   signature → rejected (fail closed).
3. Check product, HTTPS package URL, SHA-256 format; compare versions (only newer versions are
   offered; versions that previously failed are never offered again).
4. Download the package and verify **size and SHA-256** against the signed manifest while
   streaming. Any mismatch deletes the download.
5. Extract to `app-X.Y.Z.staging` with zip-slip protection, check that `VoiceSyncX.App.exe` exists,
   atomically rename to `app-X.Y.Z`, and mark the version as *pending*.

The private key exists only as the GitHub Actions secret `UPDATE_SIGNING_KEY` (and in the
maintainer's offline backup). `vsx-release sign` refuses to sign with a key the app would not
trust, so an unsigned or mis-signed release cannot be published by accident.

## Side-by-side install and automatic rollback

```
%LOCALAPPDATA%\Programs\VoiceSyncX\
  VoiceSyncX.exe     launcher (Start menu target)
  state.json         { current, previous, pending, lastRollback, badVersions }
  app-1.1.0\         new version
  app-1.0.0\         previous version (kept for rollback)
  health\1.1.0.ok    written by the app once it has been running for a few seconds
```

After an update the app restarts through the launcher, which:

- starts the pending version and waits up to 60 s for its health marker;
- if the process exits with an error code before reporting healthy, **rolls back immediately**
  to the previous version, marks the failed version as bad and starts the previous one — the app
  then explains what happened;
- if a pending version never becomes healthy across two starts, rolls back as well;
- once healthy, clears *pending* and deletes versions older than the previous one.

Users can also roll back manually: **About → Roll back to X.Y.Z**.

This flow was tested end to end with real builds: 1.0.0 → 1.0.1 (update applied, healthy) →
1.0.2 deliberately broken (missing `VoiceSyncX.Core.dll`) → crash `0xE0434352` detected →
automatic rollback to 1.0.1 with the notice shown.

## Releasing

```powershell
# one-time: generate the key pair (private key stays outside the repository)
dotnet run --project tools/VoiceSyncX.ReleaseTool -- keygen --private-out $HOME/.voicesyncx/update-signing-key.pem --keys-source src/VoiceSyncX.Update/UpdateKeys.cs
gh secret set UPDATE_SIGNING_KEY < $HOME/.voicesyncx/update-signing-key.pem

# each release
#   1. add a "## [X.Y.Z]" section to CHANGELOG.md
#   2. git tag vX.Y.Z && git push origin vX.Y.Z
# .github/workflows/release.yml builds, tests, signs and publishes the release.
```

### Rotating the signing key

Add the new public key to `UpdateKeys.Trusted` (keep the old one), release, switch the
`UPDATE_SIGNING_KEY` secret to the new private key for later releases, and remove the old public
key after most users have updated.

### Testing updates locally

Set `VOICESYNCX_UPDATE_FEED=http://127.0.0.1:8765/` before starting the launcher and serve a
folder with `manifest.json`, `manifest.json.sig` and the package. Plain HTTP is accepted only when
both the feed and the package URL are loopback addresses; signature and hash checks still apply.
