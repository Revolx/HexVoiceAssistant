using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// One read-only, point-in-time reading of this PC for the System page. All values are local; nothing is logged.
/// </summary>
public sealed record SystemPageSnapshot(
    DateTimeOffset CapturedAtLocal,
    TimeSpan Uptime,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    string DriveName,
    bool DriveReady,
    long DriveFreeBytes,
    long DriveTotalBytes,
    IReadOnlyList<string> IPv4Addresses,
    bool BatteryPresent,
    int? BatteryPercent,
    bool BatteryOnAc,
    string ComputerName,
    string OperatingSystem,
    string Architecture,
    string RuntimeVersion,
    string AppVersion,
    int MonitorCount,
    string PrimaryDisplay);

/// <summary>
/// The System page's read-only data provider (unique to the System page; voice/PC info readouts elsewhere use their own provider).
/// Collects the local System page readings. Fast, synchronous and read-only: no commands, no writes, no logging of
/// addresses or device values. Slow network enumeration is done per capture (the page calls this once per second
/// only while visible); a refresh is a single cheap pass.
/// </summary>
public static class SystemPageProvider
{
    public static SystemPageSnapshot Capture()
    {
        var now = DateTimeOffset.Now;
        var memory = ReadMemory();
        var drive = ReadSystemDrive();
        var battery = ReadBattery();
        var monitors = ReadMonitors();
        return new SystemPageSnapshot(
            CapturedAtLocal: now,
            Uptime: TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64)),
            MemoryUsedBytes: memory.UsedBytes,
            MemoryTotalBytes: memory.TotalBytes,
            DriveName: drive.Name,
            DriveReady: drive.Ready,
            DriveFreeBytes: drive.FreeBytes,
            DriveTotalBytes: drive.TotalBytes,
            IPv4Addresses: ReadIPv4Addresses(),
            BatteryPresent: battery.Present,
            BatteryPercent: battery.Percent,
            BatteryOnAc: battery.OnAc,
            ComputerName: SafeString(() => Environment.MachineName),
            OperatingSystem: SafeString(() => RuntimeInformation.OSDescription),
            Architecture: SafeString(() => RuntimeInformation.OSArchitecture.ToString()),
            RuntimeVersion: SafeString(() => RuntimeInformation.FrameworkDescription),
            AppVersion: SafeString(() => AppInfo.VersionText),
            MonitorCount: monitors.Count,
            PrimaryDisplay: monitors.Primary);
    }

    private static string SafeString(Func<string> read)
    {
        try { return read()?.Trim() ?? string.Empty; }
        catch { return string.Empty; }
    }

    // ----- memory (GlobalMemoryStatusEx) ----------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private static (long UsedBytes, long TotalBytes) ReadMemory()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return (0, 0);
            var total = ClampToLong(status.TotalPhys);
            var available = ClampToLong(status.AvailPhys);
            var used = Math.Clamp(total - available, 0, total);
            return (used, total);
        }
        catch
        {
            return (0, 0);
        }
    }

    private static long ClampToLong(ulong value) => value > (ulong)long.MaxValue ? long.MaxValue : (long)value;

    // ----- system drive (DriveInfo) -------------------------------------------------------------------

    private static (string Name, bool Ready, long FreeBytes, long TotalBytes) ReadSystemDrive()
    {
        string root;
        try
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            root = Path.GetPathRoot(windows) ?? string.Empty;
        }
        catch
        {
            root = string.Empty;
        }
        if (string.IsNullOrEmpty(root)) root = "C:\\";
        var name = root.TrimEnd('\\', '/');
        try
        {
            var info = new DriveInfo(root);
            if (!info.IsReady) return (name, false, 0, 0);
            return (name, true, Math.Max(0, info.AvailableFreeSpace), Math.Max(0, info.TotalSize));
        }
        catch
        {
            // Drive not ready, removed, or access denied: the page shows "System drive unavailable" rather than throwing.
            return (name, false, 0, 0);
        }
    }

    // ----- IPv4 addresses (active, non-loopback, up) --------------------------------------------------

    private static IReadOnlyList<string> ReadIPv4Addresses()
    {
        var addresses = new List<string>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                IPInterfaceProperties properties;
                try { properties = adapter.GetIPProperties(); }
                catch { continue; }
                foreach (var unicast in properties.UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(address)) continue;
                    var text = address.ToString();
                    // Skip APIPA self-assigned addresses: they are not a usable network address.
                    if (text.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    if (!addresses.Contains(text, StringComparer.Ordinal)) addresses.Add(text);
                }
            }
        }
        catch
        {
            // Network enumeration can fail on locked-down or offline machines: show "No network address".
        }
        addresses.Sort(StringComparer.Ordinal);
        return addresses;
    }

    // ----- battery (GetSystemPowerStatus) -------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static (bool Present, int? Percent, bool OnAc) ReadBattery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var status)) return (false, null, false);
            // 128 = no system battery, 255 = unknown status; desktops and VMs report 128.
            if (status.BatteryFlag == 128 || status.BatteryFlag == 255) return (false, null, false);
            int? percent = status.BatteryLifePercent == 255 ? null : Math.Min((int)status.BatteryLifePercent, 100);
            return (true, percent, status.AcLineStatus == 1);
        }
        catch
        {
            return (false, null, false);
        }
    }

    // ----- displays -----------------------------------------------------------------------------------

    private static (int Count, string Primary) ReadMonitors()
    {
        try
        {
            var screens = Screen.AllScreens;
            var count = screens.Length;
            if (count == 0) return (0, string.Empty);
            var primary = Screen.PrimaryScreen ?? screens[0];
            var bounds = primary.Bounds;
            return (count, bounds.Width + " \u00D7 " + bounds.Height);
        }
        catch
        {
            return (0, string.Empty);
        }
    }
}
