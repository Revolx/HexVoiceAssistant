# Third-party notices and compliance

**Last verified:** 24 December 2026

Hex Voice Assistant is licensed under the [Hex Voice Assistant License 2.0.0](LICENSE) — source-available, not an OSI-approved open-source license. This file records the third-party software, names and assets that relate to Hex Voice Assistant, what is and is not bundled, the evidence checked, and the points that still need the owner's review. The plain-language licensing summary is in [docs/LICENSING.md](docs/LICENSING.md).

> **Not legal advice.** This is an engineering compliance record, not legal advice. The copyright holder should have a qualified lawyer review the license, the Pro / Store terms, the trademark position, and these third-party notices before relying on them or publishing the Store listing.

## 1. Hex — MIT License (not bundled)

Hex is an independent third-party voice-dictation application by Christopher Langton (Anomaly). It is a separate prerequisite the user installs and signs in to; it is not part of this project.

| | |
| --- | --- |
| Project | Hex |
| Source | <https://github.com/anomalyco/hex> |
| Official site | <https://anoma.ly/hex> |
| License | MIT |
| Copyright | Copyright (c) 2026 Christopher Langton |
| License file | <https://github.com/anomalyco/hex/blob/main/LICENSE> (the official site links the `dev` branch: <https://github.com/anomalyco/hex/blob/dev/LICENSE>) |
| Verified / retrieved | 24 December 2026 |

### How Hex Voice Assistant uses Hex

- Hex Voice Assistant invokes the **separately installed** Hex CLI: `%APPDATA%\hex\bin\hex.com`, or `hex.com` / `hex.exe` on `PATH` (`src/HexVoiceAssistant/Services/HexCli.cs`).
- Hands-free mode also connects to Hex's **loopback** local API on `127.0.0.1` using the discovery file and token from the user's own Hex installation (`src/HexVoiceAssistant/Services/HexLocalApiClient.cs`).
- Hex Voice Assistant does **not** include, copy, embed, modify, or redistribute Hex's binaries, source code, speech models, or other assets. It only calls the Hex installation the user already has.
- Hex is not a NuGet package dependency and is not referenced by the application project. No Hex files are copied by the publish, CI release, or MSIX packaging steps.

### Verification performed (24 December 2026)

- **License:** the GitHub license API for `anomalyco/hex` reports `MIT` (`https://api.github.com/repos/anomalyco/hex/license`, path `LICENSE`, `spdx_id: MIT`). The license file at `raw.githubusercontent.com/anomalyco/hex/main/LICENSE` (and `master`) begins `MIT License` / `Copyright (c) 2026 Christopher Langton`. The official site <https://anoma.ly/hex> describes Hex as free, open-source local voice dictation.
- **No Hex content in this repository:** a tracked-file scan (373 files at the time of review) found only first-party source, docs, screenshots and the app icon; no `hex.com`, Hex executable, Hex source tree, model, archive, or Hex-branded image asset is tracked. The only tracked binaries are 63 PNG screenshots/icons and one `.ico` application icon.
- **No Hex content in the build or packaging inputs:** `src/HexVoiceAssistant/HexVoiceAssistant.csproj` has no `PackageReference` and embeds only `config/applications.json`, `config/whats-new.json`, `LICENSE`, and `docs/images/icon.png`. `dotnet publish` is self-contained single-file; `packaging/build-store-msix.ps1` stages the published `HexVoiceAssistant.exe`, the icon-derived `packaging/Assets`, `LICENSE`, and now `THIRD_PARTY_NOTICES.md`. CI release assets are the two EXE names, `SHA256SUMS.txt`, `LICENSE`, and `THIRD_PARTY_NOTICES.md` (see `.github/workflows/ci.yml`).
- **Test stand-ins are not Hex code:** `tests/HexCliStub/` and `tests/ui/support/fake-hex/` are small in-repo test stubs that imitate the parts of the Hex CLI interface the app calls. They are not built into the app and are not shipped. `tests/ui/support/marker-target/` is likewise a test helper.

### Hex — MIT license text

```text
MIT License

Copyright (c) 2026 Christopher Langton

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### No affiliation; Hex name and marks

Hex Voice Assistant is **not affiliated with, endorsed by, sponsored by, or associated with** Hex or its owner. The name "Hex Voice Assistant" uses "Hex" nominatively to describe compatibility with the separate Hex app. Hex's *name, logo and other trademarks* are not licensed by the MIT license (MIT covers copyright, not trademark) and remain the property of their owner. No trademark clearance or permission is claimed. **The owner should obtain a trademark review of the "Hex Voice Assistant" name and branding before relying on it.**

## 2. .NET 8 runtime — MIT License (bundled in the self-contained EXE)

The direct-download EXE and the Store MSIX are published as a **self-contained, single-file** win-x64 app (`dotnet publish ... --self-contained true -p:PublishSingleFile=true`). The .NET runtime and Windows Forms runtime are therefore bundled inside `HexVoiceAssistant.exe`; the user does not install .NET separately. The publish was built with the .NET 8 runtime pack available at publish time (8.0.34 on the machine used for this review; CI uses whatever 8.0.x runtime pack its .NET 8 SDK selects).

| | |
| --- | --- |
| Component | .NET 8 runtime (`Microsoft.NETCore.App`, `Microsoft.WindowsDesktop.App.WindowsForms` runtime packs) and the .NET SDK's Microsoft assemblies |
| Copyright | Copyright (c) .NET Foundation and Contributors |
| License | MIT |
| License text | <https://github.com/dotnet/runtime/blob/main/LICENSE.TXT> |
| Third-party notices for the runtime | <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT> |

### .NET — MIT license text

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The .NET runtime includes third-party components under their own licenses; Microsoft's `THIRD-PARTY-NOTICES.TXT` is the authoritative list. Keep this file (and, for binary redistributions, Microsoft's third-party notices) with the EXE, and re-check the notice list for the runtime version actually published. The .NET name and logo are trademarks of the .NET Foundation / Microsoft; this project does not claim sponsorship.

## 3. Windows SDK projections — Microsoft license (bundled in the self-contained EXE)

Targeting `net8.0-windows10.0.19041.0` brings in the Windows SDK projection assemblies used for the Microsoft Store add-on APIs (`Windows.Services.Store.StoreContext`):

| | |
| --- | --- |
| Package | `Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57 (downloaded by the .NET SDK; no explicit `PackageReference`) |
| Assemblies | `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll`, included in the publish output and embedded in the single-file EXE |
| Author / copyright | Microsoft — © Microsoft Corporation. All rights reserved. |
| License | Microsoft Windows SDK license: <https://aka.ms/WinSDKLicenseURL> (redirects to `sdk_license.rtf` on download.microsoft.com). The NuGet package sets `requireLicenseAcceptance` and links this license. |
| Package / project | <https://aka.ms/WinSDKProjectURL> · <https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref> |

These projections are **not** MIT-licensed third-party open-source code; they are Microsoft Windows SDK materials distributed under Microsoft's SDK license. The owner should confirm that this redistribution is covered by the current Windows SDK license (and whether any additional Microsoft notice must accompany the EXE). The WinRT.Runtime / CsWinRT project is at <https://github.com/microsoft/CsWinRT>.

## 4. Test-only dependencies — not shipped

These NuGet packages are referenced only by `tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj`. They are not referenced by the app project and are not part of the EXE, the MSIX, or the release assets.

| Package | Version | License | Copyright / link |
| --- | --- | --- | --- |
| `Microsoft.NET.Test.Sdk` | 18.13.0 | MIT | © Microsoft Corporation — <https://licenses.nuget.org/MIT> |
| `xunit` | 2.9.3 | Apache-2.0 | Copyright (C) .NET Foundation — <https://licenses.nuget.org/Apache-2.0> |
| `xunit.runner.visualstudio` | 4.0.2 | Apache-2.0 | Copyright (C) .NET Foundation — <https://licenses.nuget.org/Apache-2.0> |

The application project (`src/HexVoiceAssistant/HexVoiceAssistant.csproj`) has **no** `PackageReference` entries; apart from the .NET runtime and Windows SDK projections above, no third-party NuGet packages are redistributed. Other in-repo test projects (`tests/HexCliStub`, `tests/ui/support/fake-hex`, `tests/ui/support/marker-target`) are first-party and not shipped.

## 5. App icon, brand assets and screenshots

- `docs/images/icon.png` (also embedded in the EXE), `src/HexVoiceAssistant/HexVoiceAssistant.ico`, and the Store tiles generated from the PNG by `packaging/make-assets.py` are the **app's own icon**: a white microphone on a blue gradient with an orange dot. It was added in commit `fe6d107` ("Release 0.7.0 hardening, icon, and live config reload", 18 December 2026) together with the initial `LICENSE`; the repository records no third-party attribution or license for it.
- Hex's published mark is visually different: nested hexagon outlines on a dark square (`https://anoma.ly/hex/favicon.svg`, checked 24 December 2026). **No evidence was found that the app icon copies the Hex logo.** However, the repository contains no design-provenance record, so the owner must confirm the icon is original or appropriately licensed. If that cannot be confirmed, replace the icon and regenerate `HexVoiceAssistant.ico` and `packaging/Assets` before release.
- Some README/UI strings call the microphone mark the "Hex logo". It is the Hex Voice Assistant app icon, not the Hex project's logo; consider rewording those references and avoiding any use of Hex's actual logo or wordmark as this project's brand. A trademark review is still recommended (see §1).
- `docs/images/*.png`, `store/screenshots/*.png` and `store/listing-assets/` are screenshots/tiles of this app. Some show third-party app names or icons from the test machine (for example app icons in command lists). Those are nominative references to the apps shown; they are not redistributed app icons in the product. Review the Store screenshots if the owner wants to be strict about third-party marks.

## 6. Distribution checklist

- [x] `LICENSE` (Hex Voice Assistant License 2.0.0) is tracked, embedded in the EXE, staged into the MSIX, and published as a GitHub release asset.
- [x] `THIRD_PARTY_NOTICES.md` (this file) is tracked, staged into the MSIX, and published as a GitHub release asset; it is also listed in `SHA256SUMS.txt`.
- [ ] Owner/lawyer review of: the License 2.0.0 and Pro / Store terms; the trademark position for "Hex Voice Assistant"; the app-icon provenance; the Windows SDK / .NET notice obligations for the exact published builds; and Microsoft Store policy (including any "Additional license terms" field).
- [ ] For Store submissions, point the Store listing's additional-license-terms field at <https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE> (or an equivalent public URL for the same text) and link this file where the Store allows.
