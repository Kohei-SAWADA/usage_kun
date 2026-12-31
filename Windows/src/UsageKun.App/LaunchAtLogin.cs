using System.IO;
using Microsoft.Win32;
using UsageKun.Core;

namespace UsageKun.App;

/// One per-user Run value. Never changes StartupApproved or requests elevation.
internal static class LaunchAtLogin
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovalKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "usage_kun";
    public static string? LastError { get; private set; }

    private static bool Blocked()
    {
        using var approval = Registry.CurrentUser.OpenSubKey(ApprovalKeyPath);
        return approval?.GetValue(ValueName) is byte[] { Length: > 0 } bytes && bytes[0] != 0 && bytes[0] != 2;
    }

    // Never called at startup. The normal Settings window invokes this only
    // after an explicit checkbox change has been successfully saved.
    public static void Apply(bool enabled)
    {
        LastError = null;
        try
        {
            using var read = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            var current = read?.GetValue(ValueName) as string;
            var executable = Environment.ProcessPath;
            if (executable == null || !Path.GetFileName(executable).Equals("UsageKun.exe", StringComparison.OrdinalIgnoreCase))
            {
                LastError = "Start UsageKun.exe from its permanent installation folder."; return;
            }
            var command = $"\"{executable}\"";
            var action = LoginStartupPolicy.Decide(true, true, enabled,
                current != null, Blocked(), current != null && current != command, explicitChange: true);
            if (action == LoginStartupAction.None) return;
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) { LastError = "Windows blocked access to the startup entry."; return; }
            if (action == LoginStartupAction.Remove) key.DeleteValue(ValueName, throwOnMissingValue: false);
            else if (current != command) key.SetValue(ValueName, command);
        }
        catch { LastError = "Windows could not update startup. Check Settings > Apps > Startup or your organization policy."; }
    }

    public static string StatusMessage()
    {
        if (LastError != null) return LastError;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            var entry = key?.GetValue(ValueName) as string;
            if (entry == null) return "Disabled: no Windows startup entry.";
            if (Blocked()) return "Disabled by Windows. Enable usage_kun in Settings > Apps > Startup.";
            if (entry != $"\"{Environment.ProcessPath}\"") return "Startup points to another location. Toggle Start with Windows to update it.";
            return "Enabled in Windows startup.";
        }
        catch { return "Windows startup status is unavailable (access denied or policy)."; }
    }
}
