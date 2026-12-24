# ProCodeGen - owner-only Pro redeem code generator

Offline owner tool for **Hex Voice Assistant 0.43** Pro redeem codes. It signs a short, human-friendly code with
the owner's ECDSA P-256 private key. The app verifies the signature with the public key embedded in
`src/HexVoiceAssistant/Services/ProLicensing/ProCodeKeys.cs`, checks that the code is bound to the PC it is being
redeemed on, and then unlocks Pro on that PC for life - with no server, account or network connection.

> **Keep the private key secret and backed up.** Anyone with the private key can create Pro codes for any PC.
> Anyone without it cannot forge a code. The app ships only the public key.

## Key storage

| Item | Location |
| --- | --- |
| Private signing key (secret) | `%USERPROFILE%\.hexvoice-owner\pro-signing-key.pem` by default - **outside the repository** |
| Public key + SHA-256 fingerprint | `%USERPROFILE%\.hexvoice-owner\pro-signing-key.pub.pem` (also printed by `init`) |
| Public key embedded in the app | `src/HexVoiceAssistant/Services/ProLicensing/ProCodeKeys.cs` (base64 SPKI + fingerprint hex) |
| Redeemed licence on a user's PC | `%LOCALAPPDATA%\HexVoiceAssistant\pro-license.json` (or under `HEXVOICE_DATA_ROOT`) |

Current embedded owner key fingerprint (SHA-256 of the SPKI DER, lowercase hex):

```
5fcd84ae1d8c5236e749af182da4be1afe8ca71316ea3735eb8f0e3d43b16051
```

Run `ProCodeGen fingerprint` to print the embedded key and verify the constant matches. After `init`, the tool
reports whether the new key is the one embedded in the app (`App embedded key: MATCH`).

Key path precedence: `--key <pem>` > `HEXVOICE_OWNER_KEY` > `%USERPROFILE%\.hexvoice-owner\pro-signing-key.pem`.
`init` refuses to write a private key inside the repository and sets the file ACL to the current Windows user only
(`icacls <key> /inheritance:r /grant:r *<SID>:F`). The PEM is an unencrypted PKCS#8 EC key, P-256 only.

## Commands

Build (no extra NuGet packages; targets `net8.0-windows` because it shares the app's device-id source):

```powershell
dotnet build tools/ProCodeGen/ProCodeGen.csproj -c Release
# run as tools/ProCodeGen/bin/Release/net8.0-windows/ProCodeGen.exe ...
```

```text
ProCodeGen init [--key <pem>] [--force]
    Create the ECDSA P-256 signing keypair if missing. Prints the SPKI base64, SHA-256 fingerprint and whether
    it matches the key embedded in the app. Refuses to overwrite an existing key (old codes would stop working)
    unless --force is given; --force keeps a .backup-<timestamp>.pem copy next to the old key.

ProCodeGen device
    Print THIS PC's app Device ID (XXXX-XXXX-XXXX-XXXX). Run it on the PC that will redeem the code.

ProCodeGen issue --device <Device ID> [--count N] [--out <file>] [--key <pem>] [--date yyyy-MM-dd]
    Sign N (1-100, default 1) lifetime Pro code(s) bound to exactly that Device ID and print them (grouped for
    reading) with their 12-hex code ids. --date is the signed issue date (UTC, informational); default today.
    --out appends TSV lines: <code>TAB<codeId>TAB<issuedOn>TAB<deviceId> (canonical code, 140 chars).

ProCodeGen verify --device <Device ID> --code <code> [--key <pem>]
    Verify a code with this PC's device id and the embedded app public key (or a key file - for example
    --key <private.pem> to self-check a newly issued code). Prints VALID / INVALID (reason) and exits 1 on
    INVALID. Exit code 0 means it will redeem on that PC in a released app.

ProCodeGen fingerprint
    Print the embedded app public key, its SHA-256 fingerprint and whether the fingerprint constant matches.
```

### Typical owner flow

1. Once, on the owner/developer PC: `ProCodeGen init`. Back up the private key offline (see below).
2. On the owner's PC, run `ProCodeGen device` and note the Device ID shown (the app also shows it in
   **Pro -> Redeem a code**).
3. Issue a code for that Device ID:

   ```powershell
   ProCodeGen.exe issue --device ABCD-EFGH-JKMN-PQRS --count 1
   ```

   (`ABCD-EFGH-JKMN-PQRS` is a placeholder example - use the real Device ID printed by `device` or shown in the dialog). Send the owner the
   `HVA1-...` code. Treat it like a licence key for that one PC, not a secret that can be reused elsewhere.
4. In the app open **Pro** and choose **Redeem a code**. Check the Device ID matches the one the code was issued
   for, paste the code, and choose **Redeem code**. The page immediately shows
   "Pro is unlocked on this PC by a redeemed code."
5. The licence is re-verified offline on every launch (and on **Refresh licence** in the Store build). Deleting or
   editing `pro-license.json` drops the PC back to Free; it never unlocks a different PC.

`issue` warns on stderr if the private key does not match the key embedded in the app: such codes are fine for
tests (the unit tests use ephemeral keys) but a released app rejects them.

## Code format

Canonical code = `HVA1-` + 135 Crockford Base32 characters = **140 characters**. The generator and dialog also
accept the grouped display form (`HVA1-` + 27 groups of 5, 166 chars) and normalise spaces, line breaks, hyphens,
lower case, and Crockford's `I`/`L` -> `1`, `O` -> `0` ambiguity.

```text
raw (84 bytes) = payload (20 bytes) || ECDSA P-256 signature (64 bytes, IEEE P1363 r||s)
payload        = version(1)=1 | kind(1)=1 (Pro lifetime) | issueDay(2, big-endian, days since 2024-01-01 UTC)
                 | codeId(6 random bytes) | deviceBinding(10 bytes)
```

- Hash: SHA-256 over the 20-byte payload. Signature: ECDSA P-256, fixed-field 64-byte r||s.
- **Every** payload field is covered by the signature. Version is checked before the signature; kind and the
  device binding are only trusted after the signature verifies. One code has exactly one canonical spelling
  (non-zero spare bits in the last Base32 character are rejected).
- `issueDay` is informational: codes are **lifetime** unlocks, there is no expiry field and no expiry check.
- `codeId` is 6 random bytes shown as 12 hex characters; it is used for support/log metadata and never as a secret.
- Base32 is Crockford's alphabet `0123456789ABCDEFGHJKMNPQRSTVWXYZ` (no I, L, O, U).

## Device ID and device binding

The app (and `ProCodeGen device`, which compiles the same `ProDeviceIdentity.cs` source) computes:

```text
deviceBinding = first 10 bytes of SHA-256("HexVoiceAssistant.ProDevice.v1|" + MachineGuid + "|" + UserSID)
Device ID     = Crockford Base32 of those 10 bytes, grouped XXXX-XXXX-XXXX-XXXX (16 chars, 80 bits)
```

- `MachineGuid` = `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid`; `UserSID` = the current Windows user's SID.
  Both are normalised to upper case before hashing. The Device ID is a one-way hash - raw hardware IDs and the
  SID are never displayed, logged, embedded in a code, or sent anywhere.
- If either identifier is unavailable the id falls back to a salted hash of machine/user/domain names, and as a
  last resort a random seed persisted under `%LOCALAPPDATA%\HexVoiceAssistant\pro-device-fallback.txt`.
- The code embeds the 10-byte binding. A code issued for PC A is refused on PC B with
  "This Pro code was issued for a different PC...". Moving `pro-license.json` to another PC does not work.
- The binding is checked only after the signature verifies, so a forged code cannot be used to probe another PC's
  binding.
- Codes are lifetime and bound to the Windows user + machine: a new Windows user, a new PC, or a Windows reinstall
  that changes the machine GUID gives a different Device ID and needs a newly issued code.
- The generator's `device` output is intentionally not logged; only the short prefix (for example `ABCD-EFGH`) is
  ever written to `activity.log`, alongside the public code id and key fingerprint prefix.

## Security model and honest limitations

What this does give you:

- **Unforgeable offline codes.** Only a holder of the owner private key can create a code the app accepts. The app
  embeds only the public key; there is no signing key, test private key or backdoor in the repository or build.
- **Not shareable.** A code only redeems on the PC whose Device ID it embeds, and the licence file is re-verified
  (signature + device) on every refresh, so copying the code or `pro-license.json` elsewhere does not unlock Pro.
- **Tamper-evident licence file.** Editing any part of the code, or corrupting the JSON, makes the licence invalid
  and the PC drops back to Free; the editable metadata fields (`codeId`, `deviceId`, ...) are decorative and never
  trusted.
- **No network, no server, no account.** Verification is local ECDSA P-256 / SHA-256; nothing is sent anywhere.
- **Store purchase stays the other route.** A Store build can still buy/own the Microsoft Store add-on; Pro is
  granted if the Store entitlement OR a valid redeemed code is present. In the direct build only a redeemed code
  unlocks Pro.

What it does **not** do:

- **It cannot stop a determined user from patching the app binary** to bypass the check (`HEXVOICE_E2E_PRO=1` is an
  existing test-only override in the app, just like any local check). This is an honour-system offline licence,
  not DRM. Keep the real enforcement reasonable: no anti-tamper claims.
- **No revocation, no expiry, no per-seat limit.** Once a valid code is redeemed for a PC it works there for life.
  There is no online list to revoke a code or a PC. Rotation only helps for future codes (see below).
- **The code itself is not a secret from its owner** - it is device-bound, so sharing it does not help anyone
  unless they also have that exact PC. Still, send it privately and avoid pasting it in public places.
- **Private key compromise is total.** If the `.pem` leaks, anyone can forge codes for any PC. Back it up safely
  and rotate immediately if you suspect a leak (new key + new app release; old codes keep working only if you
  keep the old public key as a secondary verification key in a future release - out of scope for this tool).
- **The Device ID changes** with the machine (machine GUID) or Windows user (SID) - a hardware change or a new
  Windows user/reinstall may need a new code. Re-issue with `issue --device <new id>`; there is no self-service
  transfer.
- **The device id is not an authentication secret** and is shown in the dialog/CLI by design; it only scopes which
  PC a signed code can unlock.

## Backing up and rotating the private key

- **Back up `pro-signing-key.pem` securely and offline** - for example in a password manager's secure note, an
  encrypted archive, or an encrypted USB drive that is not kept with the PC. Do not commit it, email it, paste it
  in chat/issues, or put it in cloud-synced repos. The repo `.gitignore` also ignores `*.pem` and
  `.hexvoice-owner/` as defence in depth, but the default key path is outside the repo.
- A backup of `pro-signing-key.pub.pem` is harmless and useful for verifying the fingerprint.
- **Losing the private key** means you cannot issue new codes for the current app release. Existing redeemed
  licences keep working (the app carries the public key), and you can generate a new keypair and ship a new
  release with the new public key - but codes issued with the lost key would then stop working for anyone who
  has not yet redeemed.
- **Rotation:** `ProCodeGen init --force` (keeps a timestamped backup of the old key) -> copy the printed SPKI
  base64 and fingerprint into `ProCodeKeys.cs` (and, if the payload layout changes, bump `CurrentVersion` in
  `ProCodeCodec.cs`) -> rebuild, run the unit tests, and release. Old codes no longer verify once the embedded
  public key is replaced. If you need old and new codes to overlap, extend `ProCodeKeys` to try both keys and
  bump/release after the transition.
- **Changing the app salt** (`ProDeviceIdentity.AppSalt`) changes every Device ID and invalidates all issued
  codes. Do not change it without re-issuing.

## Tests

- `tests/HexVoiceAssistant.Tests/ProLicensing/` covers the codec (round-trip, normalisation, every payload and
  signature byte tampered, wrong key, wrong device, wrong version/kind, malformed, spare bits), device-id
  derivation, the licence store (save/load/corrupt/tamper/wrong-PC/metadata not trusted/save failure) and
  ProEntitlement precedence (env override > Store OR redeem; Store check failure with a valid local licence).
  All tests use ephemeral keys; **no real owner private key is in the repo or tests**.
- `tests/ui/harnesses/pro_redeem_run.ps1` is the quiet UI harness (see its header). It covers the free Pro page
  copy, the Redeem a code dialog, Device ID copy, malformed / non-owner-key refusals, Cancel and window-close, and
  metadata-only logs. Set `HEXVOICE_UI_REDEEM_OWNER_KEY` to the owner key PEM (outside the repo) to also exercise
  the real signed round-trip: wrong-PC refusal, valid redeem, restart persistence and tamper revocation. Without
  that opt-in variable the valid-signature path is left to the unit tests.

## Quick security checklist for the owner

- [ ] Private key lives outside the repo; ACL is current-user-only (check: `icacls <key>`).
- [ ] Offline backup tested (restore it somewhere safe and run `ProCodeGen fingerprint`/`verify` once).
- [ ] Never paste the private key or its base64 into an issue, chat, commit, or log.
- [ ] Only share a code with the owner of the PC whose Device ID it was issued for; issue one per PC.
- [ ] Do not change `AppSalt` or the embedded public key without a deliberate rotation/re-release.
