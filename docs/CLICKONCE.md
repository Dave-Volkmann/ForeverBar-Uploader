# ClickOnce deployment / ClickOnce-Bereitstellung

## Status

The Windows x64 ClickOnce profile is prepared for Visual Studio and full Visual Studio MSBuild. **This is an unsigned development candidate**, not a released installer. The default HTTPS URL is deliberately reserved and nonfunctional: `https://example.invalid/foreverbar-uploader/`. No production files or signing requests are published by the build. The current portable ZIP remains independent.

## Build locally

Install Visual Studio with the .NET desktop development workload, ClickOnce publishing support, .NET 10 SDK and Python 3 (3.10+ for the verification script). From the repository root in PowerShell:

```powershell
./scripts/build_clickonce.ps1
```

Alternatively open the solution in Visual Studio, right-click the application project, select Publish and use the ClickOnce profile. The script additionally verifies the resulting deployment directory. Use a new empty directory for each build. GitHub Actions runs **ClickOnce-Installer prüfen** on Windows and retains the verified unsigned directory as an Actions artifact, separate from the existing portable release workflow.

The profile prepares setup.exe, the deployment manifest, and the complete Application Files tree. The .NET 10 Desktop Runtime x64 is a prerequisite. Updates are checked before application startup, offered to the user rather than required. The four-part manifest version derives from Directory.Build.props (for example 1.2.0.0). The publisher and product identities remain stable. Installed Windows startup uses the ClickOnce Start menu link (currently opens the normal window); portable startup still uses --tray. The user's existing local configuration, consent, queue and import history remain at the same path.

## Production deployment after SignPath approval

1. Confirm a permanent HTTPS directory on Azeroth Forever; proposed location (not configured): `https://azeroth-forever.net/downloads/foreverbar-uploader/`. The URL must remain stable for installed clients.
2. Build from the approved release commit with that directory passed as `-InstallUrl`. The update server and installer must use the same URL. Do not distribute placeholder candidates.
3. Configure and validate SignPath's ClickOnce signing pipeline against the actual candidate, including signing first-party binaries before finalizing/signing both manifests. No private PFX is committed or required from users. See [SignPath setup](SIGNPATH_SETUP.md).
4. Verify the signed package and test in Windows. Deploy the complete approved bytes with unchanged relative paths. For static hosting use correct content types: .application = application/x-ms-application, .manifest = application/x-ms-manifest, .deploy = application/octet-stream. Publish new versioned Application Files first, then the signed root deployment manifest last; don't edit signed files. Retain the previous version while validating upgrades.
5. Link setup.exe on the website only when the signed installer and update check have passed real Windows tests. Keep the portable release as an optional alternative.

## Windows acceptance tests (pending signing and hosting)

- Fresh install via setup.exe, verify publisher and signature; ensure the runtime prerequisite works.
- Start from the Start menu and from optional Windows startup; check the upload consent has not been changed and that data queue/history persist.
- Publish a second signed version with a higher deployment version in an isolated HTTPS test directory (use a stable test URL for both versions). Start the older version using its installed shortcut; confirm the update prompt and successful update. Verify offline startup and optional update behavior.
- Disable Windows startup and uninstall through Windows settings. Verify reinstall and local data retention.

ClickOnce update requests are distinct from AFD uploads. See [privacy](../PRIVACY.md). The installer does not update the in-game addon.
