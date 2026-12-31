# Privacy

usage_kun displays usage locally. It includes no telemetry, does not upload logs to a project server, and does not display or export conversations. It does not read browser cookies, log credentials, or save sign-in tokens in its settings.

## Windows v0.4.11

On a first launch all four **Sync sources** boxes are selected, with Antigravity hidden. Reading sources requires a successful **Start sync** save. **Save** alone cannot grant that initial approval. Only visible providers with an enabled source are queried.

**Upgrading preserves saved approval and explicit off choices.** If you already approved sync and enabled both Antigravity display and quota sync, the new version can run the official CLI at startup and on subsequent refreshes without another prompt. Disable that source and save before upgrading if you want to prevent this.

Missing or invalid approval blocks sync. A failed settings save pauses sync in the current session. After a restart the last valid settings on disk may apply. Settings live in `%APPDATA%\usage_kun\config.json`. Saving a change to launch at sign-in updates the current user's Windows Run entry.

- Official Claude and Codex sync read `%USERPROFILE%\.claude\.credentials.json` and `%USERPROFILE%\.codex\auth.json` respectively. To check whether the Claude sign-in is unchanged during a sync failure, the app keeps a one-way SHA-256 digest of the access token with the last successful Claude reading in memory. Neither is written to the settings file. The app clears this cached result on a refresh with sync approval, Claude visibility or Claude official sync disabled.
- When local logs are enabled and the corresponding official source is off, the app can read `.claude\projects\**\*.jsonl`, `.codex\logs_2.sqlite` and `.codex\sessions\**\*.jsonl` under the Windows user profile. Logs may contain conversations. The meter extracts usage information locally.
- Antigravity sync starts a verified copy of `%LOCALAPPDATA%\agy\bin\agy.exe` to check sign-in status and request quota. usage_kun does not read the Antigravity token or log raw command output. The separately installed CLI may contact Google, use Windows Credential Manager, refresh its session, write logs or caches, and follow its own telemetry settings. See [provider details](docs/providers.md).
- `--preview` uses sample data. **`--verify` performs a live check** using a temporary copy of the saved settings. It can access approved sources, contact providers and run the CLI.

## macOS v0.4.11

Settings and Claude usage calibration are stored in `~/Library/Application Support/usage_kun/` as `config.json` and `claude_calibration.json`. Local estimates and activity totals can use `~/.codex/logs_2.sqlite`, `~/.codex/sessions/**/*.jsonl`, `~/.codex/state_5.sqlite`, `~/.claude/projects/**/*.jsonl` and Claude plan information from `~/.claude.json`.

Official sync is opt-in per provider. Codex uses `~/.codex/auth.json`. Claude uses the `Claude Code-credentials` Keychain item. If the item is absent or its contents cannot be read as a JSON object, the app can read `~/.claude/.credentials.json`. Denying Keychain access blocks that fallback and further prompts until you toggle official Claude sync off and on or restart the app.

The app keeps the last successful Claude and Codex readings in memory for use during failed refreshes. With local logs enabled, the Claude estimate can account for subsequent usage on this Mac. These temporary readings are separate from the saved capacity calibration. Restart the app after switching accounts to clear previous readings.

Optional Antigravity sync finds the current user's running IDE server and reads a temporary CSRF credential from its arguments or environment. That credential stays in memory and goes only to the verified server over loopback. The IDE handles its own account authentication.

## Claude and Codex network requests

usage_kun reads the CLI sign-in credentials without changing or refreshing them. For enabled official sync it sends the relevant bearer token only to that provider's usage endpoint. Codex requests can also include the account ID.

| Provider | Usage endpoint |
| --- | --- |
| Claude | `https://api.anthropic.com/api/oauth/usage` |
| Codex | `https://chatgpt.com/backend-api/wham/usage` |

Provider formats can change. See [data sources and fallback behavior](docs/providers.md) for what the meter shows when a request fails.
