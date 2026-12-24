using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// 0.46: local SSD/HDD classification for Storage rows. Reads the storage driver's seek-penalty property through
/// DeviceIoControl(IOCTL_STORAGE_QUERY_PROPERTY) on the volume handle (\\.\C:): no seek penalty = SSD, incurs seek
/// penalty = HDD. The handle is opened with zero desired access, so this works without administrator rights for local
/// fixed/removable volumes; network, cloud, CD and other drives, or any failed query, report Unknown.
/// </summary>
internal static class DriveMediaType
{
    public const string Ssd = "SSD";
    public const string Hdd = "HDD";
    public const string Unknown = "Unknown";

    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const uint StorageDeviceSeekPenaltyProperty = 7;
    private const uint FileShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint GenericRead = 0x80000000;

    /// <summary>Pure mapping: no seek penalty =&gt; SSD; incurs seek penalty =&gt; HDD; no answer =&gt; Unknown.</summary>
    public static string FromSeekPenalty(bool? incursSeekPenalty) =>
        incursSeekPenalty is null ? Unknown : (incursSeekPenalty.Value ? Hdd : Ssd);

    /// <summary>Canonical display value for a snapshot's MediaType (anything that is not SSD/HDD is Unknown).</summary>
    public static string Normalize(string? mediaType)
    {
        var value = (mediaType ?? string.Empty).Trim();
        if (string.Equals(value, Ssd, StringComparison.OrdinalIgnoreCase)) return Ssd;
        if (string.Equals(value, Hdd, StringComparison.OrdinalIgnoreCase)) return Hdd;
        return Unknown;
    }

    /// <summary>
    /// Detects the media type for one ready drive root (e.g. "C:"). Only local Fixed/Removable volumes are queried;
    /// network, RAM, CD and everything else is Unknown without doing I/O. Never throws.
    /// </summary>
    public static string Detect(string? driveName, DriveType driveType)
    {
        if (driveType is not (DriveType.Fixed or DriveType.Removable)) return Unknown;
        var name = (driveName ?? string.Empty).Trim().TrimEnd('\\');
        if (name.Length < 2 || name[1] != ':' || !char.IsLetter(name[0])) return Unknown;
        try
        {
            return FromSeekPenalty(TryQuerySeekPenalty(name[..2]));
        }
        catch
        {
            return Unknown;
        }
    }

    /// <summary>Queries the seek-penalty descriptor; null when the volume cannot be opened or queried.</summary>
    internal static bool? TryQuerySeekPenalty(string driveLetter)
    {
        try
        {
            var device = @"\\.\" + driveLetter;
            foreach (var access in new[] { 0u, GenericRead })
            {
                var handle = CreateFileW(device, access, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (handle == new IntPtr(-1) || handle == IntPtr.Zero) continue;
                try
                {
                    var input = new byte[12];
                    BitConverter.GetBytes(StorageDeviceSeekPenaltyProperty).CopyTo(input, 0);
                    BitConverter.GetBytes(0u).CopyTo(input, 4);
                    var output = new byte[16];
                    if (!DeviceIoControl(handle, IoctlStorageQueryProperty, input, input.Length, output, output.Length, out var returned, IntPtr.Zero)) continue;
                    // DEVICE_SEEK_PENALTY_DESCRIPTOR: DWORD Version; DWORD Size; BOOLEAN IncursSeekPenalty; BYTE Reserved[3].
                    if (returned >= 9) return output[8] != 0;
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }
        catch
        {
            // Fall through to Unknown.
        }
        return null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(string name, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(IntPtr device, uint ioControlCode, byte[] inBuffer, int inBufferSize, byte[] outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
