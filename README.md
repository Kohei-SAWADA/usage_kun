# usage-kun

<p align="right">
  <strong>English</strong> |
  <a href="README.ja.md">日本語</a>
</p>

**Monitor Claude Code, Codex & Gemini Usage at a Glance.**

Keep remaining quota and reset times in view from your macOS menu bar or Windows x64 tray. Optional Gemini readings come from Antigravity.

**[Download for macOS (Apple Silicon)](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip)** · **[Download for Windows x64](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip)** · [Setup guide](#quick-start) · [GIF demo](#demo)

macOS 14+; Windows 10/11 on Intel/AMD x64. Windows ARM is unsupported. The macOS app is ad-hoc signed and not notarized; the Windows app is unsigned.

**[New in v0.4.11](docs/release-notes-v0.4.11.md)** · If Claude sync fails, the meter can use the last valid reading and mark the estimate with `~`. [How to read the estimate](#when-claude-sync-fails)

## Demo

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/demo.gif" alt="Sample quotas and display options in the Usage and Settings tabs on macOS" width="336">
  <br>
  <em>macOS v0.4.9 · Usage and Settings with fictional data.</em>
</p>

## At a glance

- Compact menu bar / system-tray readings and desktop meters.
- Claude Code and Codex usage, with duration-aware quota labels and reset times.
- Choose which providers to display. Add Gemini with the Antigravity IDE on macOS or the official Antigravity CLI on Windows.

[Full features](#features) · [Data sources](#data-sources) · [Privacy](#privacy-model)

<p align="center">
  <img src="assets/usage-kun-thumbnail.png" alt="usage-kun thumbnail showing an AI usage meter for Codex, Claude and Gemini">
</p>

<p align="center">
  <img src="assets/usage-kun-icon.png" alt="Usage Kun app icon" width="160">
</p>



usage-kun is a small, privacy-first macOS menu bar and Windows system-tray app for keeping Codex, Claude, and optional Gemini (Antigravity) usage visible while you work.

macOS reads local CLI logs by default. On a fresh Windows install, sync stays paused until you choose **Start sync**. Both platforms can use your existing Claude Code and Codex CLI sign-ins to fetch official quotas. Codex labels follow the actual limit duration, including five-hour and weekly limits.

Gemini readings cover Antigravity quota only. Gemini app usage and API billing are outside the scope of this meter. [Refresh Antigravity](#refresh-antigravity) if a reading is missing.

This project is not affiliated with, endorsed by, or sponsored by OpenAI, Anthropic, or any other provider.

## Downloads

| Platform | App ZIP | SHA-256 |
| --- | --- | --- |
| Windows 10/11 x64 (Intel / AMD) | [UsageKun-Windows-x64.zip · v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip) | [Checksum](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip.sha256) |
| macOS 14+ (Apple Silicon) | [UsageKun-macOS.zip · v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip) | [Checksum](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) |

**Windows v0.4.11 includes the .NET 10 desktop runtime.** Extract the ZIP and run `UsageKun.exe`. No installer, SDK or separate .NET download is required. GitHub’s **Code > Download ZIP** and **Source code** archives are for developers.

[Install on Windows](#install-on-windows) · [Update Windows](#if-you-used-the-release-zip-windows) · [Install on macOS](#install-from-the-release-zip) · [Enable Gemini](#enable-gemini-antigravity)

[macOS & Windows v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11) · [Release notes](docs/release-notes-v0.4.11.md) · [Windows guide](docs/windows.md) · [Windows source ZIP](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-source-v0.4.11.zip) · [Windows build record](docs/windows-build-v0.4.11.json)

## Screenshots

usage-kun is designed to stay visible without becoming a dashboard. Click the menu bar icon in the top-right of macOS to open the popover, keep the pinned home meter at the top-left of the desktop, and use Settings to choose which of Codex, Claude, and Gemini (Antigravity) to show.

<p align="center">
  <strong>macOS v0.4.9 · Sample screens</strong><br>
  <img src="assets/screenshots/macos-v0.4.9/usage.png" alt="Popover showing sample Codex and Claude quotas with reset countdowns" width="400">
</p>

<p align="center">
  <em>Menu bar popover opened from the top-right macOS icon.</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/single-provider.png" alt="Pinned desktop meter with only Codex enabled" width="312">
  <img src="assets/screenshots/macos-v0.4.9/desktop.png" alt="Pinned desktop meter showing Codex, Claude Code and Antigravity with sample data" width="312">
</p>

<p align="center">
  <em>Pinned home meter at the top-left of the desktop.</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/providers.png" alt="Settings tab with Codex, Claude and Antigravity checkboxes" width="364">
  <img src="assets/screenshots/macos-v0.4.9/meter.png" alt="Meter settings for login, pinning, menu numbers, notifications and refresh interval" width="364">
</p>

<p align="center">
  <em>Choose which providers to show, adjust the meter and configure notifications on macOS.</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/five-hour.png" alt="Codex 5h heading and one five-hour card" width="352">
  <img src="assets/screenshots/macos-v0.4.9/weekly.png" alt="Codex 1w heading and one weekly card" width="352">
  <br>
  <em>Codex on macOS · A five-hour limit and a weekly limit shown separately.</em>
</p>

## Features

- Native macOS menu bar app built with SwiftPM, AppKit, and SwiftUI, and native Windows system-tray app built with .NET 10 and WPF
- Compact macOS menu bar popover and Windows tray controls
- Optional pinned desktop widget on macOS and draggable floating meter on Windows
- Duration-aware Codex quota labels, including weekly-only plans, plus Claude Code quota bars
- Optional Gemini quota and reset times from the Antigravity IDE on macOS or the official CLI on Windows
- Per-provider checkboxes for Claude, Codex, and Gemini (Antigravity)
- Local-log usage estimates on macOS; fresh recorded Codex quota on Windows, with unknown values when quota cannot be established
- Optional official usage sync for Claude Code and Codex CLI sign-ins
- Low-usage and reset notifications for the packaged macOS app
- Read-only reuse of Claude and Codex sign-ins without storing, refreshing or logging tokens
- No telemetry and no bundled analytics

## Requirements

- macOS 14 or newer (Apple Silicon release ZIP), or Windows 10/11 (Intel / AMD, x64 only)
- Intel Mac users can build from source.
- For official Claude / Codex sync: an existing CLI sign-in on the same OS where usage-kun runs
- Optional Gemini readings require a signed-in Antigravity IDE on macOS or the [supported Antigravity CLI](#enable-gemini-antigravity) on Windows.
- Source builds require Swift 6 or newer and Xcode Command Line Tools on macOS or .NET 10 SDK (release build 10.0.405) for Windows.

## Quick Start

### Install From The Release ZIP

On macOS:

1. Download `UsageKun-macOS.zip` and its [checksum](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) from the [v0.4.11 release](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11). In that folder, run `shasum -a 256 -c UsageKun-macOS.zip.sha256` and check for `OK`.
2. Unzip it and move `UsageKun.app` to `/Applications` (or anywhere you like).
3. Open `UsageKun.app`.
4. To use official quotas, sign in to Claude Code or Codex on this Mac, then enable **Claude official usage** or **Codex official usage** under **Settings > Official usage**. For Gemini, see [Enable Gemini (Antigravity)](#enable-gemini-antigravity).

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/first-launch.png" alt="First-launch prompt offering Use official sync or Keep estimates when sign-ins are detected" width="364">
  <img src="assets/screenshots/macos-v0.4.9/official-usage.png" alt="Sample Official usage settings for Codex and Claude Code" width="364">
  <br>
  <em>Mac setup · First-launch choices and the Official usage controls in Settings.</em>
</p>

### First Launch: "Apple could not verify UsageKun is free of malware"

On first launch, macOS blocks the app with a dialog like:

> Apple could not verify "UsageKun" is free of malware that may harm your Mac or compromise your privacy.

**This is expected and does not mean the download is broken.** The app is signed but not notarized by Apple (notarization requires a paid Apple Developer account), so macOS cannot vouch for it automatically. You only need to approve it once:

1. In the warning dialog, click **Done** (do NOT click "Move to Trash").
2. Open **System Settings** > **Privacy & Security**.
3. Scroll down to the **Security** section. You will see a message saying "UsageKun" was blocked.
4. Click **Open Anyway** next to that message.
5. In the confirmation dialog, click **Open Anyway** again and authenticate with Touch ID or your password.

The app opens normally from then on; the warning does not come back until you download a new version.

Alternatively, you can clear the quarantine flag from Terminal instead (same effect, no dialogs):

```sh
xattr -d com.apple.quarantine /Applications/UsageKun.app
```

If you prefer not to trust a downloaded binary at all, build it yourself from source below — the result is identical and needs no Gatekeeper approval.

### Troubleshooting: macOS menu-bar item missing after launch

If `usage` does not appear in the menu bar at the top of the screen after opening `UsageKun.app`, it may be hidden by a crowded menu bar even though the app is running. Check the following in order:

**1. Check that it is running:** Open Activity Monitor and search for `usage_kun`. If it is not listed, open `UsageKun.app` again. If the process still does not appear, the problem may be something other than menu-bar crowding.

**2. Make room in the menu bar:** In System Settings, open Menu Bar and temporarily turn off the display of unneeded items. For example, hide Spotlight, Wi-Fi, Battery, and Text Input, then check whether `usage` appears. The names and locations of these settings can differ by macOS version.

**3. Reposition it:** Once `usage` appears, hold the Command key and drag `usage` toward the right side of the menu bar to a visible position.

**4. Restore and check:** Restore the items you temporarily hid to their previous settings and check that `usage` is still visible. Click `usage` to make sure the usage view opens.

### Install On Windows

1. Open Windows **Settings > System > About** and check **System type**. An Intel / AMD PC with an x64-based processor is required. Windows ARM is unsupported, including Windows running on an Apple Silicon Mac.
2. Download [UsageKun-Windows-x64.zip](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip).
3. To verify the download, run `Get-FileHash .\UsageKun-Windows-x64.zip -Algorithm SHA256` in PowerShell in the download folder. Compare the hash with the [checksum](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip.sha256) before opening the archive.
4. Right-click the ZIP and choose **Extract All...**. Keep the files together and double-click `UsageKun.exe` in the extracted folder. Look for the tray icon near the clock or under hidden icons.
5. For official quotas, sign in to Claude Code or Codex CLI **in Windows** under the same user account. A Windows VM cannot reuse sign-ins from the Mac host.
6. Right-click the tray icon and open **Settings...**. Choose the services under **Providers** and review **Sync sources**. All four sources are initially checked. Clear any you do not want, then select **Start sync** to authorize the selected reads and requests. **Save** alone keeps a paused sync paused.
7. Choose **Refresh now** from the tray menu to update the meter. To change login startup, toggle **Behavior > Start with Windows** and click **Save**.

See the [Windows guide](docs/windows.md) for more setup details and platform limitations.

### Enable Gemini (Antigravity)

Antigravity is hidden by default. You never need to enter a token in usage-kun.

**macOS** — Sign in to the standalone Antigravity IDE and keep it open. Enable **Settings > Providers > Antigravity** in usage-kun. The change saves automatically.

**Windows** — Sign in to the official Antigravity CLI under the same Windows user. v0.4.11 accepts only the verified Windows x64 `agy.exe` 1.6.7 at `%LOCALAPPDATA%\agy\bin\agy.exe`. usage-kun checks the executable’s SHA-512 hash before running it. The CLI is a separate, optional download. You can leave the IDE closed.

1. Select **Providers > Show Antigravity** and **Sync sources > Read quota from the official Antigravity CLI**.
2. Review the other selected sources. Click **Start sync** if paused or **Save** if sync is already approved.

#### Refresh Antigravity

- **macOS** — Click **Refresh** (↻) to the left of the gear in the desktop meter. If either the five-hour or weekly reading is missing, open **View Usage** or **Models & Usage** in the signed-in IDE, check **Gemini Models** and refresh usage-kun again.
- **Windows** — Choose **Refresh now** from the tray. If the reading is missing, check the CLI version, location and sign-in. Windows uses `agy login --status` and `agy usage --json` without an IDE fallback.

A `?` in the Mac menu bar can also indicate another enabled provider has no reading. Unknown quota does not mean 0% remaining.

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/antigravity.png" alt="Antigravity with sample five-hour and weekly limits and reset times" width="352">
  <img src="assets/screenshots/macos-v0.4.9/antigravity-unknown.png" alt="Antigravity displaying Unknown with a reminder to check View Usage" width="352">
  <br>
  <em>Antigravity on macOS · Sample readings and the Unknown state when both limits are missing.</em>
</p>

### Run From Source

To build the published macOS version, use the [v0.4.11 source tree](https://github.com/Kohei-SAWADA/usage_kun/tree/v0.4.11). From its root, run

```sh
swift run UsageKun
```

Build the app bundle:

```sh
./Scripts/package_app.sh
open UsageKun.app
```

Run the lightweight core check:

```sh
swift build
swift run UsageKunCoreCheck
```

This repository includes `UsageKunCoreCheck` because some Command Line Tools only environments do not provide a working `XCTest` or Swift Testing setup.

To inspect the local Claude 5-hour estimate and calibration details:

```sh
swift run UsageKunCoreCheck --claude-estimate
```

For Windows source builds and checks, see [Windows: Build and check](docs/windows.md#build-and-check).

## Updating An Existing Install

Updates are installed manually; the app does not download or install them automatically. Your settings and calibration data are stored separately from the app, so no settings export or migration is needed. On macOS, keep `~/.codex`, `~/.claude`, `~/.claude.json`, and `~/Library/Application Support/usage_kun`. On Windows, keep `%USERPROFILE%\.codex`, `%USERPROFILE%\.claude`, `%USERPROFILE%\.claude.json`, and `%APPDATA%\usage_kun`. These contain the existing CLI sign-in/log data, plan information, and app preferences used after updating.

### If You Installed From Git

On macOS, from the repository directory you already cloned:

```sh
cd usage_kun
git pull
./Scripts/package_app.sh
open UsageKun.app
```

`package_app.sh` rebuilds the release executable, stops a running `UsageKun` process if one is active, and replaces the local `UsageKun.app` bundle.

### If You Used GitHub Download ZIP

On macOS, download the latest source ZIP from GitHub, unzip it, open Terminal in the unzipped `usage_kun` folder, and run:

```sh
./Scripts/package_app.sh
open UsageKun.app
```

### If You Used The Release ZIP

On macOS:

1. Download `UsageKun-macOS.zip` and its [checksum](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) from the [v0.4.11 release](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11). In that folder, run `shasum -a 256 -c UsageKun-macOS.zip.sha256` and check for `OK`.
2. Quit the old usage-kun app from the menu bar.
3. Unzip `UsageKun-macOS.zip`.
4. Replace your old `UsageKun.app` with the new one at the same location, such as `/Applications/UsageKun.app`.
5. Open the new `UsageKun.app` and refresh the meter. Your existing provider and sync settings are retained.

If you want to move the app to a different location, first turn off **Settings > Meter > Launch at login** in the old app. Quit it, move the new app, then open it and turn **Launch at login** back on if desired. If macOS requests approval, allow usage-kun in **System Settings > General > Login Items**.

On first launch of the new version, macOS may show the "could not verify" warning again; approve it the same way as in [First Launch](#first-launch-apple-could-not-verify-usagekun-is-free-of-malware). If official Claude sync is enabled, macOS may ask for Claude Code Keychain access again after the update.

### If You Used The Release ZIP (Windows)

1. Download [Windows v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip) and verify it as described in [Install on Windows](#install-on-windows).
2. Review **Providers** and **Sync sources** in the old app before upgrading. Existing approvals can resume on launch, including calls to the official Antigravity CLI if both Antigravity options are enabled. Disable unwanted sources and save.
3. Quit the old app from its tray menu. Keep a backup of its folder. Extract the full new ZIP into a clean folder at the original path to preserve shortcuts and startup paths. Leave `%APPDATA%\usage_kun` in place.
4. Start `UsageKun.exe` and choose **Refresh now**. For a trial with fictional data, run `.\UsageKun.exe --preview` in PowerShell from the extracted folder.

If you move the app, update shortcuts. Disable startup at the old location before moving, then enable **Start with Windows** and click **Save** at the new location.

## Data Sources

1. **Local logs** provide Claude Code and Codex estimates on macOS. Windows can read fresh recorded Codex quota and local Claude token totals. Claude token counts alone cannot establish remaining quota.
2. **Official usage sync** uses existing Claude Code and Codex CLI sign-ins on the same OS. To use local records on Windows, enable **Local CLI logs** and turn off the provider’s **Claude usage sync** or **Codex usage sync**.
3. **Claude calibration** on macOS adjusts estimated capacity only when official and local readings cover the same five-hour window.
4. **Antigravity** reads the local IDE service on macOS and runs the verified official CLI on Windows. [Setup and troubleshooting](#enable-gemini-antigravity).

See [docs/providers.md](docs/providers.md) for details.

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/local-sync.png" alt="Local log sync and Claude plan controls in the Sync section" width="364">
  <img src="assets/screenshots/macos-v0.4.9/local-estimates.png" alt="Sample desktop meter with Codex local log and Claude local estimate labels" width="312">
  <br>
  <em>macOS · Local log settings and the <code>~</code> marker on sample local readings.</em>
</p>

### When Claude sync fails

A reading such as `~62%` is an estimate. The next successful sync replaces it with a fresh official reading.

- **macOS** starts with the last official reading. With local logs enabled, it subtracts subsequent Claude Code usage on this Mac from the five-hour balance. The weekly balance stays at its previous value. Activity on the web or another device is missing. After 30 minutes, the app uses that reading only if both official and local data still show an active window. Restart the app after switching accounts.
- **Windows** shows the last official reading for up to 30 minutes from the time it was taken, provided the same sign-in is still readable. It does not subtract subsequent usage. Hover over the card to see the reason and reading time.
- Both platforms stop using the old reading when either reported window resets. macOS may still have a local estimate. If no usable reading remains, the meter shows `--%`.

For `HTTP 429`, wait for the next scheduled refresh. If the sign-in expired, open Claude Code on the same OS and sign in again if needed. If you denied Keychain access on Mac, turn **Claude official usage** off and back on.

<p align="center">
  <img src="assets/screenshots/macos-v0.4.11/claude-popover.png" alt="Claude estimate and sync error in the macOS popover" width="360">
  <img src="assets/screenshots/macos-v0.4.11/claude-meter.png" alt="Pinned meter with a marked estimate and reset countdowns" width="312">
  <br>
  <em>macOS v0.4.11 · Sample readings and a simulated rate limit.</em>
</p>

## Privacy Model

- No telemetry.
- No cloud sync.
- No analytics SDK.
- No conversation content display.
- No automatic browser cookie reading.
- usage-kun does not refresh, store or log Claude Code or Codex CLI tokens.
- On macOS the temporary Antigravity credential is used only with the local IDE service and is never saved or logged.
- On Windows the optional Antigravity CLI may contact Google on manual or scheduled refreshes. It manages its own session, cache, logs and telemetry settings separately from usage-kun.
- No Admin API keys or manual cookie headers are collected in this release.

See [PRIVACY.md](PRIVACY.md) for the full privacy note.

## Repository Layout

```text
Sources/UsageKun/
  main.swift
  LoginService.swift
  LoginStartupPolicy.swift
  Services/
    UsageNotifier.swift
  Views/

Sources/UsageKunCore/
  Config/
    AppConfig.swift
    ClaudeCalibrationStore.swift
  OnboardingDetector.swift
  Providers/
    AntigravityUsageService.swift
    CLIOAuthUsageService.swift
    IncrementalJSONLReader.swift
    LocalLogUsageService.swift
  RunBlocking.swift
  Security/
    AntigravityConnection.swift
  UsageNotificationPlanner.swift
  UsageSnapshot.swift
  UsageService.swift

Tests/UsageKunCoreCheck/
  main.swift

Windows/
  UsageKun.Windows.sln
  src/
    UsageKun.App/
    UsageKun.Core/
  tests/
    UsageKun.Core.Check/
    UsageKun.UI.Check/

assets/screenshots/
  macos-v0.4.11/
  macos-v0.4.9/
  pinned-desktop-meter.png
  menu-bar-popover.png
  settings-providers.png

assets/
  usage-kun-thumbnail.png
  usage-kun-icon.png

Packaging/
  AppIcon.icns
  Info.plist

Scripts/
  package_app.sh
  package_release_zip.sh
  package_windows.ps1
  preflight_publication.sh
```

## Why Another Usage Meter?

There are already several AI usage monitors and menu bar utilities. usage-kun exists as a small, auditable implementation tuned for one workflow: keep Claude, Codex, and optional Gemini (Antigravity) limits visible without opening a dashboard, while keeping authentication handling explicit and local.

The emphasis is on:

- local-first behavior
- clear provider boundaries
- small native macOS and Windows UI
- readable Swift and C# code
- privacy-first credential handling

## Limitations

- Official usage endpoints can change without notice.
- macOS Claude estimates deduplicate JSONL rows by `requestId` and `message.id` and can self-calibrate after successful official sync. Windows needs authenticated usage data for Claude quota.
- Official sync requires existing Claude Code / Codex CLI sign-in state on the same OS where usage-kun runs.
- Changes to the Antigravity IDE service on macOS or the verified CLI binary on Windows can make quota unavailable.
- Notifications are intended for the packaged macOS `UsageKun.app` build; Windows toast notifications are not implemented.
- The macOS app is ad-hoc signed but not notarized, so first launch of a downloaded copy needs a one-time Gatekeeper approval. The Windows executable is unsigned.
- Windows can read recorded Codex quota from `logs_2.sqlite` and session JSONL files. Auxiliary token and thread statistics from `state_5.sqlite` are unsupported. See the [Windows guide](docs/windows.md).

## Release History

### v0.4.11 — Claude readings on macOS and Windows

- Mark estimates based on an earlier official reading with `~` during temporary sync failures.
- On macOS, refresh after a delayed Keychain response, update reset countdowns every minute and exclude model-specific events from general Codex limits.
- [Release notes and upgrade steps](docs/release-notes-v0.4.11.md) · [How to read the estimate](#when-claude-sync-fails)

### Windows 0.4.10 — bundled .NET 10 runtime

- Run the extracted x64 app without installing .NET. Try the meter with fictional data using `--preview`.
- Read optional Antigravity quota through the verified CLI. Choose official or local readings for Claude and Codex.
- [Windows v0.4.10 release notes](docs/release-notes-v0.4.10.md) · [macOS v0.4.9 release notes](docs/release-notes-v0.4.9.md)

### Windows 0.4.7 — source and ZIP aligned

- Rebuild the latest Windows source, including the explicit **Start sync** approval gate, as app and core version 0.4.7.
- Record exact source and packaged executable hashes, the source snapshot, and isolated Windows check results. Windows v0.4.7 includes a matching source archive and build record; macOS remains v0.4.4.
- Details: [Windows 0.4.7](docs/release-notes-v0.4.7.md).

### v0.4.3 — Windows quota accuracy

- Keep expired, stale, invalid, unavailable, and missing quota unknown; retain decimal percentages instead of rounding 99.5% to 100%.
- Stop converting Claude conversation token caps into subscription remaining quota on Windows.
- Keep Codex windows and provider identity distinct. macOS remains on its existing v0.4.2 asset.

Details: [docs/release-notes-v0.4.3.md](docs/release-notes-v0.4.3.md)

### v0.4.2

- Limit Windows support and downloads to Intel / AMD PCs (x64); end Windows ARM support, including Windows on Apple Silicon Macs.
- Fix stale Windows Codex usage by also reading the local live quota database and selecting the newest valid General rate-limit record across it and session logs; model-specific limits no longer overwrite that quota.
- Keep macOS behavior and Apple Silicon support unchanged, and clarify update steps for existing Windows and macOS installations.

Details: [docs/release-notes-v0.4.2.md](docs/release-notes-v0.4.2.md)

### v0.4.1

- Publish native Windows x64 and ARM64 downloads with official Claude / Codex usage sync and Gemini quota from Antigravity. Windows ARM support ended in v0.4.2.
- Add Windows build, core checks, WPF integration checks, and packaging to CI.
- Keep macOS behavior from v0.4.0 and align the release version.

Details: [docs/release-notes-v0.4.1.md](docs/release-notes-v0.4.1.md)

### v0.4.0

- Add optional Gemini (Antigravity) quota display on macOS.
- Fix pinned widget refresh/settings controls; Settings opens in its own window.
- Show Codex 1W or 5H labels according to the actual limit duration.

Details: [docs/release-notes-v0.4.0.md](docs/release-notes-v0.4.0.md)

### v0.3.1

Responsive layout polish.

- Published the provider-aware variable sizing behavior as a patch release.
- The popover and pinned home meter automatically use a smaller height in Claude-only or Codex-only mode, and expand again when both providers are visible.
- The header metric and desktop status label follow the currently visible provider set instead of leaving empty two-provider spacing.

Details: [docs/release-notes-v0.3.1.md](docs/release-notes-v0.3.1.md)

### v0.3.0

Per-provider visibility.

- Added Settings > Providers with Claude and Codex checkboxes. Only checked providers are shown in the menu bar, popover, and desktop meter; unchecked providers are not fetched at all. Both are checked by default.
- Added the Usage Kun app icon to the packaged macOS app and refreshed the README screenshots for the popover, pinned home meter, and provider settings.
- Resized the popover and pinned home meter automatically for Claude-only or Codex-only display, and made the header metric follow the visible provider.

Details: [docs/release-notes-v0.3.0.md](docs/release-notes-v0.3.0.md)

### v0.2.2

Plan-detection fixes for the local estimates.

- Fixed Max 20x plans being treated as Max 5x in the local Claude estimate (usage was overstated ~4x). Detection now reads the rate-limit tier fields in `~/.claude.json`, where the 5x/20x distinction actually lives.
- Added a "Claude plan" setting (Auto / Pro / Max 5x / Max 20x) for when auto-detection is wrong. Local estimate only; official sync is always exact.
- The Codex live rate-limit reader no longer requires the primary window to be exactly 300 minutes.

Details: [docs/release-notes-v0.2.2.md](docs/release-notes-v0.2.2.md)

### v0.2.1

Packaging and hardening fixes; no feature changes.

- Fixed the release zip shipping an app whose incomplete signature made Gatekeeper reject downloaded copies as "damaged". The bundle is now fully ad-hoc signed with sealed resources and verified during packaging.
- Stopped archiving extended attributes as AppleDouble `._*` files in the release zip.
- Codex local databases are now opened with `sqlite3 -readonly -batch`.
- Restricted the CI workflow token to read-only access.
- Documented release-zip installation and the one-time Gatekeeper approval.

Details: [docs/release-notes-v0.2.1.md](docs/release-notes-v0.2.1.md)

### v0.2.0

This update turns usage-kun into a clearer quota monitor for both short and weekly windows.

- Added first-class 5-hour and 1-week usage windows for Claude Code and Codex.
- Redesigned the pinned desktop meter and menu bar popover with primary and secondary quota bars.
- Kept the menu bar compact as `usage` plus a remaining-usage meter.
- Added one-click onboarding for official CLI usage sync.
- Added optional low-usage and reset notifications for the packaged app.
- Removed retired Admin API and Cookie/OAuth code paths.
- Added publication preflight checks for local-only files, build output, app bundles, and release artifacts.

Full notes: [docs/release-notes-v0.2.0.md](docs/release-notes-v0.2.0.md)

### v0.1.1

This update focused on making Claude Code 5-hour estimates more reliable while preserving the existing Codex behavior.

- Improved Claude local-log accuracy by deduplicating repeated JSONL usage rows with the `(requestId, message.id)` pair.
- Recalibrated initial Claude 5-hour caps for deduplicated weighted tokens.
- Added automatic Claude cap calibration after opt-in official Claude usage sync succeeds.
- Added `swift run UsageKunCoreCheck --claude-estimate` for checking the local Claude estimate.
- Fixed Claude cost estimation for Opus, Fable, Mythos, and cache-write token handling.

Full notes: [docs/release-notes-v0.1.1.md](docs/release-notes-v0.1.1.md)

### v0.1.0

Initial public release.

- Native macOS menu bar usage meter for Claude and Codex.
- Optional pinned desktop widget.
- Local-first usage display.
- Privacy-first credential handling and no telemetry.

## Development

On macOS:

```sh
swift build
swift run UsageKunCoreCheck
```

Package a release-style app bundle:

```sh
./Scripts/package_app.sh
```

Run the publication preflight:

```sh
./Scripts/preflight_publication.sh
```

Build a local release zip:

```sh
./Scripts/package_release_zip.sh
```

For Windows build, core checks, WPF checks, and packaging commands, see [Windows: Build and check](docs/windows.md#build-and-check).

## License

MIT. See [LICENSE](LICENSE).


### Login startup

**macOS** — A fresh install registers once via `SMAppService.mainApp` after you move the app to `/Applications` or `~/Applications`. Change **Launch at Login** in Settings. Existing and disabled settings are preserved. If prompted, approve startup in **General > Login Items**.

**Windows** — Change **Settings > Behavior > Start with Windows** and click **Save**. Only a saved change to this checkbox updates the per-user `HKCU` Run entry. If the box is checked but startup is missing or points to the wrong location, switch it off and save, then switch it on and save from the permanent folder. Check **Apps > Startup** if Windows has disabled the entry.

Logout/login and physical Windows startup have not been tested for this change. Automated checks use isolated registration backends and reconstructed saved preferences; they do not log you out or modify your real startup items.
