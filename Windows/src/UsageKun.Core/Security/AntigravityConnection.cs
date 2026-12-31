using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace UsageKun.Core;

// Fixed stages only. Never include a process name, path, exception or response in diagnostics.
internal enum DiscoveryStage { Missing, Unverified, NoListener, NoLaunchAccess, Ready, Busy, WmiFailure }

internal sealed record DesktopTarget(int ProcessId, DateTime Started, nint Window)
{
    internal bool IsCurrent() => OperatingSystem.IsWindows() && AntigravityDesktop.IsCurrent(this);
    public override string ToString() => nameof(DesktopTarget);
}

internal sealed record AntigravityDiscovery(DiscoveryStage Stage,
    IReadOnlyList<AntigravityConnection> Connections, DesktopTarget? Desktop = null);

// Never serialize, log or cache a launch credential between refreshes.
internal sealed class AntigravityConnection
{
    private static int _discovering;
    private readonly string _csrf;
    private readonly int _pid;
    private readonly DateTime _started;
    internal int Port { get; }
    private readonly bool _ipv6;
    internal string Authority => _ipv6 ? $"[::1]:{Port}" : $"127.0.0.1:{Port}";

    private AntigravityConnection(int pid, DateTime started, int port, string csrf, bool ipv6)
    {
        _pid = pid;
        _started = started;
        Port = port;
        _csrf = csrf;
        _ipv6 = ipv6;
    }

    internal void Authorize(HttpRequestMessage request) => request.Headers.Add("x-codeium-csrf-token", _csrf);

    internal HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = ConnectAsync
    };

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellation)
    {
        var address = _ipv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback;
        if (!OperatingSystem.IsWindows() || context.DnsEndPoint.Port != Port ||
            !IPAddress.TryParse(context.DnsEndPoint.Host, out var requested) || !requested.Equals(address))
            throw new IOException();
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(address, Port, cancellation);
            // A listener can disappear or change owners between discovery and connect.
            // Check the accepted socket before the HTTP stack can write any headers.
            using var server = Process.GetProcessById(_pid);
            if (socket.LocalEndPoint is not IPEndPoint local ||
                !local.Address.Equals(address) || !AntigravityTcp.OwnsConnection(_pid, Port, local.Port, _ipv6) ||
                server.StartTime.ToUniversalTime() != _started || server.HasExited)
                throw new IOException();
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static async Task<AntigravityDiscovery> DiscoverAsync()
    {
        // Keep synchronous WMI away from WPF. A stalled query must neither block
        // other providers indefinitely nor accumulate more workers on every tick.
        if (Interlocked.Exchange(ref _discovering, 1) != 0) return new(DiscoveryStage.Busy, []);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var cancellation = timeout.Token;
        try
        {
            return await Task.Run(() =>
            {
                try { return OperatingSystem.IsWindows() ? DiscoverWindows(cancellation) : new AntigravityDiscovery(DiscoveryStage.Missing, []); }
                finally { Volatile.Write(ref _discovering, 0); }
            }).WaitAsync(cancellation);
        }
        catch (OperationCanceledException) { return new(DiscoveryStage.Busy, []); }
        catch { return new(DiscoveryStage.WmiFailure, []); }
    }

    // In-process WMI avoids launching PowerShell and piping credentials through stdout.
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsSession
    {
        private readonly string _sid;
        internal dynamic Wmi { get; }

        internal WindowsSession()
        {
            using var identity = WindowsIdentity.GetCurrent();
            _sid = identity.User?.Value ?? throw new InvalidOperationException();
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
            Wmi = locator.ConnectServer(".", @"root\cimv2");
        }

        internal bool Owns(int pid)
        {
            dynamic owner = Wmi.ExecMethod($"Win32_Process.Handle=\"{pid}\"", "GetOwnerSid");
            return (uint)owner.Properties_.Item("ReturnValue").Value == 0 &&
                (string?)owner.Properties_.Item("Sid").Value == _sid;
        }
    }

    // Windows Desktop and the IDE ship different servers. Keep the name filter
    // and path checks separate so an unrelated product's language_server never qualifies.
    internal const string ServerNames =
        "(Name='agy.exe' OR Name='language_server_windows_x64.exe' OR Name='language_server.exe')";

    [SupportedOSPlatform("windows")]
    private static AntigravityDiscovery DiscoverWindows(CancellationToken cancellation)
    {
        using var current = Process.GetCurrentProcess();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(home) || string.IsNullOrEmpty(local)) return new(DiscoveryStage.Unverified, []);
        var session = new WindowsSession();
        var query = "SELECT ProcessId, ParentProcessId, ExecutablePath FROM Win32_Process " +
            $"WHERE SessionId={current.SessionId} AND {ServerNames}";
        var result = new List<AntigravityConnection>();
        var desktopResults = new List<AntigravityConnection>();
        DesktopTarget? desktop = null;
        var stage = DiscoveryStage.Missing;
        void Reached(DiscoveryStage value)
        {
            if (value > stage) stage = value;
        }

        foreach (dynamic candidate in session.Wmi.ExecQuery(query))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                int pid = (int)candidate.Properties_.Item("ProcessId").Value;
                string? path = candidate.Properties_.Item("ExecutablePath").Value;
                if (path == null || !IsServer(path, home, local)) continue;
                Reached(DiscoveryStage.Unverified);
                using var server = Process.GetProcessById(pid);
                var started = server.StartTime.ToUniversalTime();
                if (!session.Owns(pid) || server.SessionId != current.SessionId ||
                    !path.Equals(server.MainModule?.FileName, StringComparison.OrdinalIgnoreCase)) continue;

                int parentId = (int)candidate.Properties_.Item("ParentProcessId").Value;
                bool hub = IsHub(path, home);
                bool app = IsDesktopServer(path, local);
                if (hub || app)
                {
                    using var parent = Process.GetProcessById(parentId);
                    var parentStarted = parent.StartTime.ToUniversalTime();
                    if (parent.SessionId != current.SessionId || parentStarted > started ||
                        !session.Owns(parentId) || parent.HasExited) continue;
                    string? parentPath = parent.MainModule?.FileName;
                    if (app)
                    {
                        if (!IsDesktopParent(parentPath, local) || server.HasExited) continue;
                        if (desktop != null && desktop.ProcessId != parentId)
                            return new(DiscoveryStage.Unverified, []);
                        desktop = new(parentId, parentStarted, parent.MainWindowHandle);
                    }
                    else if (!IsIde(parentPath)) continue;
                }

                Reached(DiscoveryStage.NoListener);
                var v4 = AntigravityTcp.Listeners(pid);
                var v6 = Socket.OSSupportsIPv6 ? AntigravityTcp.Listeners(pid, ipv6: true) : [];
                if ((v4.Count == 0 && v6.Count == 0) || cancellation.IsCancellationRequested || server.HasExited) continue;
                Reached(DiscoveryStage.NoLaunchAccess);
                // Only a verified server's existing launch arguments are eligible.
                // Never read private process memory, the environment or a credential store.
                dynamic details = session.Wmi.Get($"Win32_Process.Handle=\"{pid}\"");
                if (parentId != (int)details.Properties_.Item("ParentProcessId").Value ||
                    !path.Equals((string?)details.Properties_.Item("ExecutablePath").Value, StringComparison.OrdinalIgnoreCase))
                    continue;
                string? command = details.Properties_.Item("CommandLine").Value;
                if (string.IsNullOrWhiteSpace(command) || server.HasExited) continue;
                var args = Arguments(command);
                var destination = app ? desktopResults : result;
                destination.AddRange(Select(pid, started, hub, args, v4));
                destination.AddRange(Select(pid, started, hub, args, v6, ipv6: true));
            }
            catch
            {
                // A process can exit or become inaccessible at any stage.
            }
        }
        // Never combine a Desktop account with a separate IDE account.
        var selected = (desktop == null ? result : desktopResults)
            .OrderByDescending(connection => connection._started).Take(8).ToArray();
        return new(selected.Length > 0 ? DiscoveryStage.Ready : stage, selected, desktop);
    }

    internal static bool IsHub(string path, string home) =>
        path.Equals(home + @"\.gemini\bin\agy.exe", StringComparison.OrdinalIgnoreCase);

    internal static bool IsDesktopServer(string path, string local) =>
        local.Length > 0 && path.Equals(local + @"\Programs\antigravity\resources\bin\language_server.exe",
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsDesktopParent(string? path, string local) =>
        local.Length > 0 && string.Equals(path, local + @"\Programs\antigravity\Antigravity.exe",
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsServer(string path, string home, string? local = null) =>
        IsDesktopServer(path, local ?? home + @"\AppData\Local") || IsHub(path, home) ||
        path.EndsWith(@"\resources\app\extensions\antigravity\bin\language_server_windows_x64.exe",
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsIde(string? path)
    {
        if (path == null || path.LastIndexOf('\\') <= 0) return false;
        int separator = path.LastIndexOf('\\');
        string directory = path[..separator];
        string executable = path[(separator + 1)..];
        return (directory.EndsWith(@"\Antigravity IDE", StringComparison.OrdinalIgnoreCase) ||
                directory.EndsWith(@"\Antigravity", StringComparison.OrdinalIgnoreCase)) &&
               (executable.Equals("Antigravity IDE.exe", StringComparison.OrdinalIgnoreCase) ||
                executable.Equals("Antigravity.exe", StringComparison.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<AntigravityConnection> Select(int pid, DateTime started, bool hub,
        string[] arguments, IReadOnlyCollection<int> listeners, bool ipv6 = false)
    {
        if (pid <= 0 || arguments.Contains("--")) return [];
        var token = Flag("--csrf_token", "--csrf-token");
        if (token is not { Length: > 0 and <= 256 } ||
            !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) return [];
        if (hub)
        {
            if (arguments.Count(argument => argument == "--hub") != 1 ||
                arguments.Any(argument => argument.StartsWith("--hub=", StringComparison.Ordinal)) ||
                !int.TryParse(Flag("--hub-port"), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
                port is < 1 or > 65535 || !listeners.Contains(port)) return [];
            return [new(pid, started, port, token, ipv6)];
        }
        return listeners.Where(p => p is > 0 and <= 65535).Distinct().Order().Take(4)
            .Select(p => new AntigravityConnection(pid, started, p, token, ipv6)).ToArray();

        string? Flag(params string[] names)
        {
            string? value = null;
            for (int i = 0; i < arguments.Length; i++)
            {
                if (names.Contains(arguments[i]))
                {
                    if (value != null || i + 1 >= arguments.Length ||
                        arguments[i + 1].StartsWith("--", StringComparison.Ordinal)) return null;
                    value = arguments[++i];
                }
                else if (names.FirstOrDefault(name => arguments[i].StartsWith(name + "=", StringComparison.Ordinal)) is { } name)
                {
                    if (value != null) return null;
                    value = arguments[i][(name.Length + 1)..];
                }
            }
            return value;
        }
    }

    // Use Windows' own quoting rules. A flag embedded in another argument is not a flag.
    [SupportedOSPlatform("windows")]
    internal static string[] Arguments(string command)
    {
        var argv = CommandLineToArgvW(command, out var count);
        if (argv == 0) return [];
        try
        {
            if (count is <= 1 or > 1024) return [];
            var result = new string[count - 1];
            for (int i = 1; i < count; i++)
                result[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? "";
            return result;
        }
        finally { LocalFree(argv); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CommandLineToArgvW(string command, out int count);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint LocalFree(nint memory);
}
