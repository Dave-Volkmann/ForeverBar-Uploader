# ClickOnce deployment / ClickOnce-Bereitstellung

## Status

The Windows x64 ClickOnce profile is prepared for Visual Studio and full Visual Studio MSBuild. **This is an unsigned development candidate**, not a released installer. Local builds default to the reserved address `https://example.invalid/foreverbar-uploader/`. CI and the release workflow build with the intended permanent location `https://azeroth-forever.net/clickonce/foreverbar-uploader/`; unsigned builds never upload anything to that server or create public releases. The current portable ZIP remains a legacy download.

## Build locally

Install Visual Studio with the .NET desktop development workload, ClickOnce publishing support, .NET 10 SDK and Python 3 (3.10+ for the verification script). From the repository root in PowerShell:

```powershell
./scripts/build_clickonce.ps1
```

Alternatively open the solution in Visual Studio, right-click the application project, select Publish and use the ClickOnce profile. The script additionally verifies the resulting deployment directory. Use a new empty directory for each build. GitHub Actions runs **ClickOnce-Installer prüfen** on Windows and retains the clean unsigned deployment directory as an Actions artifact. Unreferenced duplicate executable/DLL files and build outputs are not copied.

The profile prepares setup.exe, the deployment manifest, and the complete Application Files tree. The .NET 10 Desktop Runtime x64 is a prerequisite. Updates are checked before application startup, offered to the user rather than required. The four-part manifest version derives from Directory.Build.props (for example 1.2.0.0). The publisher and product identities remain stable. Installed Windows startup uses the ClickOnce Start menu link (currently opens the normal window); portable startup still uses --tray. The user's existing local configuration, consent, queue and import history remain at the same path.

## Release workflow on GitHub Actions

Run **Release-Entwurf vorbereiten (ClickOnce)** on `main`. Leave `deploy_signed` unchecked to build and verify the clean unsigned preview. This does not sign, change the server or create a release. The internal artifact contains only `setup.exe`, `ForeverBar.Uploader.application` and the manifest-referenced application files in the versioned folder. After configuration and tests, explicitly enable `deploy_signed` for the protected production pipeline.

### One-time configuration after SignPath approval

Create GitHub repository **Settings → Environments** entries `clickonce-signing` and `clickonce-production`. Restrict both to `main`, require owner review where supported, and restrict credentials to the dedicated jobs. Never use secrets from PRs/forks. GitHub secrets are repository/environment scoped; the website repository's STRATO secrets are not automatically available here.

**clickonce-signing**

| Type | Name | Value |
|---|---|---|
| Secret | SIGNPATH_API_TOKEN | API token with submitter access only |
| Variable | SIGNPATH_ORGANIZATION_ID | Approved organization ID |
| Variable | SIGNPATH_PROJECT_SLUG | Approved project |
| Variable | SIGNPATH_SIGNING_POLICY_SLUG | Approved release policy with manual approval |
| Variable | SIGNPATH_ARTIFACT_CONFIGURATION_SLUG | Validated ClickOnce artifact configuration |
| Variable | CLICKONCE_CERT_THUMBPRINT | SHA-1 thumbprint of the approved signing certificate (40 hexadecimal characters) |
| Variable | CLICKONCE_SIGNING_ENABLED | `true` only after successful SignPath onboarding and test signing, policy update and acceptance testing |

Use the official SignPath GitHub integration; submit this run's exact unsigned web artifact. Work with SignPath to configure Authenticode signing of the setup EXE and first-party application files **before** ClickOnce manifest finalization/signing. The approved artifact configuration must preserve relative paths and update manifest hashes. Do not sign third-party binaries with the project's certificate. The exact SignPath configuration and signed output must be validated on the actual service before enabling this gate. The workflow verifies the approved certificate and timestamps on first-party binaries/setup, and both manifest signatures using the installed Windows SDK verifier.

**clickonce-production**

| Type | Name | Value |
|---|---|---|
| Secret | STRATO_HOST | STRATO SSH hostname |
| Variable | STRATO_USER | Dedicated authorized SSH login |
| Secret | STRATO_SSH_KEY | Dedicated deployment private key |
| Secret | STRATO_KNOWN_HOSTS | Host key from a trusted source; strict SSH checking |

Configure a dedicated SSH key with the minimum permissions supported by the host. The server target is `/home/www/STRATO-apps/drupal_01/app/clickonce/foreverbar-uploader`, corresponding to the permanent HTTPS install/update URL. The dedicated /clickonce/ path avoids creating a physical /downloads directory that could shadow an existing Drupal route or alias. The workflow never changes the Drupal code or deletes earlier release directories. Confirm the directory, permission boundaries and Apache configuration with the hosting provider. If the host's .htaccess permissions or existing rules prevent correct MIME types or access to .deploy files, correct them in the dedicated static directory before going live. Do not replace Drupal's root .htaccess.

### Production flow

1. A manual main-only run builds, tests, stages and submits the exact unsigned artifact to SignPath. It waits for the owner's manual approval and verifies the returned signed bytes.
2. With the production environment approved, the deployment checks the existing server version and refuses overwrites/downgrades. It uploads only the new version directory, verifies every referenced payload over HTTPS (MIME and SHA-256), then activates setup.exe and the root deployment manifest last. If the final HTTP verification fails, the workflow restores the previous entry files and keeps the new versioned payload for inspection.
3. Only after successful live verification does GitHub create a draft with **ForeverBar-Uploader-Setup.exe** as the sole uploaded release asset and its checksum in the English/German notes. GitHub's automatic source archives remain. Clients may see the new version as soon as the production manifest is activated, even while the draft is unpublished; approve the production environment only when ready.
4. Confirm the release tag targets the exact built commit, test installation and publish the draft manually. The website can link directly to `https://azeroth-forever.net/clickonce/foreverbar-uploader/setup.exe` after verification.

Never edit signed manifests or files. If a failure leaves an unused version directory, inspect it; do not overwrite or delete it automatically. If deployment succeeds but draft creation fails, use the same verified signed artifact and commit to create the missing draft after confirming HTTPS checks, or choose a new version. Do not sign and overwrite the same version. Both signing and deployment require configuration which is not yet available; the initial production run has not been tested.

## Windows acceptance tests (pending signing and hosting)

- Fresh install via setup.exe, verify publisher and signature; ensure the runtime prerequisite works.
- Start from the Start menu and from optional Windows startup; check the upload consent has not been changed and that data queue/history persist.
- Publish a second signed version with a higher deployment version in an isolated HTTPS test directory (use a stable test URL for both versions). Start the older version using its installed shortcut; confirm the update prompt and successful update. Verify offline startup and optional update behavior.
- Disable Windows startup and uninstall through Windows settings. Verify reinstall and local data retention.

ClickOnce update requests are distinct from AFD uploads. See [privacy](../PRIVACY.md). The installer does not update the in-game addon.
