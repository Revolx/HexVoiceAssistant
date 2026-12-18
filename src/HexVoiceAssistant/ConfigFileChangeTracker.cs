using System.Security.Cryptography;

namespace HexVoiceAssistant;

/// <summary>Tracks changes to a configuration file using a content hash.</summary>
public sealed class ConfigFileChangeTracker
{
    private readonly string _path;
    private byte[]? _lastHash;

    public ConfigFileChangeTracker(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _lastHash = TryHash();
    }

    /// <summary>Returns true once when the file content appears or changes.</summary>
    public bool HasChanged()
    {
        var hash = TryHash();
        if (hash is null) return false;
        if (_lastHash is not null && hash.AsSpan().SequenceEqual(_lastHash)) return false;
        _lastHash = hash;
        return true;
    }

    private byte[]? TryHash()
    {
        try
        {
            if (!File.Exists(_path)) return null;
            return SHA256.HashData(File.ReadAllBytes(_path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
