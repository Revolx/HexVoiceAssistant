# Licensing and third-party compliance

**Last reviewed:** 24 December 2026 (Hex Voice Assistant 0.40.0 license change).

> **This page is a plain-language summary, not legal advice.** The binding terms are in [LICENSE](../LICENSE); if this summary differs from LICENSE, LICENSE controls. The copyright holder should have a qualified lawyer review the license, the Pro / Store terms, the trademark position, and the third-party notices before relying on them or publishing the Store listing.

The project moved from the **Hex Voice Assistant Noncommercial License 1.0.0** to the **Hex Voice Assistant License 2.0.0** so that the free app can be used commercially and a paid **Hex Voice Assistant Pro** Microsoft Store add-on can be sold. The old license forbade commercial use and paid distribution; version 2.0.0 replaces it in full.

## At a glance

| Question | Answer |
| --- | --- |
| What license applies? | **Hex Voice Assistant License 2.0.0**, based on and incorporating the [PolyForm Shield License 1.0.0](https://polyformproject.org/licenses/shield/1.0.0), plus project-specific Additional Terms and Pro / Store Terms. |
| Is it open source? | **No.** It is source-available and is **not** an OSI-approved open-source license. |
| Is commercial use allowed? | **Yes.** Individuals and companies may use, copy, modify and distribute the software for any permitted purpose, including commercial purposes. |
| What is prohibited? | **Competing use.** You may not use the software to provide a product that competes with the software or with a product the licensor or its affiliates provides using it (paid *or* free). Reselling/re-distributing in competition, and circumventing Pro entitlement, are also prohibited. |
| Are forks allowed? | **Yes, for non-competing purposes**, provided you comply with the license, keep the Required Notice, and do not present a fork as the official app. |
| Can the copyright holder sell Pro? | **Yes.** Revolx (the copyright holder) may sell Pro, Store packages and other products/services; the Noncompete section limits users, not the copyright holder. |
| What about Hex? | Hex is an independent third-party app (MIT, Copyright (c) 2026 Christopher Langton); it is **not bundled** and this project is **not affiliated** with Hex. See [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). |
| What did the version bump do? | New title/version **2.0.0** and a new license fingerprint: existing installs must read and accept the new agreement once on next launch. |

## Project license

- **Name and version:** Hex Voice Assistant License **2.0.0** (`LICENSE` heading). The binding text is Part A (PolyForm Shield License 1.0.0, reproduced), Part B (Hex Voice Assistant Additional Terms), and Part C (Hex Voice Assistant Pro / Store Terms).
- **Scope:** the entire Hex Voice Assistant project — source code, tests, documentation, release assets, and all releases and distributions of the software.
- **Source-available, not open source:** the license is based on PolyForm Shield 1.0.0 but is not the standard PolyForm Shield license and is not OSI-approved. Do not describe the project as "MIT", "open source", or "OSI-approved".
- **Commercial use is permitted** (including by or on behalf of companies and other organizations). Separate written permission is not required for commercial use that complies with the license, including the Noncompete section.
- **Competing use is prohibited.** The PolyForm Shield Noncompete, Competition, New Products, Discontinued Products and Sales of Business sections apply. In particular, you may not build a paid or free voice-command / voice-dictation product, or a substantially similar substitute, from the software.
- **Forks:** you may change the software and distribute changes and new works for any non-competing purpose, keeping the license terms and Required Notice and not presenting the fork as the official app or an official release.

## Required Notice and redistribution

The license carries this plain-text notice, which must be passed on:

> Required Notice: Copyright (c) 2026 Revolx

Anyone who receives a copy of any part of the software from you must also get a copy of the license terms (or the license URL) and the `Required Notice:` line, per the PolyForm Shield Notices section. Keep [LICENSE](../LICENSE) and [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md) with source and binary distributions.

## Hex Voice Assistant Pro / Store terms (summary)

The full terms are **Part C of [LICENSE](../LICENSE)**. In short:

- **Optional one-time add-on.** Pro is an optional one-time purchase through the Microsoft Store (currently US$9.99 in the US, or the Store's local price). The core app stays free; Pro unlocks the extra features described in the app and Store listing.
- **Entitlement follows the Microsoft Store / Microsoft account.** A purchase is tied to the Microsoft account that bought it and works where that account's Store entitlement is recognised. The Store manages entitlement; **no separate Hex account is created**.
- **Microsoft handles payment, tax and refunds.** Hex Voice Assistant never sees card details or Microsoft account credentials and cannot issue Store refunds. The [Microsoft Standard Application License Terms](https://www.microsoft.com/en-us/servicesagreement#STANDARDAPPLICATIONLICENSETERMS) and other Microsoft Store terms may also apply to Store acquisitions.
- **Do not circumvent entitlement.** Do not disable, spoof or bypass the Store entitlement checks, or obtain/use Pro without a valid entitlement.
- **Pro is for the buyer's permitted use.** The entitlement is personal to the buying Microsoft account and may not be sold, shared, transferred or resold. Do not resell or redistribute a modified version made to circumvent entitlement or to offer Pro access; non-competing source forks remain allowed under the Shield License and must not present themselves as the official app or Pro add-on.
- **No guarantee of future features.** Pro is provided as it exists at purchase; no promise is made that future features, updates, versions or platforms will be included. Non-waivable statutory rights are unaffected.

For the Store listing, the owner should use the **"Additional license terms"** field to point at the published license, e.g. `https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE`, and link THIRD_PARTY_NOTICES.md where the listing allows. The same LICENSE and THIRD_PARTY_NOTICES.md are staged into the Store MSIX (alongside the EXE) and published as GitHub release assets.

## Acceptance and re-acceptance

The app embeds `LICENSE` and derives its version and SHA-256 fingerprint at runtime (`App/LicenseText.cs`). Acceptance is stored as `AcceptedLicenseVersion`, `AcceptedLicenseFingerprint` and `LicenseAcceptedAtUtc` in `%LOCALAPPDATA%\HexVoiceAssistant\app-settings.json`.

- Version **2.0.0** has a new fingerprint (`901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc`). The old 1.0.0 fingerprint (`4d7b323e…`) is no longer accepted.
- On the first launch after updating, an existing install sees the License 2.0.0 agreement once. **Decline and exit** closes the app without installing or starting it; **Agree and continue** saves the new version, fingerprint and timestamp.
- No migration or silent acceptance is performed: existing acceptance of the old noncommercial license must not count as acceptance of the new commercial terms.
- When `LICENSE` changes, update `LicenseTextTests`/`EmbeddedAssetTests`, every `tests/ui/harnesses/*` `AcceptedLicenseFingerprint` fixture (and `AcceptedLicenseVersion`), and the docs that quote the version or fingerprint.

## Third-party components

Details, license texts and evidence are in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

| Component | Bundled? | License / terms | Notes |
| --- | --- | --- | --- |
| **Hex** (separate app; <https://github.com/anomalyco/hex>) | **No** | MIT — Copyright (c) 2026 Christopher Langton | Optional prerequisite. The app invokes the user's installed Hex CLI (`%APPDATA%\hex\bin\hex.com` or PATH) and Hex's loopback API on `127.0.0.1`. No Hex binaries, source, models or assets are in the repo, EXE, MSIX or release assets. |
| **.NET 8 runtime** (incl. Windows Forms) | **Yes** — self-contained single-file EXE | MIT — Copyright (c) .NET Foundation and Contributors | Bundled by `dotnet publish --self-contained true`. Also see Microsoft's `THIRD-PARTY-NOTICES.TXT` for components inside the runtime. |
| **Windows SDK projections** (`Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57; `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll`) | **Yes** — in the publish output / single-file EXE | Microsoft Windows SDK license — © Microsoft Corporation | Pulled in by the `net8.0-windows10.0.19041.0` target for the Store APIs. Not MIT. See <https://aka.ms/WinSDKLicenseURL>. |
| **Test-only NuGet packages** (`Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`) | **No** | MIT / Apache-2.0 | Referenced only by the test project; not shipped. |

The application project has **no `PackageReference`** entries; no other third-party NuGet packages are redistributed.

## Hex, names and trademarks

- Hex is an independent third-party app. **Hex Voice Assistant is not affiliated with, endorsed by or sponsored by Hex or its owner.** It uses the name "Hex" nominatively to say that it works with Hex.
- Hex's MIT license covers copyright (and patent) rights in Hex; it does **not** license Hex's name, logo or other trademarks. Those remain the property of their owner.
- The app's icon is its own microphone mark, added in `fe6d107`; visually it is not Hex's hexagon logo. No licence/attribution for the icon is recorded in the repo, so the owner should confirm it is original (or replace it) and have the **"Hex Voice Assistant"** name and branding checked by a trademark professional. No clearance is claimed.
- Some older README/UI text calls the app icon the "Hex logo"; it is this app's icon, not Hex's logo. Avoid using Hex's actual logo or wordmark as this project's brand.

## GitHub repository metadata

As checked on 24 December 2026, `https://api.github.com/repos/Revolx/HexVoiceAssistant` reports `license: {key: "other", name: "Other", spdx_id: "NOASSERTION"}`. That is expected for this custom PolyForm Shield-based source-available license (GitHub does not recognise it as an OSI license) and should stay "Other" — do not switch the repository to an MIT/open-source label. GitHub's license display comes from what it detects in `LICENSE`; a custom title/first lines will not be auto-classified as a standard license.

## Review checklist (not legal advice)

- [ ] Lawyer review of the Hex Voice Assistant License 2.0.0, the Additional Terms and the Pro / Store Terms (enforceability; competition/consumer law; whether the Pro restrictions sit correctly alongside the Shield License).
- [ ] Trademark review for "Hex Voice Assistant" and "Hex Voice Assistant Pro" and confirmation that no Hex logo is used.
- [ ] Confirm the app icon is original or licensed; if not, replace it and regenerate the `.ico` and Store tiles.
- [ ] Confirm the Windows SDK projection redistribution is covered by the current SDK license and that .NET / Microsoft notices are adequate for the exact published builds.
- [ ] Microsoft Store policy review; enter the LICENSE URL in the Store listing's "Additional license terms" and link THIRD_PARTY_NOTICES.md where allowed.
- [ ] After any text change: bump the license version, recompute/confirm the fingerprint and acceptance tests, and update this page and THIRD_PARTY_NOTICES.md.

## Files

- [LICENSE](../LICENSE) — binding terms (Parts A, B and C).
- [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md) — Hex MIT text and copyright, .NET / Windows SDK notices, icon provenance, verification evidence.
- [README.md](../README.md#license) — short license and affiliation summary for visitors.
- [docs/STORE.md](STORE.md) — Store build, Pro add-on and listing notes.
- [docs/RELEASES.md](RELEASES.md) — release process, including LICENSE and THIRD_PARTY_NOTICES.md release assets.
