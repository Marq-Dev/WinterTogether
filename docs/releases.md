# Publishing Winter Together

The desktop launcher requests [latest.txt](https://github.com/Marq-Dev/WinterTogether/releases/latest/download/latest.txt) when it starts. It checks the version, verifies the RSA signature with its embedded publisher key and accepts only a newer package with the signed SHA-256 digest. The package request uses the specific release tag so that a new release appearing mid-download cannot substitute another build. If an update check fails, the installed version can still start. See `%LOCALAPPDATA%\WinterTogether\install.log`.

## Official releases

1. Increment the version in `Build.ps1`. Build once on the signing account with the game's managed assemblies available. Preserve the encrypted `.local\publisher.key` and its Windows user profile. Its public half must match [release/public.xml](../release/public.xml).
2. Run `.\Test.ps1`, `.\tests\FreshInstall.ps1`, the [live multiplayer suite](../README.md#build-and-test) and `.\tests\Release.ps1 -Local`. Record the plugin and installer hashes. Keep these exact binaries. A rebuild changes the digest.
3. Push the reviewed source and verify the [Windows tests](https://github.com/Marq-Dev/WinterTogether/actions). Publish the corresponding tag from the tested commit. Use a regular release marked latest so anonymous downloads resolve. Do not publish a private key, game files, dependency archives, test profiles or logs.
4. Verify both download URLs and signed metadata with `.\tests\Release.ps1`. GitHub Actions also runs this verification for the specific published tag.

For example, after the tests have passed and the notes are ready, use the following from the repository root.

```powershell
$version = (Get-Content .\dist\updates\latest.txt)[1]
$revision = git rev-parse HEAD
.\tests\Release.ps1 -Local -Tag "v$version"
gh release create "v$version" .\dist\WinterTogether.exe ".\dist\updates\WinterTogether-$version.exe" .\dist\updates\latest.txt --target $revision --title "Winter Together $version" --notes-file .\artifacts\notes.md --latest
.\tests\Release.ps1 -Tag "v$version"
.\tests\Release.ps1
```

`WinterTogether.exe` is the permanent installer link. `WinterTogether-<version>.exe` is the identical, versioned package consumed by the updater. `latest.txt` contains the WT1 format marker, version, SHA-256 digest and Base64 signature. The first three lines with LF endings form the signed content. The update signature is separate from Windows Authenticode.

## Local builds and forks

The first build generates an independent key if one is missing. Its private half is protected by Windows DPAPI for the current account. Do not replace or commit a publisher's private key. A new key needs a new trusted installer. A fork should set its own `-Feed` URL at build time and replace the public test key with its own `artifacts\public.xml`. To develop without web updates, use `.\Build.ps1 -Feed ''`. The launcher can read a local `updates` folder beside the executable. An explicit `feed.txt` containing an HTTPS directory URL can override the default location, but cannot change the trusted key.

An early development launcher that predates the public feed must be pointed at `https://github.com/Marq-Dev/WinterTogether/releases/latest/download` in `%LOCALAPPDATA%\WinterTogether\feed.txt` or upgraded by running the current public installer once.
