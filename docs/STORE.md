# Microsoft Store build (MSIX)

This folder and guide prepare **Hex Voice Assistant** for the Microsoft Store. The normal direct-download build (GitHub Releases, custom installer/updater) is unchanged. A Store build runs from an **MSIX package**, is signed by Microsoft after certification, and therefore appears as a trusted publisher with **no SmartScreen “Windows protected your PC” prompt**.

> **What is done vs. what only you can do:** the app has a Store-aware packaged mode, a manifest/assets, a reproducible MSIX build script, a local dev package, Store listing copy and a certification brief. Creating the free Microsoft Store developer account (ID + selfie verification), reserving the app name, accepting the Store agreements and pressing **Submit** must be done by you in Partner Center. The account is free for Individual developers; no business is required.

> **Status — 24 December 2026 (12:51 NZDT): v0.38.0 still In certification.** The account is verified, the name **Hex Voice Assistant** reserved, the Store identity saved in `packaging/store-identity.json`, the signed Store MSIX built (`packaging/out/HexVoiceAssistant-0.38.0-x64.msix`, SHA-256 `c2a22adbd84389a58d4b2f4539767f2d2ad476a51e72cf27e5cc8bc6bafab6b8`), and all 0.38 submission sections complete. **Submission 1 remains In certification** (Product ID `9P78DSH18B13`, Package Family Name `Revolx.HexVoiceAssistant_qxc3jn0q7r664`; Partner Center shows Certification active and publishing status 3, auto-publish on pass). See `store/submission-status.json` for the record. The setup/update instructions below remain the reference for changes and future submissions.
>
> **Pro add-on status — 24 December 2026 (12:51 NZDT):** durable add-on `HexVoiceAssistantPro` (Store ID `9MTRVT81M9J5`, USD 9.99, worldwide, public) is created. Submission 1 (`1152921505702817002`) is **Not submitted**. Properties, Pricing and availability, Age ratings and the English (United States) Store listing are all **Complete**. Submission is blocked by two Partner Center validation messages: the parent app must be published first, and the account needs updated tax and payout information. The account owner must create payment/tax profiles and assign them to the enrollment — **nothing has been entered by the developer**; see the add-on section below.
>
## Hex Voice Assistant Pro add-on (0.39.0; 0.40.0 free-tier limits)

0.39 adds the freemium Pro tier; **0.40 clarifies the free-vs-Pro limits**. Free keeps core voice commands, the Basic System view and System specs, up to 50 applications in Commands, the 2 most recent history entries, and 2 Detailed System previews; Pro unlocks unlimited applications, full history, unlimited Detailed System views, Voice Routines, System alerts and command profiles/backup. **No separate Hex account is created** — Pro follows the Microsoft Store account. The app checks entitlement through the Microsoft Store in-app purchase API (`Windows.Services.Store.StoreContext`). The GitHub/direct build cannot buy Pro (it shows the Pro page and explains the Store edition).

- **Add-on name / Product ID:** `HexVoiceAssistantPro` (durable, one-time purchase, lifetime Forever; content type Electronic software download).
- **Store ID:** `9MTRVT81M9J5`. **Price:** USD 9.99 base tier, all worldwide markets, public, can be displayed on the parent product listing.
- **Add-on submission:** Submission 1 in Partner Center, submission ID `1152921505702817002`. All sections are **Complete**: Properties (Durable), Pricing and availability (9.99 USD, available to customers), Age ratings, Store listings (English — United States; product name **Hex Voice Assistant Pro** and description saved) and Submission options (Publish as soon as possible — Recommended). The add-on is **Not submitted**; Partner Center blocks submission with: “You can't submit this add-on until its parent app has been published.” and “You need to update your tax and payout information before you can charge money.”
  1. **The parent app must be published first.** v0.38.0 is still **In certification** (checked 12:51 NZDT); after it is certified and published, the add-on can be submitted. No action is needed from you while it is in review except to wait; you can also see the status in Partner Center → Hex Voice Assistant → Application overview.
  2. **Payout and tax information must be completed on the Partner Center account.** This is the account owner’s job (bank/payout method and tax details — sensitive financial information; do not share it with the developer tools). In Partner Center open **Settings (cog) → Account settings** (https://partner.microsoft.com/dashboard/v2/account-settings/account-overview) → **Payout and tax → Payout and tax profiles** (https://partner.microsoft.com/en-us/dashboard/payee/profiles/partner/manage). On 24 December 12:51 NZDT that page said: “You currently have 1 enrollment(s) that require payment and/or tax profile assignments. Select payout and tax profile assignment to complete the actions.” and “You currently don't have any payment profiles”. Create the payment and tax profiles, then use **Payout and tax profile assignment** (https://partner.microsoft.com/en-us/dashboard/payee/profiles/partner/assign) to apply them to the enrollment. Then come back to the add-on submission: both red messages should clear after the parent app is published.
- After the parent app is live: complete payout/tax, submit the Pro add-on and wait for its certification, then upload the latest **0.40.0 Store MSIX** as a new app submission (the first Store package to include both the Pro page/Store IAP and the 0.40 free-tier limits). Add-on and app must both be live for purchases to work. The 0.39.0 package was never uploaded; **do not upload 0.39 instead of 0.40**, because the 0.39 Store description still said the System dashboard was fully free. **0.40 add-on description (update the draft listing):** “Unlock Voice Routines, System alerts, profiles, unlimited apps, full history and Detailed System view with a one-time Pro upgrade. Core voice commands stay free.” (161 chars). Also update the parent listing’s **Go Pro** paragraph: free includes Basic System + 2 Detailed previews, 2 history entries and 50 applications; Pro removes those limits and adds routines, alerts, profiles/backup and unlimited apps/history/Detailed. The 0.40 licence is **Hex Voice Assistant License 2.0.0** — add its GitHub URL as Additional licence terms if the listing offers the field; the Microsoft Store Standard Application License Terms may also apply.
- **Local 0.40.0 Store package (built 24 December 2026, not uploaded):** `packaging/out/HexVoiceAssistant-0.40.0-x64.msix`, 67,588,142 bytes, SHA-256 `b0c4a1c36b07f26b70cbf6ca90ea173f9acf752929a5bfe0962bf00951a4f027`, identity `Revolx.HexVoiceAssistant` / publisher `CN=6EA80044-7D43-4125-BA51-4233086641BF`, version `0.40.0.0`, signed with the local development certificate `8E57DE1CD4A180083E3DC78CEBD4E7C7105CABEB` (Store re-signs on certification). Build/test status and remaining 0.38/add-on blockers are covered above. The earlier 0.39.0 local MSIX was never uploaded and is superseded. **Licence:** the 0.40 package embeds License 2.0.0 and ships THIRD_PARTY_NOTICES.md; the add-on/listing should link the licence and update the add-on description (above).
- **Local 0.39.0 Store package (built 24 December 2026, not uploaded):** `packaging/out/HexVoiceAssistant-0.39.0-x64.msix`, 67,381,349 bytes, SHA-256 `0316e2f77f98b5964bcd03ebbc93b27a5d276b299d846a58e9b8eec6394b2e03`, identity `Revolx.HexVoiceAssistant` / publisher `CN=6EA80044-7D43-4125-BA51-4233086641BF`, version `0.39.0.0`, signed with the local development certificate `8E57DE1CD4A180083E3DC78CEBD4E7C7105CABEB` (Store re-signs on certification). It must be uploaded as a **new app submission after 0.38.0 is published**; do not replace the in-certification 0.38 package. The manifest/identity is unchanged from 0.38.
- **Testing:** `HEXVOICE_E2E_PRO=1` forces the Pro UI/harness state; `HEXVOICE_E2E_PRO=0` forces free. The automated harness never calls the real Store purchase dialog. A real purchase should be tested on a Store-installed package once the add-on is published (buy, restart, verify Pro is unlocked; uninstall/reinstall same account; check purchase cancellation and offline licence check). The Store purchase dialog itself cannot be exercised from an unpackaged build.
- **Refunds / payment:** handled by Microsoft Store. The app never sees card details; it only reads the add-on licence (`GetAppLicenseAsync`) and calls `RequestPurchaseAsync`. The Pro / Store Terms are **Part C of the [LICENSE](../LICENSE)**: entitlement follows the Microsoft Store / Microsoft account that bought it, no separate Hex account is created, Microsoft handles payment, tax and refunds, and you must not circumvent entitlement. See [Licensing & compliance](LICENSING.md).
- **Code / version:** the app now targets `net8.0-windows10.0.19041.0` so it can use the Store WinRT APIs; package manifest is unchanged (full trust, x64, min Windows 10 2004).

### License, notices and Store listing fields (0.40.0)

- The project is licensed under the **Hex Voice Assistant License 2.0.0** — source-available, based on PolyForm Shield 1.0.0, with commercial use allowed and competing use prohibited — plus the **Pro / Store Terms** in Part C. See [LICENSE](../LICENSE) and [Licensing & compliance](LICENSING.md).
- **Store listing → Additional license terms:** enter the public license URL, `https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE`, so buyers can read the terms that apply to the Store acquisition. The Store listing also applies Microsoft's [Standard Application License Terms](https://www.microsoft.com/en-us/servicesagreement#STANDARDAPPLICATIONLICENSETERMS).
- **Notices in the MSIX:** `packaging/build-store-msix.ps1` stages `LICENSE` and `THIRD_PARTY_NOTICES.md` next to `HexVoiceAssistant.exe`. Do not ship a Store package without both files.
- **Hex is not bundled and there is no affiliation:** the Store listing and its "What's new" copy must not imply that Hex is included in the purchase or that the app is endorsed by Hex. Hex is a separate third-party app the user installs; see [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).
- The first launch of the updated Store package shows the new **License 2.0.0** agreement once (new fingerprint). The 0.39.0 listing text in `store/listing.md` is updated separately for 0.40.0.

## 1. Why Store instead of buying a certificate

- Microsoft Store-distributed MSIX packages are **re-signed by Microsoft** and never get SmartScreen download warnings ([Microsoft: SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)).
- A local development certificate is fine for installing/testing and for the Store upload; the Store replaces it with Microsoft’s signature ([Store readiness checklist](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)).
- **No business needed:** Microsoft Store has Individual developer accounts for hobbyist/non-commercial/personal projects. Onboarding currently has **no registration fee** for Individual or Company ([Open a developer account](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account)). Since 0.40.0 the app's source-available Hex Voice Assistant License 2.0.0 allows commercial use, so the Individual account is not restricted by the old noncommercial license; the optional Pro add-on is sold as a one-time Store purchase (see [Licensing & compliance](LICENSING.md)).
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
