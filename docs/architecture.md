# Architecture

usage_kun has two native applications. Both keep provider parsing and quota calculations in a core library. The UI reads normalized snapshots to show remaining quota, reset times and unavailable readings.

## Windows v0.4.11

- `Windows/src/UsageKun.App` hosts the WPF floating meter and settings, the Windows Forms tray icon and the application lifecycle.
- `Windows/src/UsageKun.Core` owns `AppConfigStore`, the `IUsageService` implementations, `UsageStore` and `UsageSnapshot`. `CompositeUsageService` selects sources according to saved sync approval, provider visibility and the enabled sources. After a failed Claude request, the service checks the in-memory sign-in digest and calls `UsageStore.ValidateForDisplay` before reusing an official reading as an estimate. Failed Codex requests leave quota unknown. Local records cannot establish the signed-in account.
- `OfficialAntigravityService` checks whether sync is authorized. `Security/OfficialQuotaClient.cs` verifies and starts the separately installed CLI, bounds execution time and output, and isolates command output from user-facing diagnostics. See [provider details](providers.md).
- `Scripts/package_windows.ps1` produces a self-contained Windows x64 executable with .NET 10, the Windows desktop runtime and native SQLite. Native libraries may unpack under the user's temporary directory. End users do not need to install .NET separately. Updating the executable also replaces its bundled runtime.

## macOS v0.4.11

The [macOS release source](https://github.com/Kohei-SAWADA/usage_kun/tree/v0.4.11) uses SwiftPM, AppKit and SwiftUI.

- `Sources/UsageKunCore` defines `UsageService`, `UsageSnapshot`, `UsageWindow` and `UsageStore`. `CompositeUsageService` combines official CLI usage and local estimates. It keeps the most recent successful reading for each provider in memory and marks estimates via `localLabel`. `LocalLogUsageService` accounts for subsequent Claude Code activity on this Mac. `ClaudeCalibrationStore` updates estimated capacity only for aligned five-hour windows. `OnboardingDetector` checks sign-in file presence without requesting Keychain access.
- `Sources/UsageKun` renders menu bar entries, a popover, settings and the separate pinned `DesktopWidgetView`. `UsageNotificationPlanner` compares snapshots and previously delivered events in the core library. `UsageNotifier` retains the last known Claude and Codex values for threshold comparisons across unknown readings. It delivers notifications through Notification Center in the packaged app. The views use `TimelineView` to refresh countdowns independently of network requests.
- The optional Antigravity provider connects to the running IDE over loopback. Its authentication and transport differ from the Windows CLI integration.

## Checks

Run the checks from the repository root with the corresponding SDKs installed.

```sh
swift build
swift run UsageKunCoreCheck
dotnet build Windows/UsageKun.Windows.sln
dotnet run --project Windows/tests/UsageKun.Core.Check
```

On Windows, run `dotnet run --project Windows/tests/UsageKun.UI.Check` for isolated WPF checks. Inspect the tray and floating meter after Windows UI changes. For macOS UI changes, inspect the popover and pinned widget. `./Scripts/preflight_publication.sh` checks the macOS package and publication contents.
