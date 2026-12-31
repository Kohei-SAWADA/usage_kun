# v0.4.11 — Claude usage refresh on macOS and Windows

**[Download for macOS](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip)** · **[Download for Windows x64](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip)** · [日本語の変更点と更新手順](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.11/README.ja.md#claude-の更新に失敗したとき)

If a Claude refresh fails, the meter can now show an **estimate** from the last successful sync. A value like `~62%` may overstate what you have left. The next successful refresh replaces it with the official reading. A known five-hour or weekly reset ends use of the previous reading.

## macOS 14+ on Apple Silicon · build 14

- With local logs enabled, the five-hour estimate subtracts Claude Code activity on this Mac since the last official reading. The weekly balance stays unchanged. Later activity on the web and other devices is missing.
- After 30 minutes, the app reuses the official reading only if both official and local data still show an active window. It can otherwise fall back to a local estimate. A failed sync with no evidence of an active window now shows `--%` where the app previously assumed a full balance.
- Claude calibration checks that official and local usage refer to the same five-hour window. Answering a delayed Keychain prompt triggers a refresh. Reset countdowns update every minute in the popover and pinned meter.
- Codex excludes model-specific entries from General quota and prefers a newer usable local reading during a sync failure. Low-quota notifications can detect a threshold crossed during a gap in Claude or Codex readings.

Quit the old app and replace `UsageKun.app` in Applications. Keep your existing settings. The app is ad-hoc signed and has not been notarized by Apple. Restart usage-kun when switching accounts to clear previous readings.

## Windows 10/11 on Intel or AMD x64

- A failed Claude refresh can keep the previous reading on screen for up to 30 minutes from the original sync. The same sign-in must still be readable. Hover over the card to see the reason and the time of that reading.
- The estimate omits all subsequent usage. A changed or unreadable sign-in, an expired reading or no prior successful sync leaves the balance unknown. Codex and Antigravity behavior is unchanged.

Quit the old copy from the tray, extract the ZIP and replace `UsageKun.exe` at the same path. Saved sync approvals carry over. The unsigned executable includes .NET 10 and WPF. Windows ARM is unsupported. [Windows setup](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.11/docs/windows.md)

## Verification

Compare your download against [SHA256SUMS.txt](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/SHA256SUMS.txt) before opening it.

| File | SHA-256 |
| --- | --- |
| `UsageKun-macOS.zip` | `4127228658cdfed4ac2f6b97a452f4c4ebb65036a44ea14fae27463387ce28d9` |
| `UsageKun-Windows-x64.zip` | `3e3275a68ec65a7fb8a81bf7ef0f8dba477fa765a2298e85dbff6285177dc521` |

Mac build, core and login checks passed. The extracted app passed signature verification. The Windows build and core checks passed, and rebuilding from the published sources reproduced the executable byte for byte. The original Windows validation ran 158 isolated WPF checks and exercised the packaged preview under x64 emulation in a Windows 11 VM. Testing used synthetic data. Live provider sync and physical Intel/AMD PCs were outside this validation.

[Windows source ZIP](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-source-v0.4.11.zip) · [Windows build record](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.11/docs/windows-build-v0.4.11.json) · [Privacy](https://github.com/Kohei-SAWADA/usage_kun/blob/v0.4.11/PRIVACY.md)
