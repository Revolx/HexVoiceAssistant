namespace HexVoiceAssistant;

/// <summary>Built-in read-only System dashboard voice readouts (GPU, GPU usage, VRAM, top CPU/memory, process count, all drives, RAM, motherboard).</summary>
public enum SystemVoiceInfoKind
{
    Gpu,
    GpuUsage,
    Vram,
    TopCpu,
    TopMemory,
    ProcessCount,
    Drives,
    Ram,
    Motherboard,
}

/// <summary>
/// Pure phrase reader for the System dashboard voice readouts. All phrases are plain words so they survive the
/// hands-free normalizer. It is deliberately conservative: existing info readouts ("what CPU do I have?",
/// "CPU usage", "how much memory is free", "RAM usage", "disk space", "how much disk space is left on D:?")
/// are NOT matched here and keep their SystemCommandParser handler. New GPU/GPU-usage/VRAM, top CPU/memory,
/// process count, all-drives, RAM-total and motherboard questions are matched after VoiceCommandText.PrepareCommandText
/// (wake word, polite lead-in and trailing please stripped; case/punctuation-insensitive).
/// </summary>
public static class SystemVoiceInfoParser
{
    private static readonly Dictionary<string, SystemVoiceInfoKind> Phrases = BuildPhrases();

    public static bool TryParse(string? transcript, out SystemVoiceInfoKind kind)
    {
        kind = default;
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return false;
        return Phrases.TryGetValue(text, out kind);
    }

    private static Dictionary<string, SystemVoiceInfoKind> BuildPhrases()
    {
        var map = new Dictionary<string, SystemVoiceInfoKind>(StringComparer.Ordinal);
        Add(map, SystemVoiceInfoKind.Gpu,
            "what's my gpu", "whats my gpu", "what is my gpu", "what gpu do i have", "what gpu do i have in my pc",
            "which gpu do i have", "what graphics card do i have", "which graphics card do i have",
            "what's my graphics card", "what is my graphics card", "what graphics card is in my pc", "gpu name");
        Add(map, SystemVoiceInfoKind.GpuUsage,
            "gpu usage", "what's my gpu usage", "whats my gpu usage", "what is my gpu usage", "how busy is my gpu",
            "how busy is the gpu", "gpu utilization", "gpu load", "what's my gpu load");
        Add(map, SystemVoiceInfoKind.Vram,
            "how much vram is in use", "how much vram is used", "vram usage", "what's my vram usage",
            "what is my vram usage", "how much gpu memory is used", "how much gpu memory is in use", "gpu memory usage");
        Add(map, SystemVoiceInfoKind.TopCpu,
            "what's using my cpu", "whats using my cpu", "what is using my cpu", "top processes",
            "what's using the most cpu", "what is using the most cpu", "which process is using cpu",
            "which process is using the most cpu", "top cpu processes", "what's eating my cpu", "what is eating my cpu");
        Add(map, SystemVoiceInfoKind.TopMemory,
            "what's using my memory", "whats using my memory", "what is using my memory", "what's using my ram",
            "what is using my ram", "top memory processes", "what's using the most memory", "what is using the most memory",
            "which process is using memory", "which process is using the most memory", "what's using the most ram");
        Add(map, SystemVoiceInfoKind.ProcessCount,
            "how many processes are running", "how many processes are there", "how many processes", "process count", "number of processes");
        Add(map, SystemVoiceInfoKind.Drives,
            "list my drives", "list all drives", "list drives", "how much space is left on all drives",
            "how much space is left on my drives", "how much free space do i have", "all drives free space",
            "how much free space is on my drives", "show my drives", "drive space");
        Add(map, SystemVoiceInfoKind.Ram,
            "how much ram do i have", "how much memory do i have", "total ram", "how much ram is installed",
            "how much memory is installed", "ram size", "how much ram is in my pc", "how much memory is in my pc");
        Add(map, SystemVoiceInfoKind.Motherboard,
            "what's my motherboard", "whats my motherboard", "what is my motherboard", "what motherboard do i have",
            "which motherboard do i have", "what's my motherboard model", "motherboard", "motherboard name");
        return map;
    }

    private static void Add(Dictionary<string, SystemVoiceInfoKind> map, SystemVoiceInfoKind kind, params string[] phrases)
    {
        foreach (var phrase in phrases)
        {
            var normalized = VoiceCommandText.Normalize(phrase);
            if (normalized.Length > 0) map[normalized] = kind;
        }
    }
}
