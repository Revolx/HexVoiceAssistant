# Code signing and Windows SmartScreen

This page explains why Windows may show **“Windows protected your PC”** / **“Unknown publisher”** for Hex Voice Assistant, what to do right now, and how to enable Authenticode signing for future releases.

Related: [Releases](RELEASES.md) · [Troubleshooting](TROUBLESHOOTING.md) · [README](../README.md).

## Current status

As of **v0.38.0**, the direct-download GitHub EXEs are **not code-signed**; Authenticode signing is not configured for them. That is why SmartScreen shows **Publisher: Unknown publisher** for manually downloaded EXEs, including the versioned `HexVoiceAssistant-0.38.0.exe` copy. This is expected for a new unsigned executable; it does not mean the file is malicious, but it also is not proof that it is safe. Always verify the SHA-256 against `SHA256SUMS.txt` from the official [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases).

**Microsoft Store MSIX build (0.38.0):** the repo now includes a Store package route in `packaging/` with a [Store build guide](STORE.md). Microsoft Store-distributed MSIX packages are re-signed by Microsoft after certification and **never get SmartScreen download warnings**. A free Individual Store developer account needs no business and no registration fee; it is the only free route that removes the warning for the public (it covers Store installs only — the GitHub EXE remains unsigned). The Store build is Store-aware: no GitHub self-updater, no custom installer/uninstaller; Start with Windows works via a packaged startup task since 0.58.0 (the direct build keeps its Startup-folder shortcut). See [STORE.md](STORE.md) for the account/Build/Submit steps and the identity fields you must fill in.

The release workflow also supports optional Authenticode signing for the direct EXE. Once a trusted code-signing certificate (or Azure Artifact Signing / Trusted Signing account) is configured as repository secrets, the same workflow signs the EXE before generating `SHA256SUMS.txt`. Until then, releases remain unsigned, and SmartScreen may warn. Workflow support does not mean signing is enabled.

## If you are seeing SmartScreen right now

1. Confirm the file came from the official [Releases page](https://github.com/Revolx/HexVoiceAssistant/releases) and check its SHA-256:

   ```powershell
   Get-FileHash .\HexVoiceAssistant-0.38.0.exe -Algorithm SHA256
   ```

   Compare it with `SHA256SUMS.txt` on the release. `HexVoiceAssistant.exe` and `HexVoiceAssistant-0.38.0.exe` are identical copies, so both names share the same hash. For **v0.12.0** the value was:

   ```text
   HexVoiceAssistant.exe  204efba95c155cc85ad4c9505f95e2a2d4be231f442876bb8cda15898bac2f1e
   ```

   The v0.38.0 hash is in `SHA256SUMS.txt`; compare it with any hash shown in the release notes.

   A browser duplicate such as `HexVoiceAssistant (1).exe` is the same build if its hash matches; the file name does not matter.
2. If it matches, choose **More info → Run anyway** in SmartScreen. If you downloaded it from somewhere else or the hash does not match, delete it and download again from the official release.

   **Avoid the prompt for routine updates:** use **Updates → Check for updates** in the installed app. The app downloads the canonical `HexVoiceAssistant.exe` itself, verifies its SHA-256 and embedded version, and applies it through the update helper; there is no browser download or SmartScreen prompt for the update, and the installed EXE's file version is updated to the new release.
3. Optional: after checking the hash, you can remove the Mark of the Web from that one file so Windows stops treating it as an internet download:

   ```powershell
   Unblock-File .\HexVoiceAssistant.exe
   ```

   Only do this for a file whose SHA-256 you have verified. Do not disable SmartScreen or Defender globally.

Run the installer from the EXE (or `--portable`). The installed app and updates are not affected by SmartScreen because they are copies of the file you already ran; newly downloaded updates are SHA-256 verified by the app before they run. The installed copy always keeps the name `HexVoiceAssistant.exe` (so shortcuts, updates, and uninstall keep working); its Windows file properties show ProductName **Hex Voice Assistant** and the current FileVersion (for example 0.38.0.0), matching the release tag.

## Why the warning appears

Windows attaches a **Mark of the Web** (Zone.Identifier) to files downloaded by browsers, and SmartScreen checks the file against Microsoft’s reputation service:

- **No Authenticode signature** → Publisher is **Unknown publisher**; SmartScreen warns unless the file has built enough reputation.
- **New version/hash** → even a previously downloaded app can warn again; each release is a new file hash.
- **OV certificate** → publisher is shown, but SmartScreen may still warn for a new certificate until the app builds reputation.
- **OV/EV certificate or Microsoft Artifact Signing / Trusted Signing** → the verified publisher name is shown, but a new certificate/binary can still warn until SmartScreen reputation accumulates (Microsoft, current docs). **EV no longer bypasses SmartScreen** — do not pay an EV premium solely for this. Artifact Signing is Microsoft’s recommended non-Store signing service, but it also builds reputation over time rather than granting instant trust.
- **Microsoft Store (MSIX)** → apps installed from the Store are signed by Microsoft and never show SmartScreen download warnings.
- Zip archives do not help: Windows propagates the Mark of the Web to extracted files.

## The real fix: Authenticode code signing

To remove the warning for everyone, either distribute through the **Microsoft Store** (free; Microsoft signs the MSIX after review — the recommended route, see [STORE.md](STORE.md)) or sign releases with a trusted code-signing certificate and build SmartScreen reputation. This repository cannot obtain a certificate or a Store account on its own; those require the publisher’s identity verification.

Options for the direct-download EXE (Microsoft’s current 2026 guidance):

| Option | SmartScreen behavior | CI fit | Notes |
| --- | --- | --- | --- |
| **Microsoft Store (MSIX)** | **No warning** (Store-signed; covers Store installs only) | Store submission; free | Free Individual account; needs MSIX packaging (the repo includes it). Store build hides custom installer/uninstaller; Start with Windows works via a packaged startup task since 0.58.0. Recommended; see [STORE.md](STORE.md). |
| **Azure Artifact Signing** (formerly Trusted Signing) | Shows verified publisher; warning may persist until reputation builds | Excellent — OIDC, no PFX on disk | Paid from US$9.99/month; identity validation. Public Trust organisations in NZ eligible; individual validation currently US/Canada only. Supported by the workflow. |
| **EV code-signing certificate** | Shows verified publisher; **no longer bypasses SmartScreen** | Good if PFX/cloud HSM | Higher cost; not justified solely for SmartScreen. Workflow supports a PFX (exportable cert or HSM-backed PFX); for token-only certs use the CA’s signing tool. |
| **OV code-signing certificate** | Shows verified publisher; warning may persist until reputation builds | Good — PFX works | For individuals/companies; individual-validated certs available from CAs. Warning can persist initially for a new certificate/version. Workflow supports it directly. |
| **SignPath Foundation** (if eligible) | Signed by SignPath Foundation; still builds reputation | Good — GitHub integration | Free OSS code signing requires an OSI-approved open-source licence for all components; Hex Voice Assistant uses a source-available PolyForm Shield-based licence (not OSI-approved open source) and does not currently qualify. |

Do **not** use a self-signed certificate: Windows would still show an untrusted/unknown publisher, it only works on machines that manually trust the certificate, and it would not remove SmartScreen for users. For the Microsoft Store route, a local development certificate may be used only for local installs/testing and the Store upload; Microsoft re-signs the package after certification. Direct EXE distribution still needs a publicly trusted certificate (or Store signing).

## Enabling signing in this repository

The workflow is [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) (job **Build, test and publish**). Configure **one** of the two paths below in GitHub → repository **Settings → Secrets and variables → Actions**. Never commit a certificate or password.

### Option A — PFX certificate (OV/EV or exportable cert)

Add these repository secrets:

| Secret | Value |
| --- | --- |
| `WINDOWS_CERTIFICATE_PFX` | Base64 of the `.pfx`/`.p12` file, e.g. `[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))` |
| `WINDOWS_CERTIFICATE_PASSWORD` | The PFX password |

When `WINDOWS_CERTIFICATE_PFX` is non-empty, the build job:

1. decodes the PFX to a temp file on the Windows runner;
2. signs `dist/HexVoiceAssistant.exe` with `signtool sign /fd SHA256 /td SHA256 /tr http://timestamp.digicert.com /f <pfx> /p <password> /d "Hex Voice Assistant"`;
3. verifies with `Get-AuthenticodeSignature` that the status is `Valid` and fails the build otherwise;
4. deletes the temp PFX;
5. generates `SHA256SUMS.txt` **after signing**, so the checksum and GitHub asset digest cover the signed binary.

Use a dedicated certificate for this project and keep the password in a password manager; rotate it if exposed. The certificate must be valid for code signing and its issuer must be trusted by Windows.

### Option B — Azure Artifact Signing (Trusted Signing)

Prepare an Azure Artifact Signing account, identity validation, and a certificate profile (see Microsoft’s Artifact Signing documentation). Create an Entra app registration and federated credential for this GitHub repository, then add these secrets:

| Secret | Value |
| --- | --- |
| `AZURE_CLIENT_ID` | App registration (client) ID |
| `AZURE_TENANT_ID` | Entra tenant ID |
| `AZURE_SUBSCRIPTION_ID` | Azure subscription ID |
| `AZURE_SIGNING_ENDPOINT` | Endpoint from the Artifact Signing account, e.g. `https://eus.codesigning.azure.net/` |
| `AZURE_SIGNING_ACCOUNT` | Artifact Signing account name |
| `AZURE_SIGNING_CERTIFICATE_PROFILE` | Certificate profile name |

When `AZURE_CLIENT_ID` is set and `WINDOWS_CERTIFICATE_PFX` is empty, the build job logs in with OIDC (`azure/login`) and signs `dist/HexVoiceAssistant.exe` using `azure/artifact-signing-action` with SHA-256 file digest and the Microsoft RFC 3161 timestamp (`http://timestamp.acs.microsoft.com`), then verifies the signature in the same way. The App Registration needs the **Artifact Signing Certificate Profile Signer** role on the signing account.

If both paths are configured, the PFX path wins and the Azure steps are skipped. Configure only one.

### What happens on a release

For a `v*` tag:

1. Build, test, publish to `dist/HexVoiceAssistant.exe`.
2. Sign (PFX or Azure) if configured; verify signature. If signing is configured but fails or is not `Valid`, the run fails and no release is published.
3. Stage `LICENSE`, `THIRD_PARTY_NOTICES.md` and a versioned copy `dist/HexVoiceAssistant-<version>.exe` from the final EXE (identical bytes).
4. Generate `SHA256SUMS.txt` listing both EXE names with the same hash plus `THIRD_PARTY_NOTICES.md`; upload artifacts.
5. The release job re-verifies checksums and the signature state, then creates/updates the GitHub Release with `HexVoiceAssistant.exe`, `HexVoiceAssistant-<version>.exe`, `SHA256SUMS.txt`, `LICENSE`, and `THIRD_PARTY_NOTICES.md`.

If no signing secrets are configured, the steps are skipped and the workflow reports a notice that the release is unsigned. Pull-request builds from forks cannot read repository secrets and stay unsigned; that is expected.

## Verifying a signed release

```powershell
Get-AuthenticodeSignature .\HexVoiceAssistant.exe | Format-List Status, StatusMessage, SignerCertificate
```

`Status` should be `Valid` and the signer subject should show **Revolx** (or the legal publisher name on the certificate). You can also verify the SHA-256 against `SHA256SUMS.txt`. If the release is still unsigned, `Status` will be `NotSigned`.

To verify on a machine without opening PowerShell: right-click the EXE → **Properties → Digital Signatures**, or use `signtool verify /pa /v HexVoiceAssistant.exe`. If the file is unsigned (as v0.38.0 is), **Digital Signatures** will be absent and the hash check is the available integrity check.

## Signing an already-published release asset (manual, only if you have a certificate)

If a certificate is configured after a release was published, the existing unsigned asset can be signed and replaced manually; its hash changes, so update `SHA256SUMS.txt` and release notes at the same time:

```powershell
# 1. Download the release EXE and SHA256SUMS.txt, verify the current hash first.
# 2. Sign the EXE with your certificate (PFX or your CA/HSM tool).
signtool sign /fd SHA256 /td SHA256 /tr http://timestamp.digicert.com /f cert.pfx /p "<password>" /d "Hex Voice Assistant" HexVoiceAssistant.exe
# 3. Verify it is Valid.
Get-AuthenticodeSignature .\HexVoiceAssistant.exe | Format-List Status, SignerCertificate
# 4. Regenerate SHA256SUMS.txt from the signed EXE, then replace both release assets:
gh release upload v0.38.0 HexVoiceAssistant.exe SHA256SUMS.txt --clobber
```

Prefer signing through the workflow on the next tagged release so the build is reproducible and checksums are generated automatically after signing.

## Security notes

- Never commit a PFX, password, or signing secret; keep them in GitHub Actions secrets (or Azure OIDC, which avoids storing a long-lived signing key in GitHub).
- Use timestamping (`/tr` + `/td` for PFX; RFC 3161 for Azure) so signatures remain valid after the certificate expires.
- Signing proves the publisher and file integrity; it does not make the app sandboxed or guarantee that a future version is safe. The license, source, and SHA-256 checks still matter.
- If a signing secret is exposed: revoke/rotate the certificate, remove the secret, and publish a new signed release. Users who already downloaded the old file are not automatically protected.
