using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TCFModManager.Core.Services;

//
// Fork (1.5.3): which program on this PC answers at an address. With two SPT folders both servers can
// be open at once, one of them stuck because the port is taken, so a running process says nothing
// about who answers.
//
public static class ListeningProcess
{
    private const uint NoError = 0;
    private const uint InsufficientBuffer = 122;
    private const int ListenersWithOwner = 3; // TCP_TABLE_OWNER_PID_LISTENER
    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>The id of the process listening at an "ip:port" of this PC. Null when none is, or
    /// Windows doesn't say.</summary>
    public static int? At(string address)
    {
        if (!IPEndPoint.TryParse(address, out var wanted)) return null;

        var listeners = Listeners(wanted.AddressFamily);
        if (wanted.AddressFamily == AddressFamily.InterNetwork) listeners.AddRange(Listeners(AddressFamily.InterNetworkV6));
        return Answering(wanted, listeners);
    }

    // One bound to the address itself is given the connection before one bound to all of them; a socket
    // for all IPv6 addresses can take IPv4 ones too.
    internal static int? Answering(IPEndPoint wanted, IReadOnlyList<(IPEndPoint EndPoint, int ProcessId)> listeners)
    {
        foreach (var ip in new[] { wanted.Address, Any(wanted.AddressFamily), IPAddress.IPv6Any })
        {
            foreach (var (endPoint, id) in listeners)
            {
                if (endPoint.Port == wanted.Port && endPoint.Address.Equals(ip)) return id;
            }
        }

        return null;
    }

    /// <summary>The file a process runs from - for one running as administrator too, which
    /// Process.MainModule refuses. Null when it can't be read.</summary>
    public static string? PathOf(int processId)
    {
        using var process = OpenProcess(QueryLimitedInformation, false, (uint)processId);
        if (process.IsInvalid) return null;

        var path = new StringBuilder(32768);
        var length = (uint)path.Capacity;
        return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
    }

    /// <summary>Whether two paths are one file, also through a junction or a substituted drive.</summary>
    public static bool IsSameFile(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase)
        || (RealPath(a) is { } x && RealPath(b) is { } y && string.Equals(x, y, StringComparison.OrdinalIgnoreCase));

    private static string? RealPath(string path)
    {
        try
        {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var real = new StringBuilder(32768);
            var length = GetFinalPathNameByHandle(file, real, (uint)real.Capacity, 0);
            return length > 0 && length < real.Capacity ? real.ToString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static IPAddress Any(AddressFamily family) =>
        family == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any;

    private static List<(IPEndPoint EndPoint, int ProcessId)> Listeners(AddressFamily family)
    {
        var found = new List<(IPEndPoint, int)>();
        var six = family == AddressFamily.InterNetworkV6;
        var size = 0;

        // The table can grow between being measured and being read.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(Math.Max(size, 4));
            try
            {
                var result = GetExtendedTcpTable(buffer, ref size, false, six ? 23 : 2, ListenersWithOwner, 0);
                if (result == InsufficientBuffer) continue;
                if (result != NoError)
                {
                    AppLog.Debug("Launch", $"couldn't list the listening ports: {new Win32Exception((int)result).Message}");
                    return found;
                }

                var table = new byte[size];
                Marshal.Copy(buffer, table, 0, size);

                // MIB_TCPROW_OWNER_PID and MIB_TCP6ROW_OWNER_PID, after a count.
                var (row, ip, ipLength, port, owner) = six ? (56, 0, 16, 20, 52) : (24, 4, 4, 8, 20);
                var count = BitConverter.ToInt32(table, 0);
                for (var i = 0; i < count && 4 + (i + 1) * row <= table.Length; i++)
                {
                    var at = table.AsSpan(4 + i * row, row);
                    found.Add((
                        new IPEndPoint(new IPAddress(at.Slice(ip, ipLength)), BinaryPrimitives.ReadUInt16BigEndian(at.Slice(port, 2))),
                        BitConverter.ToInt32(at.Slice(owner, 4))));
                }

                return found;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return found;
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(
        IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref uint length);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "GetFinalPathNameByHandleW")]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);
}
