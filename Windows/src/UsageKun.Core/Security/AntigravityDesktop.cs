using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsageKun.Core;

internal enum DesktopStatus { Missing, Unverified, NoWindow, Ambiguous, Ready, Failed }
internal sealed record DesktopSearch(DesktopStatus Status, IReadOnlyList<DesktopTarget> Windows);

// Desktop can show Usage even when no local RPC is available. Discovery uses
// process and window metadata only. No titles or window content are requested.
internal static class AntigravityDesktop
{
    internal const int WindowLimit = 8;
    private const uint QueryLimitedInformation = 0x1000;

    internal static DesktopSearch Find(CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return new(DesktopStatus.Failed, []);
        if (!OperatingSystem.IsWindows()) return new(DesktopStatus.Missing, []);
        try
        {
            var processes = Process.GetProcessesByName("Antigravity");
            try
            {
                if (processes.Length == 0) return new(DesktopStatus.Missing, []);
                using var current = Process.GetCurrentProcess();
                var session = new AntigravityConnection.WindowsSession();
                var windows = new List<DesktopTarget>();
                bool verified = false;
                foreach (var process in processes)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int pid = process.Id;
                    using var handle = OpenProcess(QueryLimitedInformation, false, pid);
                    if (!Verify(handle, pid, current.SessionId, session, out var started)) continue;
                    verified = true;

                    // EnumThreadWindows includes owned top-level dialogs. MainWindowHandle
                    // alone can miss a separate Settings window in the same process.
                    foreach (ProcessThread thread in process.Threads)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        uint threadId = (uint)thread.Id;
                        EnumThreadWindows(threadId, (window, _) =>
                        {
                            if (cancellation.IsCancellationRequested) return false;
                            if (Eligible(window, pid, threadId))
                            {
                                var target = new DesktopTarget(pid, started, window);
                                if (!windows.Contains(target)) windows.Add(target);
                            }
                            return windows.Count <= WindowLimit;
                        }, 0);
                        if (windows.Count > WindowLimit) return new(DesktopStatus.Ambiguous, []);
                    }
                    // Keep the process handle open during enumeration. An exit
                    // invalidates all of its targets before any content is read.
                    if (!Running(handle)) windows.RemoveAll(target => target.ProcessId == pid);
                }
                cancellation.ThrowIfCancellationRequested();
                windows.RemoveAll(target => !Eligible(target.Window, target.ProcessId));
                return Select(verified, windows);
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }
        catch { return new(DesktopStatus.Failed, []); }
    }

    internal static DesktopSearch Select(bool verified, IReadOnlyList<DesktopTarget> windows)
    {
        if (!verified) return new(DesktopStatus.Unverified, []);
        if (windows.Count == 0) return new(DesktopStatus.NoWindow, []);
        var first = windows[0];
        if (first.ProcessId <= 0 || first.Started == default || windows.Any(target => target.Window == 0))
            return new(DesktopStatus.Unverified, []);
        if (windows.Count > WindowLimit || windows.Any(target =>
                target.ProcessId != first.ProcessId || target.Started != first.Started))
            return new(DesktopStatus.Ambiguous, []);
        return new(DesktopStatus.Ready, windows.ToArray());
    }

    // Revalidate before and after the caller reads a card. A numeric HWND or
    // PID alone can be reused after a Desktop restart.
    internal static bool IsCurrent(DesktopTarget target)
    {
        if (!OperatingSystem.IsWindows() || target.ProcessId <= 0 || target.Window == 0 ||
            target.Started == default) return false;
        try
        {
            using var current = Process.GetCurrentProcess();
            using var handle = OpenProcess(QueryLimitedInformation, false, target.ProcessId);
            return Eligible(target.Window, target.ProcessId) &&
                Verify(handle, target.ProcessId, current.SessionId, new AntigravityConnection.WindowsSession(),
                    out var started) && started == target.Started &&
                Eligible(target.Window, target.ProcessId) && Running(handle);
        }
        catch { return false; }
    }

    [SupportedOSPlatform("windows")]
    private static bool Verify(SafeProcessHandle handle, int pid, int currentSession,
        AntigravityConnection.WindowsSession session, out DateTime started)
    {
        started = default;
        if (handle.IsInvalid || !ProcessIdToSessionId(pid, out var sessionId) || sessionId != currentSession ||
            !GetProcessTimes(handle, out long created, out _, out _, out _) || created <= 0) return false;
        // Query the image path without walking modules or requesting VM_READ.
        var image = new StringBuilder(1024);
        int length = image.Capacity;
        if (!QueryFullProcessImageNameW(handle, 0, image, ref length) ||
            !AntigravityConnection.IsDesktopParent(image.ToString(),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) ||
            !session.Owns(pid) || !Running(handle)) return false;
        started = DateTime.FromFileTimeUtc(created);
        return true;
    }

    private static bool Running(SafeProcessHandle handle) =>
        GetExitCodeProcess(handle, out uint status) && status == 259; // STILL_ACTIVE

    private static bool Eligible(nint window, int pid, uint threadId = 0)
    {
        const uint root = 2; // GA_ROOT preserves the owned Settings window.
        const uint cloaked = 14; // DWMWA_CLOAKED includes windows on hidden virtual desktops.
        var thread = GetWindowThreadProcessId(window, out int owner);
        return thread != 0 && owner == pid && (threadId == 0 || thread == threadId) &&
            GetAncestor(window, root) == window && IsWindowVisible(window) && !IsIconic(window) &&
            DwmGetWindowAttribute(window, cloaked, out int hidden, sizeof(int)) == 0 && hidden == 0 &&
            GetWindowThreadProcessId(window, out owner) == thread && owner == pid;
    }

    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool EnumThreadWindows(uint threadId, WindowCallback callback, nint parameter);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetWindowThreadProcessId(nint window, out int pid);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool IsIconic(nint window);
    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);
    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int pid);
    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool ProcessIdToSessionId(int pid, out int session);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags,
        StringBuilder image, ref int length);
    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created,
        out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint status);
}
