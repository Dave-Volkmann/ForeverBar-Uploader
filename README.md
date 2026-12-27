# ForeverBar Uploader

ForeverBar Uploader is a free, open-source Windows desktop application that automatically uploads export data collected by the [ForeverBar addon](https://github.com/Dave-Volkmann/Forever-Bar) to the [Azeroth Forever community database](https://azeroth-forever.net/).

It is built in C# with .NET 10 and Windows Forms. The uploader detects compatible World of Warcraft installations, processes the addon's existing AFD export blocks and displays server-confirmed import results. Uploading is strictly opt-in.

**Latest published version:** 1.1.0 (unsigned portable prerelease). Version 1.2.0 prepares a ClickOnce installer and automatic program update checks at startup. Public signed installers and live application updates are not available yet; SignPath Foundation integration is pending.

[MIT License](LICENSE) · [Privacy Policy](PRIVACY.md) · [Code Signing Policy](CODE_SIGNING.md) · [Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases)

## Features

- Automatic detection of World of Warcraft installations with manual folder selection.
- Optional background uploads and Windows startup.
- Server-confirmed upload status, import statistics and a local upload history.
- Local queue with automatic retries for temporary network failures.
- Safe, receipt-based cleanup of confirmed addon data on the next full game startup.
- ForeverBar branding and a Windows notification-area icon.

## Getting started

### Portable Windows build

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

The website must provide API v1 at `https://azeroth-forever.net/api/foreverbar/v1/upload` and the existing import permission for the intended users. The uploader sends one pre-generated AFD code per POST request (AFD2, or AFD1 if client compression is unavailable). It neither decodes AFD nor executes Lua, and it does not transmit complete SavedVariables files or WoW account or character names. It does not modify the game client or SavedVariables; only the local addon receipt file described below may be updated.

## Installation detection

The search checks running WoW processes, Windows installation entries and typical folders on local drives. An installed ForeverBar addon (manifest or saved settings) takes precedence over a generic WoW client. If the quick search cannot find ForeverBar, the application performs a limited search of local drives (up to 8,000 folders and five levels deep), skipping system directories and directory links. Only paths and the presence of required files are checked; no game or character data is uploaded by the search. A valid saved path remains unchanged at startup.

## Upload reliability

Pending export blocks are stored locally under `%LOCALAPPDATA%/ForeverBarUploader/outbox`. SHA-256 serves as a local content identifier. A pending block is removed only after a matching server-side JSON acknowledgement. Rejected blocks remain local and can be retried explicitly. Network errors trigger retries.

Disabling automatic uploads pauses transmission; a request already accepted by the server cannot be recalled. The queue is retained and processing resumes when consent is renewed. Windows startup is optional. Portable builds start the current executable in the notification area; an installed ClickOnce build starts through its stable Start menu link so the startup update check is retained. The installed build currently opens its normal window.

## Import confirmation

The application displays server-side import counts for the last confirmed export block, just like a manual website upload: submitted observations and actual new or updated entries. Previously processed exports are explicitly marked as duplicates.

The upload history contains the last 100 local confirmations, including timestamps, duplicate status and counts, but no AFD codes. Older confirmations or API versions display “Keine Statistik verfügbar” (No statistics available). Full statistics require the website's database module version 0.12.189 or later.

## Automatic addon data cleanup

With ForeverBar 1.6.9 (including the cleanup feature) and Uploader 1.1.0, confirmed collections are cleaned up automatically on the next full WoW startup. The uploader reads only additional local batch IDs and unchanged AFD export blocks.

Once all blocks belonging to a build/language export have been acknowledged by the server, the uploader writes a small local receipt to the addon-provided file:

`Interface/AddOns/ForeverBar/ForeverBarUploadReceipts.lua`

The uploader never modifies SavedVariables or raw collector data externally. The addon deletes only a stored collection that exactly matches the acknowledged snapshot. If new or changed observations have appeared, receipt information is missing or an error occurs, the collection is retained in full and the next export is checked again.

Older addon versions remain compatible with uploads, but without automatic cleanup. The receipt contains only randomly generated local IDs, not AFD data, account names or credentials.

## Tests

```sh
dotnet build ForeverBar-Uploader.sln
dotnet run --project ForeverBar.Uploader.Core.Tests
```

Tests use simulated HTTP responses, never the live database. Installation detection is also checked with synthetic directory structures. The Windows interface and installation detection on a real player's PC should be tested before publication.

## Distribution and releases

GitHub Actions builds and tests an **unsigned Windows x64 development candidate** (requires the .NET 10 Desktop Runtime x64). The candidate is available in the artifacts of its workflow run. An Actions artifact alone is not a public GitHub release.

### Prepare a release

1. Update the version in `Directory.Build.props` and the corresponding `English` and `Deutsch` sections of `CHANGELOG.md` through a pull request to `main`.
2. In [GitHub Actions](https://github.com/Dave-Volkmann/ForeverBar-Uploader/actions), select **Release-Entwurf vorbereiten** (Prepare release draft), then **Run workflow → main**. The Windows build, tests and package verification run again.
3. Review the automatically created draft on [GitHub Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases), including the ZIP, SHA-256 checksum and release notes. Only **Publish release** makes it public. The workflow currently creates an unsigned prerelease draft rather than publishing it automatically. Existing versions are not overwritten.

To update only the bilingual description of an existing unpublished unsigned prerelease draft, run the same workflow with **refresh_draft_notes** enabled. This preserves the original ZIP, checksum, target commit, run ID and draft status and explicitly retains or restores the intended version tag if GitHub assigned an internal draft placeholder. The German changelog must match the original build. If GitHub rejects the tag update, review the existing draft in the web interface; never change its target to a newer commit just to make publication succeed. It does not publish the release.

The [ClickOnce installation profile](docs/CLICKONCE.md) and separate verification workflow prepare an unsigned candidate; its placeholder update URL is deliberately not live. Production hosting and signing follow SignPath approval. See [SignPath setup](docs/SIGNPATH_SETUP.md) for details. Do not disable Windows security protections for development candidates.

## Uninstallation

1. Disable automatic uploads and Windows startup, then select **Beenden** (Exit) from the application's notification-area menu.
2. For the portable version, remove the extracted application folder. Once a ClickOnce installer is available, remove the installed application through Windows **Settings → Apps → Installed apps**.
3. Optionally remove `%LOCALAPPDATA%/ForeverBarUploader` only if you no longer need its local queued data (including unsubmitted observations), settings and receipts.

Removing local uploader data does not delete observations already imported into the website or uninstall the ForeverBar addon.

## License

This repository is licensed under the [MIT License](LICENSE). It covers the uploader's own source code and assets, not the separate ForeverBar addon or website repositories. Trademarks and third-party runtimes remain subject to their respective owners' rights and license terms.

## Code signing policy

See the [Code Signing Policy](CODE_SIGNING.md) and [Privacy Policy](PRIVACY.md). SignPath Foundation integration is being prepared. No approval or signed release is claimed until actually available.
