# Third-party notices and compliance

**Last verified:** 24 December 2026

Hex Voice Assistant is licensed under the [Hex Voice Assistant License 2.0.0](LICENSE) — source-available, not an OSI-approved open-source license. This file records the third-party software, names and assets that relate to Hex Voice Assistant, what is and is not bundled, the evidence checked, and the points that still need the owner's review. The plain-language licensing summary is in [docs/LICENSING.md](docs/LICENSING.md).

> **Not legal advice.** This is an engineering compliance record, not legal advice. The copyright holder should have a qualified lawyer review the license, the Pro / Store terms, the trademark position, and these third-party notices before relying on them or publishing the Store listing.

## 1. Bundled local speech components — MIT License

Since **0.41.0**, Hex Voice Assistant recognises speech entirely on the user's PC with its own bundled local engine. It does not use, bundle or require the separate Hex app, the Hex CLI, Hex's local API, a sign-in, a cloud service or a downloaded model. The speech stack is MIT-licensed and bundled in `HexVoiceAssistant.exe`:

| Component | Version / files | Copyright | License and source | Checked |
| --- | --- | --- | --- | --- |
| **Whisper.net** | 1.9.6 — `Whisper.net.dll` (netstandard2.0 build) | Copyright (c) 2024 sandrohanea | MIT — <https://github.com/sandrohanea/whisper.net> (`LICENSE`; NuGet `Whisper.net` 1.9.6, commit `eb7fdccbe5cfd3ad2102f7360aed8621c0ea4902`) | 24 Dec 2026 |
| **Whisper.net.Runtime** | 1.9.6 — win-x64 native DLLs: `whisper.dll` (488,448 B), `ggml-whisper.dll` (60,928 B), `ggml-base-whisper.dll` (697,344 B), `ggml-cpu-whisper.dll` (978,944 B) | Copyright (c) 2024 sandrohanea; native code built from whisper.cpp/ggml | MIT — same project and package; NuGet nuspec licence field `MIT` | 24 Dec 2026 |
| **whisper.cpp / ggml** | Compiled into the Whisper.net.Runtime 1.9.6 native DLLs (no separate files) | Copyright (c) 2023–2026 The ggml authors | MIT — <https://github.com/ggerganov/whisper.cpp/blob/master/LICENSE> and <https://github.com/ggml-org/ggml/blob/master/LICENSE> | 24 Dec 2026 |
| **OpenAI Whisper model weights** | `ggml-tiny.en-q5_1.bin` — 32,166,155 bytes, SHA-256 `c77c5766f1cef09b6b7d47f21b546cbddd4157886b3b5d6d4f709e91e66c7c2b`; `ggml-base.en-q5_1.bin` — 59,721,011 bytes, SHA-256 `4baf70dd0d7c4247ba2b81fafd9c01005ac77c2f9ef064e00dcf195d0e2fdd2f` | Copyright (c) 2022 OpenAI | MIT — <https://github.com/openai/whisper/blob/main/LICENSE>; ggml q5_1 conversions from <https://huggingface.co/ggerganov/whisper.cpp> (model card `license: mit`) | 24 Dec 2026 |
| **NAudio** | 2.2.1 meta-package and `NAudio.Core`, `NAudio.WinMM`, `NAudio.Wasapi`, `NAudio.WinForms`, `NAudio.Midi`, `NAudio.Asio` 2.2.1 | Copyright 2020 Mark Heath (`license.txt`); © Mark Heath 2023 in the sub-packages | MIT — <https://github.com/naudio/NAudio>; NuGet `NAudio` 2.2.1 `license.txt` | 24 Dec 2026 |

**How the local speech stack is bundled**

- `src/HexVoiceAssistant/HexVoiceAssistant.csproj` references `Whisper.net` 1.9.6, `Whisper.net.Runtime` 1.9.6 and `NAudio` 2.2.1. NAudio is the meta-package that pulls in the NAudio.* sub-packages above; Whisper.net pulls in the MIT transitive .NET packages listed in §4. Whisper.net 1.9.6 has no net8 target asset; net8 apps consume its netstandard2.0 build, and the csproj suppresses the transitive `Microsoft.Bcl.AsyncInterfaces` TFM-support warning.
- The CPU runtime is used: **no CUDA, Vulkan, OpenVINO, CoreML or Metal assets are part of the Windows publish**. Whisper.net.Runtime 1.9.6 also ships native assets for Linux, macOS, Android, iOS and WebAssembly and declares `Whisper.net.Runtime.Metal` 1.9.6 for Apple GPU acceleration. The project publishes for **win-x64**, but the runtime targets copy the **win-x64, win-x86 and win-arm64** variants of the four DLLs into the output (`runtimes\win-x64`, `runtimes\win-x86`, `runtimes\win-arm64`); the win-x64 app loads the win-x64 set. In the single-file EXE the native DLLs are bundled and extracted by the .NET host (no extra files sit beside the EXE in `dist`); the models stay embedded in the assembly and are extracted by the app. No Linux/macOS/mobile or Metal payload is published. **No VAD/Silero model or package is bundled.**
- The two OpenAI Whisper model files are **embedded resources** in the EXE (logical names `HexVoiceAssistant.Speech.Models.ggml-tiny.en-q5_1.bin` and `HexVoiceAssistant.Speech.Models.ggml-base.en-q5_1.bin`) and are extracted on first use (the app preflights the model files at Start assistant; the Whisper processor loads on the first transcription) to `%LOCALAPPDATA%\HexVoiceAssistant\speech-models` (tests may redirect the data root with `HEXVOICE_DATA_ROOT`). An extracted file is accepted only when its size and SHA-256 match the expected values above. Both files are MIT-licensed model weights converted to ggml by ggerganov/whisper.cpp. They are not downloaded; there is no model-download UI.
- Inference is **CPU-only** inside the app process. No speech audio, partial or final transcript is sent over the network; there is no cloud or developer speech backend. The application does not use the internet for speech.
- **Runtime prerequisites (as documented by the Whisper.net 1.9.6 CPU runtime):** Windows 11 or Windows Server 2022 (or newer), the Microsoft Visual C++ 2015–2022 x64 Redistributable, and an x86/x64 CPU that supports **AVX, AVX2, FMA and F16C**. The project bundles the default (AVX) runtime, not `Whisper.net.Runtime.NoAvx`; Windows 10 and non-AVX CPUs are not supported for voice in 0.41. The application documents this caveat rather than claiming broad Windows 10 support.
- **Legacy Hex test seam (not a user requirement):** the old Hex integration code is retained only behind test-only environment variables (`HEXVOICE_HEX_PATH` non-empty, or `HEXVOICE_E2E_SPEECH_ENGINE=hex`) so legacy harnesses can still opt in; normal runs default to the local engine and never invoke Hex. `tests/HexCliStub/` and `tests/ui/support/fake-hex/` are first-party test stand-ins, not Hex code, and are not shipped.
- No Hex binary, source, model, asset or NuGet package is included in the 0.41 repo, EXE, MSIX or release assets. Hex is not a third-party component of 0.41 (see the historical note below).

### MIT License text — local speech components

The MIT License text below applies to each local-speech component above under its own copyright line:

- **Whisper.net** and **Whisper.net.Runtime** — Copyright (c) 2024 sandrohanea
- **whisper.cpp / ggml** — Copyright (c) 2023–2026 The ggml authors
- **OpenAI Whisper** code and model weights — Copyright (c) 2022 OpenAI
- **NAudio** — Copyright 2020 Mark Heath (the NAudio 2.2.1 `license.txt` carries the same permission text under `Copyright 2020 Mark Heath` without a title line)

```text
MIT License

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

### Verification performed (24 December 2026)

- **Licence metadata:** the `Whisper.net` 1.9.6 package contains `LICENSE` — `MIT License` / `Copyright (c) 2024 sandrohanea`; the `Whisper.net.Runtime` 1.9.6 nuspec declares `MIT`; the `NAudio` 2.2.1 package `license.txt` is the MIT permission text above under `Copyright 2020 Mark Heath`; the NAudio.* sub-packages declare `MIT` and © Mark Heath 2023. The transitive packages were checked from their NuGet metadata (all MIT; see §4).
- **Model provenance:** both bundled files match the Hugging Face `ggerganov/whisper.cpp` LFS entries by size and SHA-256 (hashes above). The Hugging Face model card declares `license: mit`; OpenAI's Whisper repository is MIT — `Copyright (c) 2022 OpenAI`.
- **Bundled native libraries:** `Whisper.net.Runtime` 1.9.6 contains four native DLLs per Windows RID — `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll` — all from the Whisper.net/whisper.cpp MIT projects. The win-x64 publish verified for this notice carries the `runtimes\win-x64`, `runtimes\win-x86` and `runtimes\win-arm64` sets (12 DLLs; the x64 app uses the x64 set). There are no other speech native libraries and no `Whisper.net.Runtime.Metal` payload in the Windows publish.
- **No Hex dependency:** Hex is not a NuGet package, binary, model or service of 0.41. No Hex files are copied by publish, CI or MSIX packaging. The only Hex-named test stand-ins are first-party stubs under `tests/`.

### Historical note — Hex in versions ≤0.40 (not a component of 0.41)

Versions **up to 0.40.0** interoperated with a separately installed [Hex](https://anoma.ly/hex) app (MIT, Copyright (c) 2026 Christopher Langton): the app invoked the Hex CLI at `%APPDATA%\hex\bin\hex.com` (or `hex.com` / `hex.exe` on `PATH`) and, for Hands-free, Hex's loopback local API on `127.0.0.1`. Hex was never bundled in this repository or in the EXE/MSIX. **Since 0.41.0 the app no longer uses, bundles or requires Hex**; it is not a third-party component of 0.41 and Hex's MIT text is not reproduced here as a current notice. The historical 0.40 and earlier release notes still describe that dependency accurately. Hex Voice Assistant is **not affiliated with, endorsed by, sponsored by, or associated with** Hex or its owner; the product name "Hex Voice Assistant" is retained for now and does not imply a connection to Hex. Hex's name, logo and other trademarks remain the property of their owner; the owner should obtain a trademark review of the app name and branding before relying on it.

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

## 4. Transitive .NET packages from the local speech stack — MIT License

Whisper.net 1.9.6 (netstandard2.0) and its dependencies pull in these additional MIT-licensed Microsoft packages. They were resolved by NuGet for the app (obj/project.assets.json); each declares the MIT licence and (c) Microsoft Corporation. All rights reserved. They are used only as libraries by the speech stack and carry the same MIT terms reproduced in §1, under Microsoft's copyright line. The NAudio.* sub-packages are listed in §1.

| Package | Version |
| --- | --- |
| `Microsoft.Extensions.AI.Abstractions` | 11.1.0 |
| `Microsoft.Bcl.AsyncInterfaces` | 11.0.1 |
| `System.Memory` | 4.6.3 |
| `System.Text.Json` | 10.0.16 |
| `System.Text.Encodings.Web` | 10.0.16 |
| `System.IO.Pipelines` | 10.0.16 |
| `Microsoft.NETCore.Platforms` | 3.1.0 |
| `Microsoft.Win32.Registry` | 4.7.0 |
| `System.Security.AccessControl` | 4.7.0 |
| `System.Security.Principal.Windows` | 4.7.0 |
| `Whisper.net.Runtime.Metal` | 1.9.6 |

`Whisper.net.Runtime.Metal` is declared as a dependency by `Whisper.net.Runtime`; it contains Apple Metal build sources/targets only and no win-x64 binaries, so no Metal payload is redistributed in the Windows build. Several of the Microsoft packages above are also part of the .NET 8 shared framework shipped with the self-contained EXE; listing them here covers whichever assemblies are copied into the publish output. The .NET runtime notice in §2 remains the authoritative notice for the runtime itself.

## 5. Test-only dependencies — not shipped

These NuGet packages are referenced only by `tests/HexVoiceAssistant.Tests/HexVoiceAssistant.Tests.csproj`. They are not referenced by the app project and are not part of the EXE, the MSIX, or the release assets.

| Package | Version | License | Copyright / link |
| --- | --- | --- | --- |
| `Microsoft.NET.Test.Sdk` | 18.13.0 | MIT | © Microsoft Corporation — <https://licenses.nuget.org/MIT> |
| `xunit` | 2.9.3 | Apache-2.0 | Copyright (C) .NET Foundation — <https://licenses.nuget.org/Apache-2.0> |
| `xunit.runner.visualstudio` | 4.0.2 | Apache-2.0 | Copyright (C) .NET Foundation — <https://licenses.nuget.org/Apache-2.0> |

The application project (`src/HexVoiceAssistant/HexVoiceAssistant.csproj`) references only `Whisper.net` 1.9.6, `Whisper.net.Runtime` 1.9.6 and `NAudio` 2.2.1 plus their transitive dependencies; apart from the local speech stack (§1, §4), the .NET runtime (§2) and the Windows SDK projections (§3), no third-party NuGet packages are redistributed. Other in-repo test projects (`tests/HexCliStub`, `tests/ui/support/fake-hex`, `tests/ui/support/marker-target`) and the small `tests/HexVoiceAssistant.Tests/Speech/Fixtures/*.wav` test audio files are first-party and not shipped.

## 6. App icon, brand assets and screenshots

- `docs/images/icon.png` (also embedded in the EXE), `src/HexVoiceAssistant/HexVoiceAssistant.ico`, and the Store tiles generated from the PNG by `packaging/make-assets.py` are the **app's own icon**: a white microphone on a blue gradient with an orange dot. It was added in commit `fe6d107` ("Release 0.7.0 hardening, icon, and live config reload", 18 December 2026) together with the initial `LICENSE`; the repository records no third-party attribution or license for it.
- Hex's published mark is visually different: nested hexagon outlines on a dark square (`https://anoma.ly/hex/favicon.svg`, checked 24 December 2026). **No evidence was found that the app icon copies the Hex logo.** However, the repository contains no design-provenance record, so the owner must confirm the icon is original or appropriately licensed. If that cannot be confirmed, replace the icon and regenerate `HexVoiceAssistant.ico` and `packaging/Assets` before release.
- Older 0.40 and earlier README/UI text called the microphone mark the "Hex logo". It is the Hex Voice Assistant app icon, not the Hex project's logo; avoid using Hex's actual logo or wordmark as this project's brand. Since 0.41 the app no longer uses Hex, and the "Hex Voice Assistant" name is retained for now; a trademark review is still recommended (see §1).
- `docs/images/*.png`, `store/screenshots/*.png` and `store/listing-assets/` are screenshots/tiles of this app. Some show third-party app names or icons from the test machine (for example app icons in command lists). Those are nominative references to the apps shown; they are not redistributed app icons in the product. Review the Store screenshots if the owner wants to be strict about third-party marks.

## 7. Distribution checklist

- [x] `LICENSE` (Hex Voice Assistant License 2.0.0) is tracked, embedded in the EXE, staged into the MSIX, and published as a GitHub release asset.
- [x] `THIRD_PARTY_NOTICES.md` (this file) is tracked, staged into the MSIX, and published as a GitHub release asset; it is also listed in `SHA256SUMS.txt`.
- [ ] Owner/lawyer review of: the License 2.0.0 and Pro / Store terms; the trademark position for "Hex Voice Assistant"; the app-icon provenance; the Windows SDK / .NET notice obligations for the exact published builds; the local-speech notices (Whisper.net, whisper.cpp/ggml, OpenAI Whisper model weights, NAudio, transitive MIT packages); and Microsoft Store policy (including any "Additional license terms" field).
- [ ] Confirm the bundled local-speech artifacts match this notice for the published build: the four win-x64 Whisper.net.Runtime DLLs, `Whisper.net.dll`, the NAudio assemblies, and both model files (sizes and SHA-256 above).
- [ ] For Store submissions, point the Store listing's additional-license-terms field at <https://github.com/Revolx/HexVoiceAssistant/blob/main/LICENSE> (or an equivalent public URL for the same text) and link this file where the Store allows.
