# Code signing policy

**Status: Certum Open Source Code Signing in the Cloud is being prepared. No Certum certificate or signed production release is claimed yet.**

## Intended signing provider

[Certum](https://www.certum.eu/) via SimplySign Desktop. The SignPath Foundation application was declined. The signing private key remains under Certum's cloud key management; the maintainer authenticates on a Windows PC. No signing key, password or MFA secret is stored in the repository or GitHub Actions. Releases that have actually passed certificate/signature verification will identify Certum in the release notes.

## Project roles

- Author, repository maintainer, build/signing review and release approval: [Dave Volkmann](https://github.com/Dave-Volkmann).
- The maintainer verifies the source build and personally authenticates to authorize signing.
- Protect main and use restricted release environments and MFA. PRs and forks must never receive signing or production credentials.

## Source and artifacts

- Source: `https://github.com/Dave-Volkmann/ForeverBar-Uploader`.
- Build candidates are compiled and tested on GitHub-hosted Windows runners, then uploaded as immutable GitHub Actions artifacts. Release signing is restricted to successful manually requested builds from current, reviewed main. The signed artifact must match the exact unsigned build except for signatures and related manifest identities/hashes.
- First-party PE files must share the product name `ForeverBar Uploader` and the product version declared in `Directory.Build.props`. The build verifies those metadata fields.
- Downloaded unsigned candidates are for development and review only. Public releases must state their signing status clearly; do not ask users to disable Windows security protections.
- Release notes and download pages must link to this policy and the [privacy notice](PRIVACY.md).

See [Certum setup](docs/CERTUM_SETUP.md) for the maintained release signing process.

## Privacy and installation

See [Privacy / Datenschutz](PRIVACY.md). Automatic uploads require explicit user consent, are disabled by default, and may be disabled at any time. Windows startup is optional and its registry modification is reversible. The application discloses the destination, local queue and addon-confirmation file before upload activation. See the [uninstallation instructions](README.md#uninstallation) for application and local data removal.

## Security / reporting

Report a security issue privately to the maintainer using the repository's [Security page](https://github.com/Dave-Volkmann/ForeverBar-Uploader/security), if private vulnerability reporting is enabled, or via the contact information on [Azeroth Forever](https://azeroth-forever.net/). Do not post personal AFD exports, local account paths or signing credentials in public issues.
