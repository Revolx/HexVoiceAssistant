# Pro codes — owner/developer guide (0.43.0)

Hex Voice Assistant Pro can be unlocked in two ways: **buy the Microsoft Store add-on**, or **redeem a device-bound Pro code** on **Pro → Redeem a code**. This page is for the **owner/developer** who generates codes. Never ship this page's private key or generator with the app.

## How the codes work (short)

- A code is an **ECDSA P-256 / SHA-256** signature over a compact payload: format version, kind (Pro), issue date, a random code id, and a device binding. It is printed as **HVA1-** plus Crockford Base32 (~140 characters, grouped for reading).
- The app embeds only the **public key** (`ProCodeKeys`) and verifies the signature locally. It cannot mint codes. A code is **bound to the Device ID shown in the redeem dialog** (SHA-256-derived from Windows machine GUID + user SID + fixed app salt, shown as XXXX-XXXX-XXXX-XXXX). A code for another PC is refused.
- Codes are **lifetime**, offline, no account/network, no expiry/revocation/online single-use check. Device binding stops sharing; an offline entitlement cannot stop someone patching the app binary. Buying through the Store remains the other route (and is account-backed).
- The local licence is stored at `%LOCALAPPDATA%\HexVoiceAssistant\pro-license.json` (or under `HEXVOICE_DATA_ROOT` if set) and re-validated on every refresh. Full codes are never logged; only code id/outcome metadata.

## The signing key (already created for this repo)

A real owner keypair was generated on this PC and the **public key is embedded in the app**:

- **Public key SHA-256 fingerprint:** `5fcd84ae1d8c5236e749af182da4be1afe8ca71316ea3735eb8f0e3d43b16051` (short: `5fcd84ae`)
- **Private key (never commit or share):** `%USERPROFILE%\.hexvoice-owner\pro-signing-key.pem` (default for the generator; override with `--key <pem>` or `HEXVOICE_OWNER_KEY`). On this PC that is `C:\Users\Matt\.hexvoice-owner\pro-signing-key.pem`.
- The repo `.gitignore` excludes `*.pem` and `.hexvoice-owner/`. The generator refuses to write a key inside the repository. Keep the private key outside the repo; do **not** paste it in chat, logs, issues or screenshots.

**Back it up now.** Copy `pro-signing-key.pem` to a password manager/encrypted offline backup. If you lose it, **existing codes still verify**, but you cannot issue new ones without rotating the embedded public key in a new app release. If it leaks, an attacker can mint codes — rotate the key (generate a new one, embed the new public key, release, and treat old codes as usable only on the old build). The key is the only secret in this scheme.

## Generator commands

From the repo root:

```powershell
# Show help (works without building the app first; builds the small console tool)
dotnet run --project tools/ProCodeGen -c Release -- help

# Print THIS PC's Device ID (same ID the app shows). The owner can use this for their own code.
dotnet run --project tools/ProCodeGen -c Release -- device

# Issue one lifetime code for a Device ID (copy the ID from the user's Pro → Redeem a code dialog)
dotnet run --project tools/ProCodeGen -c Release -- issue --device XXXX-XXXX-XXXX-XXXX --out .\owner-codes.tsv

# Issue several codes for the same device / batch (do not share one code to different PCs)
dotnet run --project tools/ProCodeGen -c Release -- issue --device XXXX-XXXX-XXXX-XXXX --count 3

# Verify with the embedded app public key (and this key's public key) without redeeming
dotnet run --project tools/ProCodeGen -c Release -- verify --device XXXX-XXXX-XXXX-XXXX --code "HVA1-..."

# Print the embedded public key / fingerprint
dotnet run --project tools/ProCodeGen -c Release -- fingerprint

# Optional: recreate the keypair only if rotating (refuses to overwrite by default; --force explicit)
dotnet run --project tools/ProCodeGen -c Release -- init
```

`issue` prints the code to stdout and appends `code<TAB>codeId<TAB>date<TAB>device` to the file given by `--out` (if any). Send the code, not the private key, to the recipient. The user sends you their **Device ID** from **Pro → Redeem a code → Device ID / Copy**; never issue a code for an ID you did not get from that dialog on the target PC. The `device` command prints the same ID for this PC.

For your own PC: take the Device ID from **Pro → Redeem a code** (or `device`), run `issue --device <that id>`, then paste the code into **Pro → Redeem a code → Redeem code**. The owner/developer does **not** get a hidden bypass or built-in Pro flag: the same signed-code path is used, so the redeem flow is exercised for real.

## In the app

- **Pro → Redeem a code** (shown while Free): Device ID + Copy, code box, **Redeem code**, Cancel. A valid code for this PC unlocks Pro immediately (routines, alerts, profiles, unlimited applications, full history, unlimited Detailed view, screenshots/window/brightness by voice, Smart local actions). If it is invalid/wrong-device/tampered, an inline message explains and nothing unlocks.
- **Refresh licence** re-checks the Store entitlement and the local licence. Removing app data removes the local licence; reinstalling Windows or changing the Windows account changes the Device ID, so a new code is needed.
- The Store build can buy Pro **or** redeem a code. The direct/GitHub build can only redeem a code (the Store purchase is not available there).
- Redeem codes are not Microsoft Store purchases/receipts and cannot be transferred, resold or used on another PC. Do not claim they are server-validated or revocable.

## Threat model and limits (be honest with buyers/devs)

- **Cannot forge** without the private key; signatures cover version, kind, date, code id and device binding.
- **Cannot share** a code to a different PC (wrong Device ID is refused). Same-PC reinstall/redeem works while app data remains.
- **Not DRM:** someone can patch the app binary, delete checks or reuse a copied app-data licence on the same machine; no offline scheme prevents that. It is a practical owner-issued licence for honest users, not a tamper-proof store entitlement.
- **No expiry/revocation/single-use:** all codes are lifetime. If you need to revoke, you would need a server/release with new keys or an updated build; out of scope for 0.43. The code id is logged for audit/duplicate detection.
- **Key custody:** back up the private key; do not commit it. Only public-key fingerprint and code IDs should appear in docs/logs. Rotating the key requires a new release embedding the new public key; old codes keep working only with the old build.
- Device ID is a hash-derived identifier shown only in the redeem dialog; it is not a raw hardware serial and is not sent anywhere automatically. Use it only to issue a code the user requested.
- Existing owner verification: real-key round-trip is part of the release checklist; the quiet harness can use `HEXVOICE_UI_REDEEM_OWNER_KEY` (test-only) to run a valid-code redeem against a temp data root without putting the private key in the repo.

See [Using Hex Voice Assistant](USAGE.md#redeem-a-pro-code-0430) for user steps, [PRIVACY.md](PRIVACY.md) and [SECURITY.md](../SECURITY.md) for data/security notes.
