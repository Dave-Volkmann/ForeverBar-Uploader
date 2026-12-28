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

Follow [Certum setup](CERTUM_SETUP.md) for signing. The workflow **Release-Entwurf vorbereiten (ClickOnce)** on `main` only builds/tests the exact unsigned web candidate; it never deploys. After authenticating to SimplySign Desktop, the repository owner signs that artifact locally and submits the signed ZIP to a temporary unpublished staging draft. The second workflow, **Signierten Certum-Release vorbereiten**, validates the approved certificate, signatures, timestamps, manifest hashes and the exact build content. It refuses unauthorized, unsigned, modified or stale builds. Never publish the staging draft.

Create the protected `clickonce-signing` and `clickonce-production` environments as described in [Certum setup](CERTUM_SETUP.md). Restrict them to main and require owner review where supported. The production environment retains these deployment credentials:

**clickonce-production**

| Type | Name | Value |
|---|---|---|
| Secret | STRATO_HOST | STRATO SSH hostname |
| Variable | STRATO_USER | Dedicated authorized SSH login |
| Secret | STRATO_SSH_KEY | Dedicated deployment private key |
| Secret | STRATO_KNOWN_HOSTS | Host key from a trusted source; strict SSH checking |

Configure a dedicated SSH key with the minimum permissions supported by the host. The server target is `/home/www/STRATO-apps/drupal_01/app/clickonce/foreverbar-uploader`, corresponding to the permanent HTTPS install/update URL. The dedicated /clickonce/ path avoids creating a physical /downloads directory that could shadow an existing Drupal route or alias. The workflow never changes the Drupal code or deletes earlier release directories. Confirm the directory, permission boundaries and Apache configuration with the hosting provider. If the host's .htaccess permissions or existing rules prevent correct MIME types or access to .deploy files, correct them in the dedicated static directory before going live. Do not replace Drupal's root .htaccess.

### Production flow

1. Build on main, sign locally, and submit the signed files according to [Certum setup](CERTUM_SETUP.md). No signing private key or MFA token is stored in GitHub.
2. With the production environment approved, deployment checks the existing server version and refuses overwrites/downgrades. It uploads only the new version directory, verifies every referenced payload over HTTPS (MIME and SHA-256), then activates setup.exe and the root deployment manifest last. If final HTTP verification fails, the workflow restores the previous entry files and keeps the new versioned payload for inspection.
3. Only after successful live verification does GitHub create a draft with **ForeverBar-Uploader-Setup.exe** as the sole uploaded release asset and its checksum in English/German notes. The workflow removes the temporary unpublished staging draft, not a published release. GitHub's automatic source archives remain. Clients may see the update as soon as the production manifest is activated, even while the draft is unpublished; approve the production environment only when ready.
4. Confirm the release tag targets the exact built commit, test installation and publish the final draft manually. The website can link directly to `https://azeroth-forever.net/clickonce/foreverbar-uploader/setup.exe` after verification.

Never edit signed manifests or files. If a failure leaves an unused version directory, inspect it; do not overwrite or delete it automatically. If deployment succeeds but draft creation fails, use the same verified signed artifact and commit to create the missing draft after confirming HTTPS checks, or choose a new version. Do not sign and overwrite the same version. Real Certum signing and hosting have not yet been tested.

## Windows acceptance tests (pending signing and hosting)

- Fresh install via setup.exe, verify publisher and signature; ensure the runtime prerequisite works.
- Start from the Start menu and from optional Windows startup; check the upload consent has not been changed and that data queue/history persist.
- Publish a second signed version with a higher deployment version in an isolated HTTPS test directory (use a stable test URL for both versions). Start the older version using its installed shortcut; confirm the update prompt and successful update. Verify offline startup and optional update behavior.
- Disable Windows startup and uninstall through Windows settings. Verify reinstall and local data retention.

ClickOnce update requests are distinct from AFD uploads. See [privacy](../PRIVACY.md). The installer does not update the in-game addon.
