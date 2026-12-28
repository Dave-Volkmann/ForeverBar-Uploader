# ForeverBar Uploader

ForeverBar Uploader is a free, open-source Windows desktop application that automatically uploads export data collected by the [ForeverBar addon](https://github.com/Dave-Volkmann/Forever-Bar) to the [Azeroth Forever community database](https://azeroth-forever.net/).

It is built in C# with .NET 10 and Windows Forms. The uploader detects compatible World of Warcraft installations, processes the addon's existing AFD export blocks and displays server-confirmed import results. Uploading is strictly opt-in.

**Latest published version:** 1.1.0 (unsigned portable prerelease). Version 1.2.0 prepares a ClickOnce installer and automatic program update checks at startup. The Setup-only release and HTTPS deployment workflow is prepared; public signed installers and live updates remain disabled until Certum and server configuration are complete.

[MIT License](LICENSE) · [Privacy Policy](PRIVACY.md) · [Code Signing Policy](CODE_SIGNING.md) · [Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases)

## Features

- Automatic detection of World of Warcraft installations with manual folder selection.
- Optional background uploads and Windows startup.
- Server-confirmed upload status, import statistics and a local upload history.
- Local queue with automatic retries for temporary network failures.
- Safe, receipt-based cleanup only after WoW has fully exited and the final upload is confirmed. Uploads after /reload remain available.
- Current application version displayed in the lower-right corner.
- ForeverBar branding and a Windows notification-area icon.

## Getting started

### Windows installation (planned)

After Certum issuance and verification, new public releases will contain only `ForeverBar-Uploader-Setup.exe`. The installer retrieves the signed files from [Azeroth Forever](https://azeroth-forever.net/) and checks for updates before every application start. The public installer is not available yet.

### Portable Windows build (legacy version)

Download a published ZIP from [GitHub Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases) when available. The current portable Windows x64 build requires the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). Extract the entire ZIP into a folder, then run `ForeverBar.Uploader.exe`.

Early builds are unsigned; do not disable Windows security protections to run them.

### Build from source

Requirements: Visual Studio 2026 or another compatible version with the .NET desktop development workload and the .NET 10 SDK.

1. Open `ForeverBar-Uploader.sln`.
2. Select `ForeverBar.Uploader` as the startup project and press **F5**.

### Configure uploads

1. The application automatically searches for the WoW installation directory at startup if no valid path is saved. If several suitable installations are found, select the intended one. Use **Automatisch suchen** (Search automatically) or **Auswählen…** (Browse) to change the path manually.
2. Enable voluntary data collection in the ForeverBar addon, then separately allow automatic uploads in the uploader.
3. After a normal logout or `/reload`, the addon writes its export to disk. The uploader checks for new data every 30 seconds, including when minimized to the notification area.

The website must provide API v1 at `https://azeroth-forever.net/api/foreverbar/v1/upload` and the existing import permission for the intended users. The uploader sends one pre-generated AFD code per POST request (AFD2, or AFD1 if client compression is unavailable). It neither decodes AFD nor executes Lua, and it does not transmit complete SavedVariables files or WoW account or character names. It does not modify the game client. With the compatible addon, it may locally remove confirmed collector data from the dedicated ForeverBar SavedVariables file, only after the game is fully closed.

## Installation detection

The search checks running WoW processes, Windows installation entries and typical folders on local drives. An installed ForeverBar addon (manifest or saved settings) takes precedence over a generic WoW client. If the quick search cannot find ForeverBar, the application performs a limited search of local drives (up to 8,000 folders and five levels deep), skipping system directories and directory links. Only paths and the presence of required files are checked; no game or character data is uploaded by the search. A valid saved path remains unchanged at startup.

## Upload reliability

Pending export blocks are stored locally under `%LOCALAPPDATA%/ForeverBarUploader/outbox`. SHA-256 serves as a local content identifier. A pending block is removed only after a matching server-side JSON acknowledgement. Rejected blocks remain local and can be retried explicitly. Network errors trigger retries.

Disabling automatic uploads pauses transmission; a request already accepted by the server cannot be recalled. The queue is retained and processing resumes when consent is renewed. Windows startup is optional. Portable builds start the current executable in the notification area; an installed ClickOnce build starts through its stable Start menu link so the startup update check is retained. The installed build currently opens its normal window.

## Import confirmation

The application displays server-side import counts for the last confirmed export block, just like a manual website upload: submitted observations and actual new or updated entries. Previously processed exports are explicitly marked as duplicates.

The upload history contains the last 100 local confirmations, including timestamps, duplicate status and counts, but no AFD codes. Older confirmations or API versions display “Keine Statistik verfügbar” (No statistics available). Full statistics require the website's database module version 0.12.189 or later.

## Automatic addon data cleanup

With ForeverBar **1.6.11** and Uploader **1.2.0**, uploads remain available after logout, game exit and `/reload`. The addon's last successful complete export authorizes cleanup in its own SavedVariables file. Failed or disabled exports revoke that authorization; older addon versions remain upload-compatible but are not cleaned by this uploader.

The uploader waits until no recognized WoW process is running. It rereads the final `WTF/Account/<account>/SavedVariables/ForeverBar.lua` file, checks the addon authorization, both manifests and exact server-confirmed AFD hashes for **every** block of that account's final snapshot. New saves, ambiguous metadata, rejected blocks, an unavailable process check or a running game defer cleanup. It does not execute Lua or decode AFD blocks.

Only the confirmed collection entries and their transport metadata are removed. Other variables, settings, profiles and unexported collections remain intact. The replacement is atomic and creates one local recovery backup (`ForeverBar.lua.uploader-backup`) beside the file; the backup contains the prior SavedVariables and can be removed manually after successful verification. The game retains its own backups independently. No startup recompression or receipt-bridge write is needed. If WoW is restarted too quickly or the uploader is not running, cleanup is retried when the game is next closed and the uploader is enabled.

## Tests

```sh
dotnet build ForeverBar-Uploader.sln
dotnet run --project ForeverBar.Uploader.Core.Tests
```

Tests use simulated HTTP responses, never the live database. Installation detection is also checked with synthetic directory structures. The Windows interface and installation detection on a real player's PC should be tested before publication.

## Distribution and releases

GitHub Actions builds and tests an **unsigned Windows x64 development candidate** (requires the .NET 10 Desktop Runtime x64). The candidate is available in the artifacts of its workflow run. An Actions artifact alone is not a public GitHub release.

### Prepare a ClickOnce release

1. Update the version in `Directory.Build.props` and the English and German sections of `CHANGELOG.md` before merging to `main`.
2. Run **Release-Entwurf vorbereiten (ClickOnce)** on `main` in [GitHub Actions](https://github.com/Dave-Volkmann/ForeverBar-Uploader/actions). This builds an unsigned, clean webserver artifact only.
3. After Certum issuance, configure the protected signing/deployment environments and complete the Windows acceptance tests in [ClickOnce deployment](docs/CLICKONCE.md). Sign the exact CI artifact via authenticated SimplySign Desktop and submit it using [Certum setup](docs/CERTUM_SETUP.md). Only verified signed files are uploaded to the webserver. The new manifest is activated last.
4. Review the GitHub release draft after a successful deployment. Its sole uploaded release asset is `ForeverBar-Uploader-Setup.exe`; the SHA-256 is in the bilingual description. Click **Publish release** only after successful installation testing. Existing releases/tags are never overwritten.

Portable ZIP releases before 1.2.0 remain available as legacy releases. The portable verification build is retained internally; it is no longer the public release workflow. The local Visual Studio profile retains a reserved placeholder URL by default; CI and the release workflow use the stable production HTTPS location, but previews are not installable public releases. See [Certum setup](docs/CERTUM_SETUP.md). Do not disable Windows security protections.

## Uninstallation

1. Disable automatic uploads and Windows startup, then select **Beenden** (Exit) from the application's notification-area menu.
2. For the portable version, remove the extracted application folder. Once a ClickOnce installer is available, remove the installed application through Windows **Settings → Apps → Installed apps**.
3. Optionally remove `%LOCALAPPDATA%/ForeverBarUploader` only if you no longer need its local queued data (including unsubmitted observations), settings and receipts.

Removing local uploader data does not delete observations already imported into the website or uninstall the ForeverBar addon.

## License

This repository is licensed under the [MIT License](LICENSE). It covers the uploader's own source code and assets, not the separate ForeverBar addon or website repositories. Trademarks and third-party runtimes remain subject to their respective owners' rights and license terms.

## Code signing policy

See the [Code Signing Policy](CODE_SIGNING.md) and [Privacy Policy](PRIVACY.md). Certum Cloud Code Signing integration is being prepared. No issued certificate or signed release is claimed until verified.
