# Licensing and third-party compliance

**Last reviewed:** 24 December 2026 (Hex Voice Assistant 0.40.0 license change; 0.41.0 local-speech third-party update).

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
| What about Hex? | Versions up to 0.40 interoperated with the user's separately installed Hex app. **0.41+ uses its own bundled local speech engine and does not use, bundle or require Hex**; Hex is not a third-party component of 0.41. The project is **not affiliated** with Hex. See [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). |
| What changed in 0.41? | Speech moved from the separate Hex app to the app's own bundled local engine: Whisper.net 1.9.6 + Whisper.net.Runtime 1.9.6 (whisper.cpp/ggml), OpenAI Whisper `tiny.en-q5_1` and `base.en-q5_1` model weights, and NAudio 2.2.1. All are MIT and compatible with License 2.0.0. |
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
| **Whisper.net 1.9.6** and **Whisper.net.Runtime 1.9.6** (win-x64 `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll`) | **Yes** — in the EXE | MIT — Copyright (c) 2024 sandrohanea | .NET bindings and CPU native runtime for whisper.cpp. Pulls in MIT transitive packages (`Microsoft.Extensions.AI.Abstractions`, `Microsoft.Bcl.AsyncInterfaces`, `System.Memory`, `System.Text.Json`, etc.). See [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). |
| **whisper.cpp / ggml** (compiled into the Whisper.net runtime DLLs) | **Yes** — native libraries inside the runtime | MIT — Copyright (c) 2023–2026 The ggml authors | Upstream inference engine and tensor library; no separate download. |
| **OpenAI Whisper model weights** — `ggml-tiny.en-q5_1.bin` and `ggml-base.en-q5_1.bin` (ggml conversions from ggerganov/whisper.cpp) | **Yes** — embedded in the EXE; since 0.57 loaded in memory (no `%LOCALAPPDATA%\HexVoiceAssistant\speech-models` copy; legacy copies are cleaned) | MIT — Copyright (c) 2022 OpenAI | ~32 MB + ~60 MB (~92 MB total); verified by size and SHA-256 after extraction. Source URLs and hashes in the notices. |
| **NAudio 2.2.1** (meta-package) and its `NAudio.Core`, `NAudio.WinMM`, `NAudio.Wasapi`, `NAudio.WinForms`, `NAudio.Midi`, `NAudio.Asio` 2.2.1 packages | **Yes** — in the EXE | MIT — Copyright 2020 Mark Heath (`license.txt`); © Mark Heath 2023 in the sub-packages | Microphone capture for local speech. |
| **Hex** (separate app; <https://github.com/anomalyco/hex>) | **No** — not used by 0.41+ | MIT — Copyright (c) 2026 Christopher Langton | Historical only: versions ≤0.40 invoked the user's separately installed Hex CLI and loopback API. 0.41+ neither bundles nor calls Hex; no Hex binaries, source, models or assets are in the repo, EXE, MSIX or release assets. |
| **.NET 8 runtime** (incl. Windows Forms) | **Yes** — self-contained single-file EXE | MIT — Copyright (c) .NET Foundation and Contributors | Bundled by `dotnet publish --self-contained true`. Also see Microsoft's `THIRD-PARTY-NOTICES.TXT` for components inside the runtime. |
| **Windows SDK projections** (`Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57; `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll`) | **Yes** — in the publish output / single-file EXE | Microsoft Windows SDK license — © Microsoft Corporation | Pulled in by the `net8.0-windows10.0.19041.0` target for the Store APIs. Not MIT. See <https://aka.ms/WinSDKLicenseURL>. |
| **Test-only NuGet packages** (`Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`) | **No** | MIT / Apache-2.0 | Referenced only by the test project; not shipped. |

The application project references `Whisper.net` 1.9.6, `Whisper.net.Runtime` 1.9.6 and `NAudio` 2.2.1 plus their transitive dependencies. No other third-party NuGet packages are redistributed. All bundled third-party speech components and model weights are MIT; their notices are reproduced in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

## Local speech and License 2.0.0 compatibility (0.41.0)

0.41.0 ships its own local speech stack instead of calling the separate Hex app:

- **Whisper.net 1.9.6** — MIT .NET bindings — and **Whisper.net.Runtime 1.9.6** — MIT CPU runtime carrying the whisper.cpp/ggml native libraries.
- **OpenAI Whisper model weights** `tiny.en-q5_1` and `base.en-q5_1`, converted to ggml by ggerganov/whisper.cpp — MIT, Copyright (c) 2022 OpenAI. Bundled in the EXE and loaded in memory since 0.57 (legacy `%LOCALAPPDATA%\HexVoiceAssistant\speech-models` copies are cleaned on first use).
- **NAudio 2.2.1** (and its NAudio.* sub-packages) — MIT — for microphone capture.

All of these are permissively licensed MIT components. They can be redistributed in the source-available, commercially usable Hex Voice Assistant License 2.0.0 binary provided their copyright and licence notices are kept. The MIT text and attribution are reproduced in THIRD_PARTY_NOTICES.md. The project's own LICENSE (including its noncompete and Pro terms) is not changed by these components; third-party code remains under its own MIT terms. No GPL/AGPL or other copyleft component is bundled, and there is no Hex dependency in 0.41.

## Hex, names and trademarks

- Versions up to 0.40 interoperated with the separate Hex app. **0.41+ uses its own bundled local speech engine and does not use, bundle or require Hex.** Hex is not a third-party component of 0.41.
- **Hex Voice Assistant is not affiliated with, endorsed by or sponsored by Hex or its owner.** The product name includes "Hex" and is retained for now (a brand rename is a separate pending decision); it is not a claim of compatibility with or endorsement by Hex. Hex's name, logo and other marks remain the property of their owner and are not licensed by Hex's MIT license.
- The app's icon is its own microphone mark, added in `fe6d107`; visually it is not Hex's hexagon logo. No licence/attribution for the icon is recorded in the repo, so the owner should confirm it is original (or replace it) and have the **"Hex Voice Assistant"** name and branding checked by a trademark professional. No clearance is claimed.
- Some older README/UI text calls the app icon the "Hex logo"; it is this app's icon, not Hex's logo. Avoid using Hex's actual logo or wordmark as this project's brand.

## GitHub repository metadata

As checked on 24 December 2026, `https://api.github.com/repos/Revolx/HexVoiceAssistant` reports `license: {key: "other", name: "Other", spdx_id: "NOASSERTION"}`. That is expected for this custom PolyForm Shield-based source-available license (GitHub does not recognise it as an OSI license) and should stay "Other" — do not switch the repository to an MIT/open-source label. GitHub's license display comes from what it detects in `LICENSE`; a custom title/first lines will not be auto-classified as a standard license.

## Review checklist (not legal advice)

- [ ] Lawyer review of the Hex Voice Assistant License 2.0.0, the Additional Terms and the Pro / Store Terms (enforceability; competition/consumer law; whether the Pro restrictions sit correctly alongside the Shield License).
- [ ] Trademark review for "Hex Voice Assistant" and "Hex Voice Assistant Pro" and confirmation that no Hex logo is used.
- [ ] Confirm the app icon is original or licensed; if not, replace it and regenerate the `.ico` and Store tiles.
- [ ] Confirm the Windows SDK projection redistribution is covered by the current SDK license and that .NET / Microsoft notices are adequate for the exact published builds.
- [ ] Confirm the bundled local-speech notices match the published build: Whisper.net 1.9.6, Whisper.net.Runtime 1.9.6 + ggml/whisper native DLLs, OpenAI Whisper `tiny.en-q5_1` / `base.en-q5_1` model weights, NAudio 2.2.1 and transitive MIT packages. All are MIT and compatible with License 2.0.0; keep their copyright/licence text with distributions.
- [ ] Microsoft Store policy review; enter the LICENSE URL in the Store listing's "Additional license terms" and link THIRD_PARTY_NOTICES.md where allowed.
- [ ] After any text change: bump the license version, recompute/confirm the fingerprint and acceptance tests, and update this page and THIRD_PARTY_NOTICES.md.

## Files

- [LICENSE](../LICENSE) — binding terms (Parts A, B and C).
- [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md) — local-speech (Whisper.net, whisper.cpp/ggml, OpenAI Whisper models, NAudio) and other third-party notices, .NET / Windows SDK notices, icon provenance, verification evidence.
- [README.md](../README.md#license) — short license and affiliation summary for visitors.
- [docs/STORE.md](STORE.md) — Store build, Pro add-on and listing notes.
- [docs/RELEASES.md](RELEASES.md) — release process, including LICENSE and THIRD_PARTY_NOTICES.md release assets.
