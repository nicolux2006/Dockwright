# Releasing

1. Raise `Version` in `Directory.Build.props`, commit and push. Wait for CI.
2. Tag and push: `git tag v1.2.3 && git push origin v1.2.3`.
3. The release workflow builds x64 and arm64 and creates a draft.
4. `build/Publish-Release.ps1 -Version 1.2.3` signs `update.json` on your computer and publishes the draft. Installed copies find it within a day.

## Update signing key

Dockwright accepts an update only if `update.json` is signed with the private key that belongs to `PublicKey` in `Updater.cs`.

- The private key is **not** in the repository. It is stored only in `~/.dockwright/update-signing-key.pem` on the maintainer's computer, not on GitHub.
- **Keep a backup.** Without the key, existing installations cannot be updated automatically any more.
- If it leaks, create a new one, change `PublicKey` and ask users to install the next version by hand.

## Local build

```powershell
build/Build-Release.ps1 -Arch x64      # dist/Dockwright-Setup-x64.exe and dist/Dockwright-Portable-x64.zip
build/New-UpdateManifest.ps1 -Version 1.2.3
```

`DOCKWRIGHT_UPDATE_SOURCE` points a program at another address, for example a local web server. The signature is still checked.
