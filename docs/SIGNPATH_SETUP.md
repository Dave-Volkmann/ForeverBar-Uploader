# SignPath Foundation application and release setup

## Current state

The repository is being prepared for the free OSS signing program. The checked-in MIT license applies to this uploader repository, including its own code/assets; it does not relicense the separate ForeverBar addon, website, third-party trademarks or the .NET runtime. Signing is not active and no signing credentials or certificate are stored here.

The foundation's [conditions](https://signpath.org/terms) require an OSI-approved license, maintained software, a published release in the form intended to be signed, and a documented project. Acceptance and reputation review are not guaranteed.

## Before submitting

1. Merge the preparation changes to main after reviewing them.
2. Verify GitHub MFA, protect release branches/tags, and define the owner as the release approver. Enable private security vulnerability reporting if desired.
3. Test the Windows candidate on a real PC (install/extract, consent off by default, successful uploads, tray/autostart, uninstall) before publishing.
4. Publish a first release on [GitHub Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases), with a description, license, privacy notice, code signing policy and clearly marked signing status. The candidate artifact itself is not a GitHub Release. If publishing an unsigned initial release for eligibility, clearly label it unsigned and do not direct users to bypass Windows security. Record the SHA-256 of the distributed archive and the source commit. If ClickOnce is the intended release form, prepare and publish that form as agreed with SignPath; do not assume the portable release alone establishes ClickOnce eligibility.
5. Apply at [SignPath Foundation](https://signpath.org/apply.html) using the repository URL, release URL and project details. Explain that it is an optional Windows utility for voluntary upload of public game observations, with opt-in, no advertising or telemetry, and local receipt-based cleanup. Link [CODE_SIGNING.md](../CODE_SIGNING.md) and [PRIVACY.md](../PRIVACY.md). Confirm the intended ClickOnce packaging and the foundation's current requirements with the reviewer.

## Automated build and future signature

Run **Release-Entwurf vorbereiten** manually on `main` under GitHub Actions to reuse the verification build and create an unsigned prerelease draft with the exact artifact ZIP, SHA-256 checksum and release notes. The maintainer reviews and publishes the draft manually after real-PC testing. Existing releases/tags are never overwritten. This does not submit a signing request.

The existing GitHub Actions verification workflow now builds a framework-dependent Windows x64 candidate from the exact checkout, verifies the first-party PE metadata and uploads the publish directory as an Actions artifact. It includes the MIT license and privacy/code signing policy. Users need the .NET 10 Desktop Runtime (x64) for this candidate. This is a portable application, not an installer and not yet a signed release.

After acceptance:
- Connect the SignPath GitHub App only to this repository. Configure GitHub.com as the trusted build system; all build jobs leading to the signing request must use GitHub-hosted runners.
- Configure a signing project and artifact configuration. For the portable artifact, the example in `.github/signpath/portable-artifact-configuration.xml` targets only our three first-party PE files and requires the version/product metadata. Set its version parameter to the build version. Review/validate the XML in SignPath against its sample artifact. Do not sign third-party/runtime files with this project identity.
- Use the actual organization, project, signing policy and artifact configuration identifiers provided by SignPath; do not invent them. Add a dedicated approved release-signing workflow/job, scoped to approved main/release tags, with the API token in a restricted GitHub environment secret. Pass the original GitHub Actions artifact ID from the trusted build. Never sign PR, fork or manually supplied external artifacts; require manual approval in SignPath for every release.
- Verify signatures and timestamps on the returned artifact, generate SHA-256 of the final distribution, and publish only the approved signed bytes with immutable release version/source references. Update the policy and download pages to state actual provider once approved.

Relevant documentation: [trusted GitHub builds](https://docs.signpath.io/trusted-build-systems/github), [artifact configuration](https://docs.signpath.io/artifact-configuration/reference), [SignPath Foundation requirements](https://signpath.org/terms).

## ClickOnce and automatic updates

The planned production deployment is ClickOnce. A hosted signing service does not provide a private PFX certificate for Visual Studio; it signs the artifact in the trusted build workflow. The [ClickOnce profile and verification workflow](CLICKONCE.md) now prepare an unsigned candidate with a reserved placeholder URL. Choose the real, stable HTTPS install/update URL on Azeroth Forever before producing a signed release. Build the unsigned ClickOnce directory on a GitHub-hosted Windows runner using full Visual Studio MSBuild with a version-specific publish profile, and include the complete deployment (application/deployment manifests and referenced files). SignPath supports directory-level `clickonce-sign`; work with SignPath to configure Authenticode signing of the first-party binaries **before** final manifest signing and validation of the complete deployment. The exact ClickOnce layout and SignPath definition must be tested with the accepted service configuration. Never modify signed manifests or their hashed payloads afterward.

The production profile will use a stable publisher/application identity, monotonically increasing four-part deployment versions, and update checks before start. Test install, update from an earlier signed version, and uninstall on Windows before publishing it. Store the HTTPS destination and signing service identifiers in configuration only after the owner has selected them. No live update URL, installer publication or signing request is enabled by this preparation.

## Application description (suggested)

ForeverBar Uploader is a free and open-source C#/.NET 10 Windows desktop utility maintained by Dave Volkmann. It complements the separate ForeverBar game addon. The program finds a user-selected World of Warcraft installation, reads only the addon's dedicated export tables and sends opaque AFD observations to the Azeroth Forever community database over HTTPS, only after explicit user opt-in. It displays server-confirmed import statistics, keeps unconfirmed blocks locally, and provides a receipt so the addon can safely clear fully acknowledged unchanged collections on game restart. No advertisements, dedicated analytics or login credentials are collected by the desktop utility. Automatic uploads and Windows startup are optional and can be disabled. The repository builds and tests the project on GitHub-hosted Windows runners, and a release will be manually approved before signing.

Application links: [source](https://github.com/Dave-Volkmann/ForeverBar-Uploader), [releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases), [privacy](../PRIVACY.md), [code signing policy](../CODE_SIGNING.md). Supply the actual published release URL, project adoption/reputation evidence and contact details in the application; do not claim approval or public adoption that cannot be documented.
