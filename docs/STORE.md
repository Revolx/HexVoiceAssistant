# Microsoft Store build (MSIX)

This folder and guide prepare **Hex Voice Assistant** for the Microsoft Store. The normal direct-download build (GitHub Releases, custom installer/updater) is unchanged. A Store build runs from an **MSIX package**, is signed by Microsoft after certification, and therefore appears as a trusted publisher with **no SmartScreen “Windows protected your PC” prompt**.

> **What is done vs. what only you can do:** the app has a Store-aware packaged mode, a manifest/assets, a reproducible MSIX build script, a local dev package, Store listing copy and a certification brief. Creating the free Microsoft Store developer account (ID + selfie verification), reserving the app name, accepting the Store agreements and pressing **Submit** must be done by you in Partner Center. The account is free for Individual developers; no business is required.

> **Status — 24 December 2026 (08:34 NZDT): submitted for certification.** The account was verified, the name **Hex Voice Assistant** reserved, the Store identity saved in `packaging/store-identity.json`, the signed Store MSIX built (`packaging/out/HexVoiceAssistant-0.38.0-x64.msix`, SHA-256 `c2a22adbd84389a58d4b2f4539767f2d2ad476a51e72cf27e5cc8bc6bafab6b8`), pricing/properties/age ratings/Store listing/packages completed, `runFullTrust` justification supplied and testing notes saved. **Submission 1 is In certification** (Product ID `9P78DSH18B13`, Package Family Name `Revolx.HexVoiceAssistant_qxc3jn0q7r664`); publishing is automatic when certification passes. See `store/submission-status.json` for the record. The setup/update instructions below remain the reference for changes and future submissions.
>
## 1. Why Store instead of buying a certificate

- Microsoft Store-distributed MSIX packages are **re-signed by Microsoft** and never get SmartScreen download warnings ([Microsoft: SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)).
- A local development certificate is fine for installing/testing and for the Store upload; the Store replaces it with Microsoft’s signature ([Store readiness checklist](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)).
- **No business needed:** Microsoft Store has Individual developer accounts for hobbyist/non-commercial/personal projects. Onboarding currently has **no registration fee** for Individual or Company ([Open a developer account](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account)). Hex’s noncommercial licence fits the Individual use.
- Only **MSIX/AppX** submissions get Store signing. An unpackaged MSI/EXE uploaded to the Store is **not** re-signed — it would still need your own paid certificate. That is why this build is MSIX.
- **Store signing only covers the Store-installed app.** The GitHub `HexVoiceAssistant.exe` remains unsigned until/unless separately signed with a paid certificate (for example Azure Artifact Signing; individual validation is currently US/Canada only, organisations in NZ are eligible at $9.99/month).

## 2. One-time Partner Center setup (do this first)

1. Go to **https://storedeveloper.microsoft.com**, sign in with a **personal Microsoft account**, choose **Individual developer**, verify your identity (government ID + selfie), and complete the profile. Country/region cannot be changed later. There is no registration fee.
2. In **Partner Center → Apps and games**, choose **New product → MSIX or PWA app**, reserve the name **Hex Voice Assistant** (or another available name you prefer).
3. Open the product’s **Product identity** page and copy the three values:
   - **Package/Identity/Name** (an identity name such as `Revolx.HexVoiceAssistant` — it must match the manifest exactly);
   - **Package/Identity/Publisher** (starts with `CN=`; copy the whole value);
   - **Package/Properties/PublisherDisplayName** (what appears as publisher — can be your name or “Revolx” if you use it as a registered/DBA name; use exactly what Partner Center shows).
4. Copy `packaging/store-identity.example.json` to `packaging/store-identity.json` (git-ignored) and fill it in:

```json
{
  "identityName": "<Package/Identity/Name from Partner Center>",
  "publisher": "<Package/Identity/Publisher from Partner Center>",
  "publisherDisplayName": "<PublisherDisplayName from Partner Center>",
  "displayName": "Hex Voice Assistant",
  "shortName": "Hex Voice Assistant",
  "description": "Voice commands and a live System dashboard for Windows."
}
```

The script refuses to build a Store-identity package while any field still contains `REPLACE` or the file is missing. Do **not** commit `store-identity.json`; the package will not install or pass Store validation if the manifest identity/publisher differs from the reserved product identity.

## 3. Build the MSIX

Requirements: Windows 10/11, .NET 8 SDK, Windows 10/11 SDK (`makeappx.exe`, `signtool.exe`), Windows PowerShell 5.1 (for `New-SelfSignedCertificate`). Use:

```powershell
# local-only test package with the dev identity (never submit this one)
powershell -ExecutionPolicy Bypass -File packaging\build-store-msix.ps1 -Dev

# Store-identity package after store-identity.json is filled in
powershell -ExecutionPolicy Bypass -File packaging\build-store-msix.ps1
```

The script:

1. reads `<Version>` from `src/HexVoiceAssistant/HexVoiceAssistant.csproj` and makes the required 4-part MSIX version (currently `0.38.0.0`);
2. runs the same self-contained `win-x64` single-file publish as the GitHub release;
3. builds `AppxManifest.xml` from `packaging/AppxManifest.template.xml` with the identity, version and assets;
4. packs `packaging/out/HexVoiceAssistant-0.38.0-x64.msix` with the Windows SDK `makeappx`;
5. signs it with a **local self-signed development certificate** whose Subject equals the manifest Publisher (the key/certificate is created in `Cert:\CurrentUser\My`; PFX is written only to the git-ignored `packaging/.work/`);
6. optionally prints the SHA-256 and identity values.

`-Dev` uses `Revolx.HexVoiceAssistantDev` / `CN=RevolxDev` and writes `...-x64-dev.msix`; **never submit a `-Dev` package**. Other switches: `-SkipPublish`, `-SkipTimestamp`, `-NoSign`, `-OutDir`, `-IdentityFile`.

### Local testing without admin

- With Windows **Developer Mode** on (Settings → System → For developers), build and run:

```powershell
powershell -ExecutionPolicy Bypass -File packaging\build-store-msix.ps1 -Dev -RegisterLoose
```

  This registers the loose layout in `packaging/.work/stage` (developer mode permits it without trusting a certificate). Launch **Hex Voice Assistant** from Start, or activate `shell:AppsFolder\<PackageFullName>!App`. Re-run the build to refresh the registered layout.
- Alternatively, an admin can trust the dev `.cer` in **LocalMachine\TrustedPeople** (or Root) and install the signed `.msix` with `Add-AppxPackage` (`-InstallTest` tries that path). On a normal non-admin developer machine with Developer Mode, `-RegisterLoose` is the simplest.
- `Get-AppxPackage Revolx.HexVoiceAssistantDev` shows the package family name / install location; remove it with `Get-AppxPackage Revolx.HexVoiceAssistantDev | Remove-AppxPackage`.
- A Store-identity dev-signed package can be installed the same way on a test machine after trusting its dev certificate; on end-user machines the **Store re-signs** it, so no certificate trust is needed.

## 4. What the packaged (Store) build does differently

The same EXE detects package identity through `GetCurrentPackageFullName` (`App/StoreMode.cs`). In a packaged launch:

- **No custom installer / install-location dialog / shortcuts registry entries.** The Store owns installation, Start Menu entry and uninstall. First-run licence consent still appears (stored in app settings).
- **Updates are managed by the Microsoft Store.** Startup GitHub update checks are skipped; the Updates page says so, its button becomes **Check Store updates** and opens the Store’s downloads/updates page (`ms-windows-store://downloadsandupdates`); no GitHub download, hash verification or EXE replacement happens in the packaged app. The tray item uses the same Store path. What’s new / version card still works.
- **Start with Windows is hidden in the Store build** (not implemented as a packaged startup task yet) and replaced with a muted note. The direct build keeps the feature.
- **The custom Uninstall button is hidden** in the Store build; Settings → Advanced points to Windows Settings → Apps → Installed apps or the Microsoft Store. The direct build keeps its uninstaller.
- **Data:** in a local packaged test (loose layout, Developer Mode) settings, command mappings and logs went to the same `%LOCALAPPDATA%\HexVoiceAssistant` folder as the direct edition and were shared with it. A Store install should behave the same (Windows may virtualise writes in some configurations — verify on your test machine). Only one edition can run at a time when they share that data root. The Store uninstaller does not run Hex’s custom uninstaller, so this folder may remain after uninstall and can be removed manually. Everything is local-only; see `docs/PRIVACY.md`.
- **Voice, System dashboard, specs/drivers, screenshots, themes** work the same. Requirements (`Hex` CLI installed and signed in; optional Hex 3.9+ local API + GGUF model for Hands-free) are unchanged and are not bundled.
- **No telemetry.** Store build makes no GitHub update requests. It calls the local Hex API on localhost when the assistant runs; web search and opened links are user-requested.
- The harness seam `HEXVOICE_E2E_STORE_MODE=1` simulates packaged mode in the unpackaged test EXE (`tests/ui/harnesses/store_mode_run.ps1`); normal builds never set it.

## 5. Submit to the Store

1. Partner Center → your app → **Start a new submission**.
2. **Packages:** upload the signed Store-identity `.msix` (`packaging/out/HexVoiceAssistant-0.38.0-x64.msix`). Do not upload the `-dev` package. The Store validates it against your reserved identity, then re-signs after certification.
3. **Store listing:** use `store/listing.md` (short/long description, features, keywords, support/privacy links, website `https://revolx.xyz`). Upload screenshots from `store/screenshots/` and the 300×300 app icon from `store/listing-assets/`.
4. **Properties:** category **Productivity** (or Utilities & tools), Windows 10/11 x64, free; **Age rating** questionnaire (no objectionable content).
5. **Notes for certification:** paste/adapt the certification brief in `store/listing.md`. It explains why full trust is required (global hotkeys, window/app automation, local System readings, screenshots), that Hex is an external dependency not bundled, and that in-app GitHub updates are disabled in the Store build.
6. **Pricing & availability:** free, all markets; **Publish** / Submit. Certification typically takes up to three business days; the listing goes live shortly after approval.
7. **Updates:** bump `<Version>` in the csproj (e.g. 0.38.1 → MSIX `0.38.1.0`), rerun the script with the same `store-identity.json`, upload a new submission. Version must be higher than the installed package. The Store signs and updates the app. Direct GitHub releases remain separate.

### Store listing assets

- `store/screenshots/` — five 1920×1080 PNG screenshots generated by `store/make-listing-assets.py` from the current docs/test screenshots (System Detailed, System Basic, Home, Settings, Voice controls; re-run after UI changes).
- `store/listing-assets/` — 300×300 Store listing logo generated from `docs/images/icon.png`.
- `store/listing.md` — copy-ready listing + certification notes.

## 6. Limitations and things to check before submitting

- **Start with Windows** is not available in the Store build yet (hidden note); use the direct build if you need it today. A packaged startup task can be added later via a manifest `windows.startupTask` extension + WinRT `StartupTask` API.
- **Custom uninstaller** is hidden in Store build (Store handles uninstall); user data in the package local cache is managed by Windows.
- **Direct GitHub build** still has the unsigned SmartScreen prompt; Store installs are signed by Microsoft.
- **Identity fields are Store-account-specific.** Until you fill `packaging/store-identity.json`, a Store-identity package cannot be produced; `-Dev` output is not for submission.
- **First Store certification** may ask about full-trust capabilities, controlling other apps, screenshots and the Hex external dependency. Be ready to explain; the app is a voice automation tool, not a background service or adware. The certification brief is in `store/listing.md`.
- **Store policy / updates:** the Store build does not install GitHub updates; Store updates are handled by Microsoft Store. The direct build remains on GitHub.
- **Signing cert:** the local dev certificate is generated in `Cert:\CurrentUser\My`; don’t export/share it as a production certificate. It is fine only for local testing and the Store upload (Store re-signs).
- **Test on a clean Windows 10 2004+ / Windows 11 x64 machine** (or VM) after Store installation when you can: MSIX data path, first-run licence, tray, global hotkeys, System page and Hex integration. Local dev-layout registration does not exercise Microsoft’s re-signing.
- **No admin:** the app installs per-user; global hotkeys and UI automation work from a full-trust packaged app; Store review will still inspect behaviour.

## 7. Quick checklist

- [ ] Free Individual Store developer account verified (ID + selfie).
- [ ] App name reserved; Product identity values copied into `packaging/store-identity.json`.
- [ ] `powershell -ExecutionPolicy Bypass -File packaging\build-store-msix.ps1` succeeds; un-suffixed `.msix` exists; SHA-256 recorded.
- [ ] Install/tested the package on Developer Mode (`-RegisterLoose`) or a test machine; Updates page says Store; Check Store updates opens Store; no custom installer/uninstaller/Start-with-Windows; voice + System page work; first-run licence.
- [ ] Store listing, screenshots, 300×300 logo, privacy/support/website links, age rating, certification notes submitted.
- [ ] Submit; after certification verify the Store-installed app has no SmartScreen prompt and shows the publisher name you chose.
