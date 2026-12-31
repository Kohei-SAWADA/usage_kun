# usage_kun for Windows

## Current Windows release

**[Download Windows x64 v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip)** for Windows 10 or 11 on an Intel or AMD x64 PC. The ZIP contains one executable with .NET 10, WPF and native SQLite included. No installer, administrator rights or separate .NET installation is required. Windows ARM is unsupported.

[Release notes](release-notes-v0.4.11.md) · [Checksums](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/SHA256SUMS.txt) · [Build record](windows-build-v0.4.11.json) · [macOS v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11)

## Download and install

1. Check **Settings > System > About > System type** for an x64-based processor.
2. Download **UsageKun-Windows-x64.zip**. Windows may warn about the unsigned executable. Verify the download before opening it. In PowerShell, run `Get-FileHash .\UsageKun-Windows-x64.zip -Algorithm SHA256` in the download folder and compare the result with the published checksum.
3. Right-click the ZIP, select **Extract All…** and run `UsageKun.exe` from the extracted folder. The icon can appear in the system tray overflow.
4. Open **Settings…** from the tray. Choose the providers to show and the sources to read. Choose **Start sync** when ready. Use **Refresh now** for an immediate update.

To explore without using an account, open PowerShell in the extracted folder and run `.\UsageKun.exe --preview`. Preview uses temporary settings and fictional data. Choose **Quit usage_kun TEST DATA** to close it.

## Update an existing install

Updates are manual. Settings are stored separately in `%APPDATA%\usage_kun\config.json`. Existing sync approval and disabled sources carry over. **If you previously approved sync and enabled both Antigravity options, the new version can run the official CLI as soon as you launch it.** To prevent this, disable Antigravity in the old version and save before updating.

1. Right-click the tray icon and select **Quit usage_kun**. A second normal instance exits when the first is still running.
2. Extract the new ZIP into a clean folder. Replace the old executable with the extracted `UsageKun.exe`. Keeping the same path preserves existing shortcuts.
3. Launch the new executable. If you moved it, update your shortcuts. To change an existing startup path, turn **Start with Windows** off, save, then turn it back on and save again.

## Sign in and sync

Sign in to the desired CLI on the same Windows user account. On a fresh profile, four sync sources are preselected, but source access waits for explicit approval. **Save** stores preferences. **Start sync** saves the choices and approves sync. Only visible providers with enabled sources refresh. A failed save pauses sync for the session. Resolve the error and save again, since a restart can reload the last saved approval.

- **Claude usage sync** and **Codex usage sync** use existing Windows CLI sign-ins. When Codex sync fails, its percentage stays unknown. Claude can show an [estimate from the previous reading](#when-claude-sync-fails).
- For local data, enable **Local CLI logs (.codex / .claude)** and turn off official sync for that provider. Claude logs supply token totals and estimated cost. Only official sync supplies Claude subscription quota. Local Codex limits may reflect another account or miss usage on other devices.
- Antigravity is hidden by default. For Gemini quota, select both **Show Antigravity** and **Read quota from the official Antigravity CLI**.

### When Claude sync fails

A rate limit, connectivity problem or expired sign-in can interrupt an update. The meter marks the previous Claude reading with `~` and **ESTIMATE** for up to 30 minutes from its original timestamp. Hover over the card to check that time and the reason. The estimate omits later activity, so the actual balance may be lower.

The previous reading is unavailable after either reported reset, if the sign-in changes or cannot be read, or if no successful reading exists in this session. In those cases the meter shows `--%`. For HTTP 429, wait for a scheduled refresh. For an expired sign-in, open Claude Code on Windows and sign in if needed. The next successful sync removes the estimate marker.

### Antigravity on Windows

This optional source requires a separate signed-in installation of the supported official Antigravity CLI, Windows x64 1.6.7. The IDE can stay closed. usage_kun verifies the location and SHA-512 of `%LOCALAPPDATA%\agy\bin\agy.exe`, checks `agy login --status` and runs `agy usage --json` only after a successful status check. A newer or modified executable will fail verification. The CLI may contact Google, refresh its own session and write its own logs or cache. See [Privacy](../PRIVACY.md) and [provider details](providers.md).

| Code | What to check |
| --- | --- |
| Q01 | Check sync approval, provider visibility and the CLI option. |
| Q02–Q04 | Check the install location and supported build. An unknown executable is rejected. |
| Q05 | Confirm sign-in through the official CLI. |
| Q06 | A request was busy, cancelled or timed out. Wait for it to finish, then refresh. The timeout is 45 seconds. |
| Q07–Q08 | The response could not be read or the CLI failed. Check CLI availability and retry. |

Report only the diagnostic code and app version. Keep CLI output, account identifiers and logs private.

## Reading the meter

Percentages show **remaining** quota. For example, 5% used means 95% left. Codex labels reflect the reported window duration, including **5H** and **1W**. A tilde marks a local reading or a Claude estimate. Codex quota covers Codex usage, separate from ChatGPT chat limits or API billing.

Expired readings become unknown until a new value arrives. Local Codex events at least 30 minutes old, more than five minutes in the future or missing a usable timestamp are ignored. The Antigravity tray indicator shows the lower of the five-hour and weekly readings when both are known. An incomplete or stale pair cannot supply a combined value. A reset alone never implies a full refill.

## Settings and startup

Drag the floating meter to reposition it. **Always on top** is off by default. **Start with Windows** updates the current user's `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` registration when you change the option and save. **Cancel** discards pending changes.

## Build and check

Developers need the .NET 10 SDK specified by `global.json`. Run these commands from the repository root or the extracted Windows source ZIP. The WPF check runs on Windows. The core checks also run on macOS and Linux. The packaging script requires PowerShell 7.

```powershell
dotnet build Windows/UsageKun.Windows.sln -c Release
dotnet run --project Windows/tests/UsageKun.Core.Check -c Release --no-build
dotnet run --project Windows/tests/UsageKun.UI.Check -c Release --no-build
pwsh ./Scripts/package_windows.ps1 -Runtime win-x64
```

Packaging runs core checks, verifies both bundled frameworks and the single executable, and creates the ZIP and its SHA-256 sidecar. On Windows it also checks that the executable starts and rejects an invalid argument before loading any profile. The [build record](windows-build-v0.4.11.json) distinguishes the verified release file from subsequent builds.
