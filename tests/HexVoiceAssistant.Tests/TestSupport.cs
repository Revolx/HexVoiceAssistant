using HexVoiceAssistant;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Shared, deterministic test data. Nothing here touches the file system, network,
/// the registry, or the real Hex application.
/// </summary>
internal static class TestSupport
{
    /// <summary>The catalog shipped inside the application (see config/applications.json).</summary>
    public static AppCatalog Catalog { get; } = ConfigStore.LoadEmbeddedCatalog();

    // Real SHA-256 digests: SHA-256("abc") and SHA-256(empty input).
    // UpdateServiceChecksumTests re-computes them to prove they are not invented hex.
    public const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    public const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
}
