using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace UsageKun.Core;

// Keep the two TCP tables separate. A port on one address family can belong
// to an unrelated process on the other, even when both are loopback.
internal static class AntigravityTcp
{
    private const uint Inet = 2;
    private const uint Inet6 = 23; // AF_INET6 on Windows.
    private const uint OwnerPidListener = 3;
    private const uint OwnerPidConnections = 4;
    private const uint Loopback = 0x0100007F; // 127.0.0.1 in a Windows x64 DWORD.

    internal static HashSet<int> Listeners(int pid) => Listeners(pid, ipv6: false);

    internal static HashSet<int> Listeners(int pid, bool ipv6) => ipv6
        ? ReadRows<Row6>(Inet6, OwnerPidListener).Where(row => row.IsListener(pid)).Select(row => row.Port).ToHashSet()
        : ReadRows<Row>(Inet, OwnerPidListener).Where(row => row.IsListener(pid)).Select(row => row.Port).ToHashSet();

    internal static bool OwnsConnection(int pid, int port, int peerPort) =>
        OwnsConnection(pid, port, peerPort, ipv6: false);

    internal static bool OwnsConnection(int pid, int port, int peerPort, bool ipv6) => ipv6
        ? ReadRows<Row6>(Inet6, OwnerPidConnections).Any(row => row.IsConnection(pid, port, peerPort))
        : ReadRows<Row>(Inet, OwnerPidConnections).Any(row => row.IsConnection(pid, port, peerPort));

    // MIB_TCPROW_OWNER_PID has six DWORDs. The low 16 bits of each
    // port DWORD are in network byte order.
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Row(uint state, uint address, uint port, uint peerAddress, uint peerPort, uint pid)
    {
        private readonly uint _state = state;
        private readonly uint _address = address;
        private readonly uint _port = port;
        private readonly uint _peerAddress = peerAddress;
        private readonly uint _peerPort = peerPort;
        private readonly uint _pid = pid;
        internal int Port => BinaryPrimitives.ReverseEndianness((ushort)_port);
        internal bool IsListener(int pid) => _state == 2 && _pid == pid && _address is 0 or Loopback && Port > 0;
        internal bool IsConnection(int pid, int port, int peerPort) =>
            _state == 5 && _pid == pid && _address == Loopback && _peerAddress == Loopback &&
            Port == port && BinaryPrimitives.ReverseEndianness((ushort)_peerPort) == peerPort;
    }

    // MIB_TCP6ROW_OWNER_PID has two 16-byte addresses in network order, each
    // followed by a scope ID and port, then the TCP state and PID. The DWORD
    // count preceding these rows in the table gives four-byte alignment.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal readonly struct Row6(ulong addressStart, ulong addressEnd, uint scope, uint port,
        ulong peerStart, ulong peerEnd, uint peerScope, uint peerPort, uint state, uint pid)
    {
        private const ulong LoopbackEnd = 0x0100000000000000; // Last eight bytes of ::1 on Windows x64.
        private readonly ulong _addressStart = addressStart;
        private readonly ulong _addressEnd = addressEnd;
        private readonly uint _scope = scope;
        private readonly uint _port = port;
        private readonly ulong _peerStart = peerStart;
        private readonly ulong _peerEnd = peerEnd;
        private readonly uint _peerScope = peerScope;
        private readonly uint _peerPort = peerPort;
        private readonly uint _state = state;
        private readonly uint _pid = pid;

        internal int Port => BinaryPrimitives.ReverseEndianness((ushort)_port);
        internal bool IsListener(int pid) =>
            _state == 2 && pid > 0 && _pid == pid && Port > 0 &&
            _scope == 0 && _addressStart == 0 && _addressEnd is 0 or LoopbackEnd;
        internal bool IsConnection(int pid, int port, int peerPort) =>
            _state == 5 && pid > 0 && _pid == pid && port > 0 && peerPort > 0 &&
            _scope == 0 && _addressStart == 0 && _addressEnd == LoopbackEnd &&
            _peerScope == 0 && _peerStart == 0 && _peerEnd == LoopbackEnd &&
            Port == port && BinaryPrimitives.ReverseEndianness((ushort)_peerPort) == peerPort;
    }

    private static T[] ReadRows<T>(uint family, uint table) where T : unmanaged
    {
        const uint insufficientBuffer = 122;
        int length = 16384;
        for (var attempt = 0; attempt < 3 && length is > 0 and <= 4194304; attempt++)
        {
            var bytes = new byte[length];
            uint error = GetExtendedTcpTable(bytes, ref length, false, family, table, 0);
            if (error == insufficientBuffer) continue;
            if (error != 0 || length < sizeof(int) || length > bytes.Length) break;
            return ParseRows<T>(bytes.AsSpan(0, length));
        }
        return [];
    }

    internal static T[] ParseRows<T>(ReadOnlySpan<byte> bytes) where T : unmanaged
    {
        if (bytes.Length < sizeof(int)) return [];
        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        var rows = MemoryMarshal.Cast<byte, T>(bytes[sizeof(int)..]);
        return count >= 0 && count <= rows.Length ? rows[..count].ToArray() : [];
    }

    [DllImport("iphlpapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetExtendedTcpTable([Out] byte[] table, ref int size, bool order,
        uint addressFamily, uint tableClass, uint reserved);
}
