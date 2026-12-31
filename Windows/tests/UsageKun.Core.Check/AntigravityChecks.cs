using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using UsageKun.Core;

// Test the IDE boundary using fictional launch data and an in-memory HTTP transport.
// On Windows, also check native argument parsing and our own isolated loopback sockets.
internal static class AntigravityChecks
{
    internal static void Run()
    {
        const string home = @"C:\Profile";
        const string localAppData = home + @"\AppData\Local";
        const string desktop = localAppData + @"\Programs\antigravity\resources\bin\language_server.exe";
        Expect(AntigravityConnection.IsServer(desktop, home), "Windows Desktop 2.43.1 language server");
        Expect(AntigravityConnection.ServerNames.Contains("Name='language_server.exe'") &&
            AntigravityConnection.IsDesktopServer(desktop.ToUpperInvariant(), localAppData) &&
            AntigravityConnection.IsDesktopParent(localAppData + @"\Programs\Antigravity\Antigravity.exe", localAppData),
            "Windows Desktop is selected by WMI and paired with the expected app");
        Expect(!AntigravityConnection.IsServer(desktop, home, @"D:\Other") &&
            !AntigravityConnection.IsServer(desktop + ".old", home) &&
            !AntigravityConnection.IsServer(desktop.Replace("antigravity", "editor"), home) &&
            !AntigravityConnection.IsServer(@"D:\Downloads\antigravity\resources\bin\language_server.exe", home) &&
            !AntigravityConnection.IsDesktopParent(localAppData + @"\Programs\Editor\Antigravity.exe", localAppData) &&
            !AntigravityConnection.IsDesktopParent(null, localAppData), "foreign or moved Desktop lookalikes rejected");
        CheckDesktopCard();
        Expect(AntigravityConnection.IsHub(@"c:\profile\.gemini\bin\agy.exe", home), "IDE hub path");
        Expect(!AntigravityConnection.IsServer(@"D:\Other\.gemini\bin\agy.exe", home) &&
            !AntigravityConnection.IsServer(@"C:\Profile\.gemini\bin\other.exe", home), "unrelated hub");
        Expect(AntigravityConnection.IsServer(@"C:\IDE\resources\app\extensions\antigravity\bin\language_server_windows_x64.exe", home),
            "bundled language server");
        Expect(AntigravityConnection.IsIde(@"C:\Programs\Antigravity IDE\Antigravity IDE.exe") &&
            AntigravityConnection.IsIde(@"C:\Programs\Antigravity\Antigravity.exe") &&
            AntigravityConnection.IsIde(@"C:\Programs\Antigravity IDE\Antigravity.exe") &&
            !AntigravityConnection.IsIde(@"C:\Programs\Antigravity IDE\Editor.exe") &&
            !AntigravityConnection.IsIde(@"C:\Programs\Editor\Antigravity.exe") &&
            !AntigravityConnection.IsIde(@"C:\Windows\System32\cmd.exe"), "IDE parent path");

        const string csrf = "--csrf_token=fixture";
        const string port = "--hub-port=50001";
        static IReadOnlyList<AntigravityConnection> Select(params string[] args) =>
            AntigravityConnection.Select(42, default, true, args, [50001, 50002]);
        var hub = Select("--hub", port, csrf).Single();
        Expect(hub.Port == 50001 && Select("--hub", "--hub-port", "50002", "--csrf_token", "fixture").Single().Port == 50002,
            "only the announced hub listener is used");
        string[][] invalid =
        [
            ["--hub", port, csrf, "--csrf-token=other"],
            [port, csrf], ["text --hub", port, csrf], ["--hub", "--hub-port=50003", csrf],
            ["--hub", port, "--hub-port=50002", csrf], ["--hub", port, csrf, csrf],
            ["--hub", port], ["--hub", port, "--csrf_token=bad\r\nheader"],
            ["--csrf_token", "--hub", port], ["--hub", port, "--csrf_token", "--csrf_token"],
            ["--", "--hub", port, csrf], ["--hub", "--hub=false", port, csrf],
            ["--hub", port, "--csrf_token=" + new string('a', 257)],
            ["--hub", port, "ANTIGRAVITY_SERVER_CSRF_TOKEN=fixture"]
        ];
        foreach (var args in invalid) Expect(Select(args).Count == 0, "ambiguous or unauthenticated hub rejected");
        var legacy = AntigravityConnection.Select(42, default, false, ["--csrf_token", "fixture"],
            [0, 5, 4, 3, 2, 1, 3, 65536]);
        Expect(legacy.Select(connection => connection.Port).SequenceEqual([1, 2, 3, 4]), "bounded legacy listeners");

        const uint loopback = 0x0100007f;
        uint local = BinaryPrimitives.ReverseEndianness((ushort)50001);
        uint remote = BinaryPrimitives.ReverseEndianness((ushort)50002);
        var listener = new AntigravityTcp.Row(2, loopback, local, 0, 0, 42);
        Expect(listener.Port == 50001 && listener.IsListener(42) && !listener.IsListener(43) &&
            !new AntigravityTcp.Row(2, 1, local, 0, 0, 42).IsListener(42), "IPv4 listener owner");
        var socket = new AntigravityTcp.Row(5, loopback, local, loopback, remote, 42);
        Expect(socket.IsConnection(42, 50001, 50002) && !socket.IsConnection(42, 50001, 50003) &&
            !socket.IsConnection(43, 50001, 50002) && !listener.IsConnection(42, 50001, 50002),
            "established server socket must match both local ports and PID");
        if (OperatingSystem.IsWindows())
        {
            var session = new AntigravityConnection.WindowsSession();
            Expect(session.Owns(Environment.ProcessId), "WMI identifies the check executable's owner");
            var args = AntigravityConnection.Arguments("\"C:\\Some App\\agy.exe\" --hub \"--hub-port=50001\" --csrf_token=fixture");
            Expect(Select(args).Count == 1, "Windows argument quoting");
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var endpoint = (IPEndPoint)server.LocalEndpoint;
            Expect(AntigravityTcp.Listeners(Environment.ProcessId).Contains(endpoint.Port), "native TCP listener ownership");
            using var client = new TcpClient();
            client.Connect(endpoint);
            using var peer = server.AcceptTcpClient();
            var sourcePort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
            Expect(AntigravityTcp.OwnsConnection(Environment.ProcessId, endpoint.Port, sourcePort),
                "native TCP established connection ownership");
        }
        CheckTransportAsync(hub).GetAwaiter().GetResult();
    }

    private static void CheckDesktopCard()
    {
        var now = DateTimeOffset.Parse("2026-12-31T14:42:21+09:00");
        const string heading = "Gemini Models";
        const string five = "Five Hour Limit Remaining";
        const string week = "Weekly Limit Remaining";
        var fields = new List<string> { heading };
        Expect(AntigravityCard.AppendFields("Weekly Limit Remaining 100 %", fields) &&
            AntigravityCard.AppendFields("Refreshes in 5 days, 13 hours", fields) &&
            AntigravityCard.AppendFields("Five Hour Limit Remaining100%", fields),
            "Desktop visible English labels and percentages");
        var card = AntigravityCard.Parse(fields, now);
        Expect(card?.PercentDisplay == "~100%" && card.WeeklyPercentDisplay == "~100%" &&
            card.ResetAt == null && card.Weekly?.ResetAt == now.AddHours(133) &&
            UsageStore.TrayEntriesFor([card])[0].PercentDisplay == "~100%",
            "screen estimate preserves both full windows and only the displayed weekly countdown");
        card = AntigravityCard.Parse([heading, five, "99.5%", "Resets in 3h 45m", week, "8.5%"], now);
        Expect(card?.Percent == 99.5 && card.ResetAt == now.AddMinutes(225) &&
            card.Status == UsageStatus.Critical && UsageStore.TrayEntriesFor([card])[0].PercentLeft == 8.5,
            "labels determine window identity and tray uses the smaller percentage");
        string[][] invalid =
        [
            ["Other Models", five, "100%", week, "100%"],
            [heading, five, "100%", five, "100%"],
            [heading, five, "100%", "Claude and GPT Models", week, "100%"],
            [heading, five, "100%", "52%", week, "100%"],
            [heading, week, "100%"],
            [heading, week, "100%", five, "101%"],
            [heading, five, "100%", "Refreshes in 6 hours", week, "100%"],
            [heading, five, "100%", week, "100%", "Resets in 0 minutes"],
            [heading, "Five Hour Limit Used", "1%", week, "100%"]
        ];
        foreach (var test in invalid)
            Expect(AntigravityCard.Parse(test, now) == null, "reject ambiguous, mixed, expired or invalid cards");
        Expect(!AntigravityCard.AppendFields("Other Models", []) && !AntigravityCard.AppendFields("101%", []),
            "ignore unexpected screen text");
    }

    private static async Task CheckTransportAsync(AntigravityConnection hub)
    {
        var now = DateTimeOffset.UtcNow;
        using var handler = (SocketsHttpHandler)hub.CreateHandler();
        Expect(!handler.AllowAutoRedirect && !handler.UseProxy && !handler.UseCookies && handler.ConnectCallback != null,
            "the IDE transport disables redirects, proxies and cookies and validates the socket");
        const string partial = """
            {"response":{"groups":[{"displayName":"Gemini Models","buckets":[
              {"bucketId":"gemini-5h","remainingFraction":0.1}]}]}}
            """;
        const string complete = """
            {"response":{"groups":[{"displayName":"Gemini Models","buckets":[
              {"bucketId":"gemini-5h","remainingFraction":0.5},{"bucketId":"gemini-weekly","remainingFraction":0.75}]}]}}
            """;
        var responses = new Queue<string>([partial, complete]);
        var reading = await AntigravityUsageService.ReadAsync(now, [hub, hub], _ => new FixtureHandler(responses.Dequeue()));
        Expect(reading.Percent == 50 && reading.Weekly?.PercentLeft == 75 && reading.Source == "Antigravity View Usage",
            "complete View Usage reading wins over partial results");
        const string expired = """
            {"response":{"groups":[{"displayName":"Gemini Models","buckets":[
              {"bucketId":"gemini-5h","remainingFraction":1,"resetTime":"2026-05-01T00:00:00Z"},
              {"bucketId":"gemini-weekly","remainingFraction":0.1,"resetTime":"2026-05-02T00:00:00Z"}]}]}}
            """;
        var reset = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero);
        var weekly = await AntigravityUsageService.ReadAsync(reset, [hub], _ => new FixtureHandler(expired));
        Expect(weekly.Percent == null && weekly.ResetAt == null && weekly.Weekly?.PercentLeft == 10 &&
            weekly.Status == UsageStatus.Critical && UsageStore.TrayEntriesFor([weekly])[0].PercentLeft == null,
            "an expired 5-hour window leaves a current low weekly reading visible");
        responses = new Queue<string>([expired, complete]);
        var fresh = await AntigravityUsageService.ReadAsync(reset, [hub, hub], _ => new FixtureHandler(responses.Dequeue()));
        Expect(fresh.Percent == 50 && fresh.Weekly?.PercentLeft == 75,
            "expired windows cannot block a current response from a second IDE listener");
        var low = await AntigravityUsageService.ReadAsync(now, [hub], _ => new FixtureHandler(partial));
        Expect(low.Status == UsageStatus.Critical && low.Percent == 10 && UsageStore.TrayEntriesFor([low])[0].PercentLeft == null,
            "a known low window is actionable but cannot complete the tray quota");
        const string desktop = """
            {"response":{"groups":[{"displayName":"Gemini Models","buckets":[
              {"bucketId":"gemini-weekly","window":"weekly","remainingFraction":1,"resetTime":"2027-01-05T18:42:21Z"},
              {"bucketId":"gemini-5h","window":"5h","remainingFraction":1,"resetTime":"2026-12-31T19:42:21+09:00"}]}]}}
            """;
        var observed = DateTimeOffset.Parse("2026-12-31T14:42:21+09:00");
        var v6 = AntigravityConnection.Select(42, default, false, ["--csrf-token=fixture"], [50001], ipv6: true).Single();
        var full = await AntigravityUsageService.ReadAsync(observed, [v6], _ => new FixtureHandler(desktop, ipv6: true));
        Expect(full.Percent == 100 && full.Weekly?.PercentLeft == 100 &&
            full.ResetAt == observed.AddHours(5) && full.Weekly.ResetAt == observed.AddHours(133) &&
            Format.WidgetReset(full.Weekly.ResetAt.Value, observed) == "5d 13h" &&
            UsageStore.TrayEntriesFor([full])[0].PercentDisplay == "100%", "IPv6 full response, UTC and offset reset times");
        var repeat = await AntigravityUsageService.ReadAsync(observed.AddMinutes(1), [hub], _ => new FixtureHandler(desktop));
        Expect(repeat.ResetAt == full.ResetAt && repeat.Weekly?.ResetAt == full.Weekly?.ResetAt,
            "direct reset timestamps stay fixed across polls");
        var noZone = desktop.Replace("19:42:21+09:00", "19:42:21");
        var ambiguous = await AntigravityUsageService.ReadAsync(observed, [hub], _ => new FixtureHandler(noZone));
        Expect(ambiguous.Percent == null && ambiguous.ResetAt == null && ambiguous.Weekly?.PercentLeft == 100,
            "an unzoned direct reset cannot be guessed from the local time zone");
        var unavailable = await AntigravityUsageService.ReadAsync(observed.AddMinutes(1), [], _ => throw new InvalidOperationException(),
            DiscoveryStage.NoLaunchAccess);
        Expect(unavailable.Percent == null && unavailable.Weekly?.PercentLeft == null && unavailable.UpdatedAt > full.UpdatedAt &&
            unavailable.Message?.StartsWith("AG04") == true, "later failed refresh clears previous quota");
        var invalid = await AntigravityUsageService.ReadAsync(now, [hub], _ => new FixtureHandler("fixture"));
        var offline = await AntigravityUsageService.ReadAsync(now, [hub], _ => throw new IOException("fixture"));
        var refused = await AntigravityUsageService.ReadAsync(now, [hub], _ => new FixtureHandler("fixture", HttpStatusCode.Forbidden));
        var absent = await AntigravityUsageService.ReadAsync(now, [], _ => throw new InvalidOperationException());
        Expect(refused.Message!.StartsWith("AG08") && absent.Message!.StartsWith("AG01") &&
            offline.Message!.StartsWith("AG07") && invalid.Message!.StartsWith("AG09"), "distinct safe connection diagnostics");
        foreach (var failure in new[] { refused, absent, invalid, offline, unavailable })
            Expect(failure.Status == UsageStatus.Unknown && failure.Percent == null && failure.Weekly?.PercentLeft == null &&
                failure.Message?.Contains("View Usage") == true && !failure.Message.Contains("fixture"),
                "no stale quota, diagnostic, or credential on failure");
    }

    private sealed class FixtureHandler(string body, HttpStatusCode code = HttpStatusCode.OK, bool ipv6 = false) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post ||
                request.RequestUri?.AbsoluteUri != $"http://{(ipv6 ? "[::1]" : "127.0.0.1")}:50001/exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary" ||
                request.Headers.GetValues("x-codeium-csrf-token").Single() != "fixture" ||
                request.Headers.GetValues("Connect-Protocol-Version").Single() != "1" ||
                await request.Content!.ReadAsStringAsync(cancellationToken) != """{"request":{},"forceRefresh":true}""")
                throw new InvalidOperationException();
            return new HttpResponseMessage(code) { Content = new StringContent(body) };
        }
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Antigravity check failed: " + message);
    }
}
