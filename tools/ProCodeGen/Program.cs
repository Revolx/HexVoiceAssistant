using System.Globalization;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using HexVoiceAssistant;

namespace ProCodeGen;

/// <summary>
/// Owner-only Pro code generator for Hex Voice Assistant. Offline: signs device-bound redeem codes with the
/// owner's ECDSA P-256 private key. Run `ProCodeGen help` for commands; see README.md for key handling.
/// </summary>
internal static class Program
{
    private const string DefaultKeyRelative = @".hexvoice-owner\pro-signing-key.pem";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try
        {
            return Run(args);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or FormatException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage();
            return args.Length == 0 ? 2 : 0;
        }

        var command = args[0].ToLowerInvariant();
        var options = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "--help" or "-h" or "/?") { PrintUsage(); return 0; }
            if (arg is "--force" or "-f") { options["force"] = "1"; continue; }
            if (!arg.StartsWith("--", StringComparison.Ordinal)) return Fail("unexpected argument: " + arg);
            var name = arg.Substring(2).ToLowerInvariant();
            if (name is not ("key" or "device" or "code" or "count" or "out" or "date")) return Fail("unknown option: " + arg);
            if (i + 1 >= args.Length) return Fail("missing value for " + arg);
            options[name] = args[++i];
        }

        switch (command)
        {
            case "init": return Init(options);
            case "device": return Device();
            case "issue": return Issue(options);
            case "verify": return Verify(options);
            case "fingerprint": return Fingerprint();
            default: return Fail("unknown command: " + command);
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Hex Voice Assistant - Pro code generator (owner tool)");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  ProCodeGen init [--key <pem>] [--force]");
        Console.WriteLine("      Create the ECDSA P-256 signing keypair (once). The private key is written outside the repo.");
        Console.WriteLine("  ProCodeGen device");
        Console.WriteLine("      Print this PC's app Device ID (XXXX-XXXX-XXXX-XXXX) to issue a code for it.");
        Console.WriteLine("  ProCodeGen issue --device <id> [--count N] [--out <file>] [--key <pem>] [--date yyyy-MM-dd]");
        Console.WriteLine("      Sign lifetime Pro code(s) bound to one Device ID. --out appends TSV lines (code, codeId, date, device).");
        Console.WriteLine("  ProCodeGen verify --device <id> --code <code> [--key <pem>]");
        Console.WriteLine("      Verify a code with this PC's device id and the embedded app public key (or a key file).");
        Console.WriteLine("  ProCodeGen fingerprint");
        Console.WriteLine("      Print the embedded app public key and its SHA-256 fingerprint.");
        Console.WriteLine();
        Console.WriteLine("Key path: --key, else HEXVOICE_OWNER_KEY, else %USERPROFILE%\\.hexvoice-owner\\pro-signing-key.pem");
        Console.WriteLine("Never share, commit, or back up the private key in a public place. Losing it means you cannot issue codes.");
    }

    private static string ResolveKeyPath(Dictionary<string, string?> options)
    {
        if (options.TryGetValue("key", out var explicitPath) && !string.IsNullOrWhiteSpace(explicitPath)) return Path.GetFullPath(explicitPath);
        var fromEnv = Environment.GetEnvironmentVariable("HEXVOICE_OWNER_KEY");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return Path.GetFullPath(fromEnv);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), DefaultKeyRelative);
    }

    private static int Init(Dictionary<string, string?> options)
    {
        var keyPath = ResolveKeyPath(options);
        var repoRoot = FindRepoRoot();
        if (repoRoot is not null && IsUnder(keyPath, repoRoot))
            return Fail("refusing to write the Pro signing private key inside the repository (" + repoRoot + "). Choose a path outside the repo, e.g. the default %USERPROFILE%\\.hexvoice-owner\\pro-signing-key.pem.");

        var force = options.ContainsKey("force");
        if (File.Exists(keyPath) && !force)
        {
            Console.WriteLine("A signing key already exists: " + keyPath);
            Console.WriteLine("Refusing to overwrite it: a new key would stop every code issued with the old one from working.");
            Console.WriteLine("Use --force only for a deliberate rotation (the old key is kept as a .backup-<timestamp>.pem copy).");
            using (var existing = LoadPrivateKey(keyPath)) PrintEmbeddedKeyStatus(existing);
            return 1;
        }

        if (File.Exists(keyPath) && force)
        {
            var backup = keyPath + ".backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".pem";
            File.Copy(keyPath, backup, overwrite: false);
            TryRestrictToCurrentUser(backup);
            Console.WriteLine("Existing key backed up to: " + backup);
        }

        var directory = Path.GetDirectoryName(keyPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var privatePem = key.ExportPkcs8PrivateKeyPem();
        var publicPem = key.ExportSubjectPublicKeyInfoPem();
        File.WriteAllText(keyPath, privatePem + Environment.NewLine, Utf8NoBom);
        var aclOk = TryRestrictToCurrentUser(keyPath);
        var publicPath = Path.ChangeExtension(keyPath, ".pub.pem");
        try { File.WriteAllText(publicPath, publicPem + Environment.NewLine, Utf8NoBom); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { publicPath = "(not written: " + ex.Message + ")"; }

        var spki = key.ExportSubjectPublicKeyInfo();
        Console.WriteLine("Created ECDSA P-256 signing key.");
        Console.WriteLine("Private key : " + keyPath);
        Console.WriteLine("Public key  : " + publicPath);
        Console.WriteLine("ACL         : " + (aclOk ? "restricted to the current Windows user (inheritance removed)." : "WARNING - could not restrict the file ACL with icacls; check the folder permissions yourself."));
        Console.WriteLine("Fingerprint : SHA256:" + ProCodeCodec.ComputeKeyFingerprint(spki));
        Console.WriteLine("SPKI base64 : " + Convert.ToBase64String(spki));
        PrintEmbeddedKeyStatus(key);
        Console.WriteLine();
        Console.WriteLine("Back up the private key somewhere safe and offline. Never commit, email, or paste it anywhere.");
        return 0;
    }

    private static int Device()
    {
        Console.WriteLine(ProDeviceIdentity.GetDeviceId());
        return 0;
    }

    private static int Issue(Dictionary<string, string?> options)
    {
        if (!options.TryGetValue("device", out var deviceText) || string.IsNullOrWhiteSpace(deviceText))
            return Fail("issue needs --device <Device ID>. Run `ProCodeGen device` on the PC that will redeem the code.");
        var deviceId = deviceText.Trim();
        if (!ProCodeCodec.TryDecodeDeviceId(deviceId, out var binding))
            return Fail("invalid Device ID '" + deviceId + "'. Expected 16 Crockford characters, e.g. ABCD-EFGH-JKMN-PQRS.");
        var normalizedDevice = ProCodeCodec.EncodeDeviceId(binding);

        var count = 1;
        if (options.TryGetValue("count", out var countText) && !string.IsNullOrWhiteSpace(countText))
        {
            if (!int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1 || count > 100)
                return Fail("--count must be a whole number from 1 to 100.");
        }

        var issuedDate = DateTime.UtcNow.Date;
        if (options.TryGetValue("date", out var dateText) && !string.IsNullOrWhiteSpace(dateText))
        {
            if (!DateOnly.TryParseExact(dateText.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return Fail("--date must be yyyy-MM-dd (UTC).");
            issuedDate = parsed.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        }
        if (issuedDate < ProCodeCodec.IssueEpochUtc || issuedDate > ProCodeCodec.IssueEpochUtc.AddDays(ushort.MaxValue))
            return Fail("--date must be between 2024-01-01 and 2203-06-06.");

        var keyPath = ResolveKeyPath(options);
        if (!File.Exists(keyPath))
            return Fail("signing key not found: " + keyPath + ". Run `ProCodeGen init` first (or pass --key <pem>).");
        using var key = LoadPrivateKey(keyPath);
        var keyMatchesApp = string.Equals(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), ProCodeKeys.PublicKeySpkiBase64, StringComparison.Ordinal);
        if (!keyMatchesApp)
            Console.Error.WriteLine("warning: this key is NOT the public key embedded in the app (" + ProCodeCodec.ComputeKeyFingerprint(key.ExportSubjectPublicKeyInfo()) + " vs " + ProCodeKeys.PublicKeyFingerprintHex + "). Codes issued with it will be rejected by a released app - only useful for tests.");

        var entries = new List<(string Code, string Display, string CodeId)>(count);
        for (var i = 0; i < count; i++)
        {
            var codeId = RandomNumberGenerator.GetBytes(ProCodeCodec.CodeIdBytes);
            var payload = ProCodeCodec.BuildPayload(codeId, binding, issuedDate);
            var signature = ProCodeCodec.SignPayload(key, payload);
            var code = ProCodeCodec.EncodeSigned(payload, signature);
            entries.Add((code, ProCodeCodec.FormatForDisplay(code), Convert.ToHexString(codeId)));
        }

        var issuedOn = issuedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (options.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            var fullOut = Path.GetFullPath(outPath);
            var outDir = Path.GetDirectoryName(fullOut);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            foreach (var entry in entries)
                sb.Append(entry.Code).Append('\t').Append(entry.CodeId).Append('\t').Append(issuedOn).Append('\t').Append(normalizedDevice).Append('\n');
            File.AppendAllText(fullOut, sb.ToString(), Utf8NoBom);
            Console.WriteLine("Saved " + entries.Count + " code(s) to: " + fullOut);
        }

        Console.WriteLine("Issued " + entries.Count + " lifetime Pro code(s) for device " + normalizedDevice + " (issued " + issuedOn + " UTC, lifetime, no expiry).");
        for (var i = 0; i < entries.Count; i++)
        {
            Console.WriteLine();
            Console.WriteLine("  [" + (i + 1) + "] code id: " + entries[i].CodeId);
            Console.WriteLine("      " + entries[i].Display);
        }
        Console.WriteLine();
        Console.WriteLine("Give the HVA1-... code to the owner for this PC only. It will not work on any other PC.");
        Console.WriteLine("Never share the private key; the code itself is not a secret from its owner but is device-bound.");
        return 0;
    }

    private static int Verify(Dictionary<string, string?> options)
    {
        if (!options.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code)) return Fail("verify needs --code <code>.");
        if (!options.TryGetValue("device", out var device) || string.IsNullOrWhiteSpace(device)) return Fail("verify needs --device <Device ID>.");

        ECDsa key;
        string keyLabel;
        if (options.TryGetValue("key", out var keyText) && !string.IsNullOrWhiteSpace(keyText))
        {
            var keyPath = Path.GetFullPath(keyText);
            if (!File.Exists(keyPath)) return Fail("key file not found: " + keyPath);
            key = LoadAnyKey(keyPath);
            keyLabel = keyPath;
        }
        else
        {
            key = ProCodeKeys.CreatePublicKey();
            keyLabel = "embedded app public key";
        }

        using (key)
        {
            Console.WriteLine("Verifying with " + keyLabel + " (fingerprint " + ProCodeCodec.ComputeKeyFingerprint(key.ExportSubjectPublicKeyInfo()) + ")");
            var validation = ProCodeCodec.Verify(code, device, key);
            if (!validation.IsValid)
            {
                Console.WriteLine("INVALID (" + validation.Reason + "): " + validation.Message);
                return 1;
            }
            Console.WriteLine("VALID");
            Console.WriteLine("  code id : " + validation.CodeId);
            Console.WriteLine("  device  : " + ProCodeCodec.DeviceShortFromId(device) + "... (matches --device)");
            Console.WriteLine("  issued  : " + (validation.IssuedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "?") + " (lifetime Pro, no expiry)");
            return 0;
        }
    }

    private static int Fingerprint()
    {
        using var key = ProCodeKeys.CreatePublicKey();
        var spki = key.ExportSubjectPublicKeyInfo();
        Console.WriteLine("Algorithm   : " + ProCodeKeys.Algorithm);
        Console.WriteLine("Fingerprint : SHA256:" + ProCodeCodec.ComputeKeyFingerprint(spki));
        Console.WriteLine("SPKI base64 : " + Convert.ToBase64String(spki));
        var computed = ProCodeCodec.ComputeKeyFingerprint(spki);
        if (!string.Equals(computed, ProCodeKeys.PublicKeyFingerprintHex, StringComparison.Ordinal))
        {
            Console.WriteLine("warning: the embedded fingerprint constant does not match the embedded public key.");
            return 1;
        }
        Console.WriteLine("Embedded fingerprint constant: MATCH");
        return 0;
    }

    private static void PrintEmbeddedKeyStatus(ECDsa key)
    {
        var spki = key.ExportSubjectPublicKeyInfo();
        var fingerprint = ProCodeCodec.ComputeKeyFingerprint(spki);
        var matches = string.Equals(fingerprint, ProCodeKeys.PublicKeyFingerprintHex, StringComparison.Ordinal)
            && string.Equals(Convert.ToBase64String(spki), ProCodeKeys.PublicKeySpkiBase64, StringComparison.Ordinal);
        Console.WriteLine("App embedded key: " + (matches ? "MATCH" : "DOES NOT MATCH (embedded " + ProCodeKeys.PublicKeyFingerprintHex + ") - update ProCodeKeys.cs with the SPKI base64 and fingerprint above and rebuild the app."));
    }

    private static ECDsa LoadPrivateKey(string path)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(File.ReadAllText(path));
            EnsureP256(key, path);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    private static ECDsa LoadAnyKey(string path)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(File.ReadAllText(path));
            EnsureP256(key, path);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    private static void EnsureP256(ECDsa key, string path)
    {
        var parameters = key.ExportParameters(includePrivateParameters: false);
        if (key.KeySize != 256 || parameters.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            throw new CryptographicException("the key in " + path + " is not an ECDSA P-256 key.");
    }

    private static bool TryRestrictToCurrentUser(string path)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value;
            if (string.IsNullOrEmpty(sid)) return false;
            var start = new System.Diagnostics.ProcessStartInfo("icacls.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add(path);
            start.ArgumentList.Add("/inheritance:r");
            start.ArgumentList.Add("/grant:r");
            start.ArgumentList.Add("*" + sid + ":F");
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null) return false;
            _ = process.StandardOutput.ReadToEnd();
            _ = process.StandardError.ReadToEnd();
            if (!process.WaitForExit(15000)) return false;
            return process.HasExited && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string? FindRepoRoot()
    {
        try
        {
            var directory = new DirectoryInfo(Environment.CurrentDirectory);
            while (directory is not null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, ".git")) || File.Exists(Path.Combine(directory.FullName, ".git"))) return directory.FullName;
                directory = directory.Parent;
            }
        }
        catch
        {
            // No repo marker: the caller chose an explicit external path.
        }
        return null;
    }

    private static bool IsUnder(string path, string root)
    {
        var fullPath = Path.GetFullPath(path);
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHelp(string arg) => arg is "help" or "--help" or "-h" or "/?";

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
