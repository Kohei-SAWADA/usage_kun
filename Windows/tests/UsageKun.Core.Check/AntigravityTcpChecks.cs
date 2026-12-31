using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using UsageKun.Core;

internal static class AntigravityTcpChecks
{
    internal static void Run()
    {
        // Write native table bytes independently of the C# field declarations.
        var ipv4 = new byte[4 + 24];
        BinaryPrimitives.WriteUInt32LittleEndian(ipv4, 1);
        var row4 = ipv4.AsSpan(4);
        row4[0] = 5;
        row4[4] = row4[12] = 127;
        row4[7] = row4[15] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(row4[8..], 50001);
        BinaryPrimitives.WriteUInt16BigEndian(row4[16..], 50002);
        BinaryPrimitives.WriteUInt32LittleEndian(row4[20..], 12345);
        Expect(AntigravityTcp.ParseRows<AntigravityTcp.Row>(ipv4).Single().IsConnection(12345, 50001, 50002),
            "IPv4 row layout");

        var ipv6 = new byte[4 + 2 * 56];
        BinaryPrimitives.WriteUInt32LittleEndian(ipv6, 2);
        var listener = ipv6.AsSpan(4, 56);
        listener[15] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(listener[20..], 50001);
        BinaryPrimitives.WriteUInt32LittleEndian(listener[48..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(listener[52..], 12345);
        var connection = ipv6.AsSpan(4 + 56, 56);
        listener.CopyTo(connection);
        connection[39] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(connection[44..], 50002);
        BinaryPrimitives.WriteUInt32LittleEndian(connection[48..], 5);

        var rows = AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6);
        Expect(rows.Length == 2 && rows[0].Port == 50001 && rows[0].IsListener(12345) &&
            !rows[0].IsListener(12346) && !rows[1].IsListener(12345), "IPv6 listener owner and state");
        Expect(rows[1].IsConnection(12345, 50001, 50002) && !rows[1].IsConnection(12346, 50001, 50002) &&
            !rows[1].IsConnection(12345, 50001, 50003) && !rows[1].IsConnection(12345, 50002, 50001),
            "IPv6 established socket owner and both ports");
        listener[15] = 0;
        Expect(AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6)[0].IsListener(12345), "IPv6 wildcard listener");
        listener[0] = 1;
        Expect(!AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6)[0].IsListener(12345), "non-loopback listener");

        // Reject wildcard, non-loopback or scoped endpoints on either side of
        // the established connection, even if the PID and port pair match.
        foreach (int index in new[] { 0, 10, 15, 16, 24, 34, 39, 40, 48 })
        {
            connection[index] ^= 1;
            Expect(!AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6)[1].IsConnection(12345, 50001, 50002),
                "mismatched IPv6 address, scope or state");
            connection[index] ^= 1;
        }
        Expect(AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6.AsSpan(0, ipv6.Length - 1)).Length == 0 &&
            AntigravityTcp.ParseRows<AntigravityTcp.Row6>(ipv6.AsSpan(0, 3)).Length == 0, "truncated table");

        if (OperatingSystem.IsWindows() && Socket.OSSupportsIPv6) CheckWindowsLoopback();
    }

    private static void CheckWindowsLoopback()
    {
        using var server = new TcpListener(IPAddress.IPv6Loopback, 0);
        server.Start();
        var endpoint = (IPEndPoint)server.LocalEndpoint;
        int pid = Environment.ProcessId;
        Expect(AntigravityTcp.Listeners(pid, ipv6: true).Contains(endpoint.Port), "native IPv6 listener");
        using var client = new TcpClient(AddressFamily.InterNetworkV6);
        client.Connect(endpoint);
        using var peer = server.AcceptTcpClient();
        int peerPort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
        Expect(AntigravityTcp.OwnsConnection(pid, endpoint.Port, peerPort, ipv6: true) &&
            !AntigravityTcp.OwnsConnection(pid, endpoint.Port, peerPort, ipv6: false),
            "native IPv6 socket ownership cannot authorize IPv4");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Antigravity TCP check failed: " + message);
    }
}
