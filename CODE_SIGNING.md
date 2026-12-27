# Code signing policy

**Status: preparing an application to SignPath Foundation. No SignPath signing approval or signed release is claimed yet.**

## Intended signing provider

Requested provider: [SignPath.io](https://signpath.io/) / [SignPath Foundation](https://signpath.org/). After approval only, releases that have actually been signed by the foundation will carry the statement “Free code signing provided by SignPath.io, certificate by SignPath Foundation”. Until then, all build candidates are unsigned.

## Project roles

- Author and repository maintainer: [Dave Volkmann](https://github.com/Dave-Volkmann).
- Review responsibility for contributions and changes to build/signing workflows: repository maintainer.
- Manual release/signing approver: repository owner Dave Volkmann. A SignPath request must not be approved automatically.
- Any additional contributors with access to GitHub or SignPath must use MFA; repository owner must enable and verify MFA before connecting SignPath.

Signing credentials must never be placed in source control or distributed with the application. SignPath manages the signing key in its infrastructure; the repository will not store a release signing private key. The SignPath API credential, if needed, will only be stored in a restricted secret after approval. No pull request or fork may access that credential or initiate a signing request.

## Source and artifacts

- Source: `https://github.com/Dave-Volkmann/ForeverBar-Uploader`.
- Build candidates are compiled and tested on GitHub-hosted Windows runners, then uploaded as immutable GitHub Actions artifacts. Release signing will be restricted to approved builds from protected main/release tags, not locally built or externally supplied binaries.
- First-party PE files must share the product name `ForeverBar Uploader` and the product version declared in `Directory.Build.props`. The build verifies those metadata fields.
- Downloaded unsigned candidates are for development and review only. Public releases must state their signing status clearly; do not ask users to disable Windows security protections.
- Release notes and download pages must link to this policy and the [privacy notice](PRIVACY.md).

This policy is being prepared to follow the [SignPath Foundation conditions](https://signpath.org/terms). The foundation makes the eligibility decision.

## Privacy and installation

See [Privacy / Datenschutz](PRIVACY.md). Automatic uploads require explicit user consent, are disabled by default, and may be disabled at any time. Windows startup is optional and its registry modification is reversible. The application discloses the destination, local queue and addon-confirmation file before upload activation. See the [uninstallation instructions](README.md#uninstallation) for application and local data removal.

## Security / reporting

Report a security issue privately to the maintainer using the repository's [Security page](https://github.com/Dave-Volkmann/ForeverBar-Uploader/security), if private vulnerability reporting is enabled, or via the contact information on [Azeroth Forever](https://azeroth-forever.net/). Do not post personal AFD exports, local account paths or signing credentials in public issues.
