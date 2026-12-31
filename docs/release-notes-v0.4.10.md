# v0.4.10 — Windows x64 with bundled .NET 10

**[Download UsageKun-Windows-x64.zip](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.10/UsageKun-Windows-x64.zip)** · [Windows guide](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.10/docs/windows.md) · [日本語の手順](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.10/README.ja.md)

On an Intel or AMD x64 PC running Windows 10 or 11, select **Extract All…** and run `UsageKun.exe`. The ZIP contains one executable with the .NET 10 desktop runtime and SQLite included. No separate .NET installation is required. The executable is unsigned. Windows ARM is unsupported.

## What's new since Windows v0.4.7

- The stable Windows build now bundles .NET 10.0.16 and WPF. Both the app and core are version 0.4.10.
- Try the floating meter and tray without signing in. Run `.\UsageKun.exe --preview` in PowerShell for a temporary session with fictional readings.
- Optional Gemini quota now comes from the official Antigravity CLI. The IDE can stay closed. Both five-hour and weekly readings must be available for the combined tray value. Failed or expired readings clear to unknown.
- Changes to **Start with Windows** take effect when you change the checkbox and save. Simply starting the app leaves startup registration alone.

## Updating and syncing

Quit the old instance from the tray before replacing `UsageKun.exe`. Your saved settings and sync approval carry over. **If you previously enabled Antigravity display and quota reads and approved sync, the app can invoke the CLI on first launch after the update.** Disable unwanted sources and save in the old version before upgrading.

On a fresh install, open **Settings…**, review the sources and choose **Start sync**. **Save** alone leaves initial sync paused. Claude and Codex official sync use your existing Windows CLI sign-ins.

Antigravity is hidden by default. It requires the separately installed, signed-in official x64 CLI 1.6.7 at `%LOCALAPPDATA%\agy\bin\agy.exe`. usage_kun verifies the executable before checking session status and requesting quota. Other builds leave the reading unknown. The CLI may contact Google and manage its own session and logs. [Privacy details](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.10/PRIVACY.md)

## Verification

The SHA-256 of **UsageKun-Windows-x64.zip** is

```text
1f81641af6021c3923e77281595fc59aece71460d514497b874deae351e237cf
```

The packaged executable was checked in a Windows 11 VM under x64 emulation. The self-contained core check, 154 isolated WPF checks and preview meter, tray refresh and quit checks passed. These checks used synthetic data. Live provider sync and sign-in startup were outside this validation.

[Windows source archive](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.10/UsageKun-Windows-source-v0.4.10.zip) · [Checksums](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.10/SHA256SUMS.txt) · [Build record](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.10/docs/windows-build-v0.4.10.json)

This release updates Windows only. [Download macOS v0.4.9 for Apple Silicon](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.9).
