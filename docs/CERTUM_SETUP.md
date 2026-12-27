# Certum Cloud Code Signing / SimplySign

**Status:** Certum onboarding and the first real signature are pending. The SignPath Foundation application was declined; it is no longer the active signing workflow. This repository does not claim that a Certum certificate has been issued.

## One-time setup

1. Obtain the eligible Certum Open Source Code Signing in the Cloud product from the [Certum shop](https://shop.certum.eu/). Complete Certum's identity/project validation and activate the certificate in SimplySign. Confirm the certificate's subject with Certum before distribution.
2. Install SimplySign Desktop on your Windows signing PC, PowerShell 7, Git, GitHub CLI, Python 3.11+, .NET 10 SDK, .NET 8 runtime for the manifest tool, and Windows SDK tools (Visual Studio .NET desktop development and ClickOnce components). Sign in to SimplySign Desktop using your own MFA. The repository does not store or automate authentication or export the private key.
3. Open PowerShell 7 on the signing PC and check the certificate:

   ~~~powershell
   Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
       Select-Object Subject, Issuer, Thumbprint, NotAfter, HasPrivateKey
   gh auth login
   ~~~

   Select the issued Certum certificate. The thumbprint is a public identifier, not a credential. Do not use a self-signed, expired or test certificate.
4. In GitHub **Settings → Environments → clickonce-signing**, restrict deployments to main and require maintainer review where supported. Set variable CLICKONCE_CERT_THUMBPRINT to that 40-digit certificate thumbprint. Leave CLICKONCE_CERTUM_ENABLED unset (or false) until local signing and isolated installation/update testing succeed. Then set it to true. Use clickonce-production for existing STRATO configuration as described in [CLICKONCE.md](CLICKONCE.md). Configure environment protections before activation. Previous SignPath secrets/variables are no longer used and can be removed after checking that no other workflow depends on them.
5. The local signer uses Windows SDK SignTool and Microsoft's .NET Mage (pinned 10.0.0), accessing the certificate through the Windows certificate store. It signs setup.exe and only the three first-party PE files, refreshes the application manifest hashes, signs the application manifest, refreshes the deployment manifest's identity/hash and signs the deployment manifest last. Certum's timestamp server is configured. Local verification and GitHub verification must both succeed. Real SimplySign provider compatibility, timestamps and ClickOnce trust/updates require testing with the issued certificate; a self-signed CI test alone does not establish that.

## Each release

1. Merge the reviewed changes to main, update the local clone, run **Release-Entwurf vorbereiten (ClickOnce)** in GitHub Actions on main, and copy the successful run ID from the workflow run URL.
2. In an authenticated SimplySign Desktop session, from the latest clean main checkout:

   ~~~powershell
   git pull --ff-only
   ./scripts/prepare_certum_release.ps1 -RunId 123456789 -CertificateThumbprint YOUR_40_HEX_THUMBPRINT
   ~~~

   This downloads and signs the exact CI build, checks it, and creates a local ZIP. It does not publish or deploy. For first-time acceptance testing, use the separate build/sign scripts with a stable isolated HTTPS URL; do not activate the production directory just to test.
3. After successful acceptance tests, environment configuration and explicit enablement, repeat the command with -Submit. This signs and creates a temporary unpublished staging draft with the ZIP, then dispatches **Signierten Certum-Release vorbereiten**. Approve the signing/production environments when ready. The workflow re-checks main, the original CI build, the hash of the staged ZIP, all payloads and signatures, and then deploys to STRATO. It prepares the final Setup-only draft and removes the temporary staging draft. Do not manually publish the staging draft. If a run fails, inspect the logs; the staging draft remains available unless the final draft succeeded. You can manually re-run the workflow with the original build and staging IDs; do not overwrite a live version. If a staging draft already exists, inspect it rather than replacing it.
4. Review the final draft and its bilingual notes. Test the installer and publish it manually. Clients receive new versions once the production manifest is active; publishing the draft is not the switch for ClickOnce updates.

## Grenzen / limitations

SimplySign Desktop requires an authenticated Windows session. This workflow deliberately does not attempt unattended OTP generation, cloud key export, or handling SimplySign credentials on hosted runners. GitHub automates the build, signed-artifact verification, hosting and release-draft creation. Only the authenticated signing step is carried out on the owner's Windows PC. Do not bypass SmartScreen, publisher verification, or certificate/MFA protections. A valid certificate does not guarantee immediate Microsoft SmartScreen reputation. If Certum renews/changes the certificate, validate ClickOnce upgrade compatibility before updating the approved thumbprint.
