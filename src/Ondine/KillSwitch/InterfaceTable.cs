using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Oire.Ondine.KillSwitch;

/// <summary>
/// Windows' own table of network interfaces (<c>GetIfTable2</c>), for what <see cref="System.Net.NetworkInformation"/>
/// doesn't say: which entries are filter drivers bound to an adapter rather than adapters.
/// </summary>
/// <remarks>
/// .NET asks Windows for every interface, hidden ones included, so <c>GetAllNetworkInterfaces</c> also lists each
/// filter driver bound to each adapter ("Wi-Fi-QoS Packet Scheduler-0000"): dozens of entries with no address,
/// which nobody can choose for the kill switch. <c>MIB_IF_ROW2</c> marks them with its <c>FilterInterface</c> flag.
/// </remarks>
internal static class InterfaceTable {
    /// <summary>The size of <c>MIB_IF_ROW2</c>.</summary>
    internal const int RowSize = 1352;

    /// <summary>Where the rows start in <c>MIB_IF_TABLE2</c>: after the count, aligned to 8 bytes.</summary>
    private const int FirstRowOffset = 8;

    private const int GuidOffset = 12;
    private const int AliasOffset = 28;

    /// <summary>Where <c>InterfaceAndOperStatusFlags</c> is in <c>MIB_IF_ROW2</c>.</summary>
    private const int FlagsOffset = 1152;

    /// <summary>The <c>FilterInterface</c> bit of <c>InterfaceAndOperStatusFlags</c>, after <c>HardwareInterface</c>.</summary>
    private const byte FilterInterfaceFlag = 0x02;

    /// <summary>
    /// Every interface Windows has, by its GUID: its alias (the name .NET gives it) and whether it's a filter
    /// driver's entry.
    /// </summary>
    /// <exception cref="Win32Exception">Windows couldn't give the table.</exception>
    public static IReadOnlyDictionary<Guid, (string Alias, bool IsFilter)> Read() {
        var error = GetIfTable2(out var table);
        if (error != 0) {
            throw new Win32Exception(error);
        }

        try {
            var count = Marshal.ReadInt32(table);
            var rows = new Dictionary<Guid, (string Alias, bool IsFilter)>(count);
            for (var index = 0; index < count; index++) {
                var row = table + FirstRowOffset + (index * RowSize);
                var guid = new byte[16];
                Marshal.Copy(row + GuidOffset, guid, 0, guid.Length);
                var alias = Marshal.PtrToStringUni(row + AliasOffset) ?? "";
                var isFilter = (Marshal.ReadByte(row + FlagsOffset) & FilterInterfaceFlag) != 0;
                rows[new Guid(guid)] = (alias, isFilter);
            }

            return rows;
        } finally {
            FreeMibTable(table);
        }
    }

    /// <summary>The GUIDs of the filter drivers' entries.</summary>
    /// <exception cref="Win32Exception">Windows couldn't give the table.</exception>
    public static IReadOnlySet<Guid> FilterIds() =>
        Read().Where(static row => row.Value.IsFilter).Select(static row => row.Key).ToHashSet();

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetIfTable2(out nint table);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void FreeMibTable(nint memory);
}
