# Usage providers

## Windows v0.4.11

Use **Start sync** to approve and save your sources. Only visible providers with enabled sources are queried. Existing approvals and explicit off choices survive an upgrade. See the [Windows guide](windows.md) and [privacy policy](../PRIVACY.md) for setup and data access.

### Claude and Codex

Official sync uses the existing CLI sign-in on this Windows account. Claude reads `%USERPROFILE%\.claude\.credentials.json` and Codex reads `%USERPROFILE%\.codex\auth.json`. Local records are never used to fill a failed official request because they could belong to another account.

- **Claude** can display the last official reading from this session as `~` and **ESTIMATE**. The same access token must still be readable, the reading must be less than 30 minutes old and neither reported window may have reset. A failed request never advances the timestamp. Later activity is missing. Hover over the card to check the reason and the original reading time. The next successful request replaces the estimate.
- **Codex** shows unknown when official sync fails. Reading local logs requires opting out of official sync for that provider.

To use local data for a provider, turn off its official sync and enable **Local CLI logs (.codex / .claude)**.

- Codex compares General quota events in `.codex\logs_2.sqlite` and `.codex\sessions\**\*.jsonl`. It uses the latest eligible event, excluding missing timestamps, events at least 30 minutes old and timestamps more than five minutes ahead. A weekly-only limit stays weekly. A model-specific limit cannot replace General quota.
- Claude project logs under `.claude\projects` provide token totals and estimated API-equivalent cost. Only official sync can supply Claude subscription percentages and resets on Windows.

### Antigravity CLI

Enable **Show Antigravity** and **Read quota from the official Antigravity CLI**. Install and sign in to the official Windows x64 Antigravity CLI separately. The IDE can stay closed. If you already approved sync with both options enabled, an upgrade can trigger the CLI on the next launch.

The app checks the expected path `%LOCALAPPDATA%\agy\bin\agy.exe` and pinned SHA-512 digest for the supported 1.6.7 build before running a command. An unrecognized build, including an updated CLI, leaves quota unknown. The app never searches `PATH` for another executable.

1. Run `agy login --status` to check the existing session.
2. On success, run `agy usage --json` to obtain the Gemini five-hour and weekly limits.

The app starts commands directly with a reduced environment, closed standard input and `AGY_CLI_DISABLE_AUTO_UPDATE=true`. A refresh has a 45-second time limit. The app bounds output, discards status text and standard error, and reports diagnostic codes instead of raw CLI output. There is no fallback to the IDE, screen contents or saved reports. The CLI manages its own authentication and network access.

Only Gemini quota in Antigravity is shown. A missing window remains unknown even when the other window has a valid percentage. An explicit zero means exhausted quota. Neither Gemini API billing nor the consumer Gemini app supplies this meter.

### Reading the meter

A `~` marks a local reading or an estimate based on a previous Claude sync. The compact meter uses the lower remaining percentage when both applicable windows are known. A question mark means the combined value is unavailable. Reaching a reset time or the freshness limit makes a reading unknown until fresh data arrives. A reset alone cannot establish a full allowance.

## macOS v0.4.11

The following sections describe the [macOS release](https://github.com/Kohei-SAWADA/usage_kun/tree/v0.4.11). Official usage sync is opt-in per provider. If a request fails, the app can show a local estimate marked `~`.

### Official usage

Claude uses the `Claude Code-credentials` Keychain item. If it is missing or cannot be parsed as a JSON object, the app can use `~/.claude/.credentials.json`. After three seconds without a response to a Keychain prompt, other providers continue refreshing. A late response triggers another refresh immediately. A denial blocks file fallback and additional prompts until you toggle official Claude sync off and on or restart the app. Claude reports `five_hour` and `seven_day` utilization and reset times.

Codex uses `~/.codex/auth.json` to obtain the access token and account ID. The app normalizes primary and secondary rate limits, converts used percentages to remaining percentages and preserves weekly-only windows. See [Privacy](../PRIVACY.md) for provider endpoints.

### When official sync fails

The app keeps the latest official Claude and Codex readings in memory. A reading is eligible until either known reset. Once it is 30 minutes old, both the official and local primary windows must have reset times. The app labels a reused reading `~` and **ESTIMATE • NOT OFFICIAL**. Turning off the corresponding official sync clears it on refresh. Restart after switching accounts.

- Claude subtracts estimated Claude Code usage recorded on this Mac since the official reading from the five-hour balance when local logs are enabled. The weekly balance stays unchanged. New web and other-device activity is missing.
- For Codex, a newer usable local percentage takes precedence over the older official reading.
- If the old reading is ineligible, the app can show a local estimate. During this fallback, a window with an assumed 100% balance and no reset becomes unknown. Local-only mode retains its existing behavior.

### Local usage

Codex prefers `codex.rate_limits` events in `~/.codex/logs_2.sqlite` and falls back to `token_count` events in `~/.codex/sessions/**/*.jsonl`. Model-specific limits such as Spark are excluded from General quota. Thread records in `~/.codex/state_5.sqlite` supply activity statistics.

Claude reads `~/.claude/projects/**/*.jsonl`, deduplicating usage by `requestId` and `message.id`. A gap of at least five hours starts a new block. The estimate counts input, output and cache writes plus one tenth of cache reads. Official readings can calibrate estimated capacity only when the first local use aligns with the start of the official five-hour window. Approximate fallback capacities are 2 million weighted tokens for Pro, 10 million for Max 5x and 40 million for Max 20x. These are estimates, and weekly percentages require official data.

## Gemini in Antigravity (macOS)

Enable **Settings → Providers → Antigravity** to read the running Antigravity
IDE's **View Usage → Gemini Models** quota. The app shows it as Antigravity
(`A` in the compact menu). This is separate
from Gemini API billing and the Gemini consumer app. The option defaults to
off when loading existing configurations; Codex and Claude choices are preserved.

- The provider finds the IDE's local server among the current user's processes
  and sends requests only to a port that same process listens on. The local CSRF
  credential stays in memory.
  - Checked with Antigravity IDE 2.10.0: `~/.gemini/bin/agy --hub`, started by
    `Antigravity IDE.app`. The port is in `--hub-port`; the credential is in
    `ANTIGRAVITY_SERVER_CSRF_TOKEN`, or `--csrf_token` before `agy` 1.5.2.
  - Older versions: the app's bundled `language_server_macos_*`.
  - An `agy` started by another app or in a terminal is ignored.
- It calls the loopback `RetrieveUserQuotaSummary` RPC with
  `{"request":{},"forceRefresh":true}`, matching the installed Models UI.
  Antigravity handles its own account authentication. UsageKun does not read,
  save, or refresh Antigravity OAuth tokens.
- Only the Gemini group's `gemini-5h` and `gemini-weekly` buckets are used.
  Their explicit `remainingFraction` values become remaining percentages, and
  `resetTime` supplies each reset time. The menu meter uses the lower remaining
  value only when both windows are known.
- An explicit zero means exhausted quota. Missing, null, boolean, nonnumeric,
  nonfinite, or out-of-range fractions remain unknown. Other model groups,
  credit balances, disabled buckets, and legacy per-model quota defaults never
  substitute for Gemini quota. Disabled buckets remain unknown, matching the
  installed UI's suppression of their percentages.
- Local requests bypass proxies, refuse redirects, and use an ephemeral session
  without a cookie store or cache. Responses and credentials are not logged.
- Keep Antigravity IDE open and signed in. If no compatible server or quota is
  available, the app shows unknown values with instructions to check View Usage
  and refresh. It never assumes a reset restored the allowance.

The local RPC is an internal interface and can change with Antigravity updates.
The public explanation of the two Gemini windows is in
[Antigravity's Models documentation](https://www.antigravity.google/docs/models/).

## Windows quota accuracy (v0.4.3)

This section records the behavior and validation scope of v0.4.3. See the
[Windows guide](windows.md) for the current release.

### Remaining quota and windows

Windows keeps quota values as decimal percentages until display. Codex
`used_percent` is converted once to `100 - used_percent`; explicit
`remaining_percent` or `percent_left` is already remaining quota. Claude OAuth
`five_hour.utilization` and `seven_day.utilization` are percentages, including
values below 1. Their units are not inferred from their magnitude. A value of
0.95 in those OAuth fields means 0.95% used, not 95% used. Utilization fractions
in response headers belong to a different schema and are not consumed by this
source. Invalid or out-of-range percentages remain unknown rather than being
clamped to a plausible endpoint.

Reported durations determine window labels: 300 minutes is 5H, 10080 minutes
is 1W, and other or unknown durations use LIMIT. A weekly primary window with
no secondary window stays weekly; a secondary slot is not assumed to be weekly.
Missing windows do not become 100%. A model-specific Codex limit cannot replace
the General Codex quota. These distinctions agree with the separate window and
bucket fields described in the [official Codex app-server documentation](https://developers.openai.com/codex/app-server/).
usage_kun continues to read its existing local logs and opt-in usage endpoint;
it does not launch app-server or a model request to obtain a new quota reading.

The meter displays remaining quota to one decimal place when needed. Only an
exact 100% reading displays 100% or completely fills the tray bar. For example,
99.5% remaining stays 99.5%, while 5% used becomes 95% remaining. The tray uses
the most constrained available window and does not treat an unknown reported
window as a full allowance.

### Local Codex freshness and failed reads

Windows compares live SQLite and session JSONL event timestamps as introduced
in v0.4.2. A record without a usable event timestamp is ineligible; file
modification time does not substitute for the observation time. Records at least
30 minutes old or more than 5 minutes in the future cannot supply current quota.
An elapsed reset makes that window unknown until a new reading arrives.
Rereading an old record does not refresh its timestamp or prove that quota reset.

The previous Windows code replaced an expired local window with 100% remaining
and a `fresh` reset label. A synthetic record with 95% remaining and a past reset
reproduces that 100% result. Separately, the weekly path and UI rounded 99.5% to
100%. v0.4.3 removes both paths. These fixtures establish code defects, not the
cause of every discrepancy seen with a live account.

Successful opt-in authenticated sync takes precedence. If it fails, current
quota remains unknown even with recent local records; a historical event does
not prove it belongs to the currently signed-in account. Local-only readings
are last recorded limits and do not verify account switching or activity on
other devices. A failed refresh does not preserve a previous
percentage as a successful current reading. HTTP errors, missing fields, and
invalid numbers do not indicate a full allowance.

### Claude logs and the scope of each service

Windows no longer derives Claude subscription remaining quota or reset times
from estimated token caps, plan choices, or calibration. Local conversation
logs still provide token counts and an API-equivalent cost estimate, clearly
identified as estimates. They do not establish actual charges or subscription
quota. Usable quota fields from opt-in official Claude sync are required for a
Claude percentage. The macOS Claude estimate and calibration behavior described
above is unchanged.

Codex quotas obtained through a ChatGPT CLI sign-in measure Codex use. They are
not ordinary ChatGPT chat limits, token-activity totals, credit balances, or API
billing. usage_kun does not expose a separate ChatGPT chat-quota source. Gemini
in Antigravity remains separate from Gemini API billing and the consumer app.
Unavailable services are displayed as unknown rather than substituted with
another provider's percentage.

### Design references and validation limits

The Windows review used [codex-usage-monitor](https://github.com/upstream-ray/codex-usage-monitor)
(MIT), [AIUsageDock](https://github.com/GChavez0210/AIUsageDock) (MIT), and
[trafficmonitor-ai-usage-plugin](https://github.com/bemaru/trafficmonitor-ai-usage-plugin)
(Anti-996) as design references for unknown values, schema-specific units, and
duration-based windows. No code was copied from these projects. This does not
imply an official vendor integration or endorsement.

Regression checks use synthetic data. No authenticated Windows account or
physical Windows x64 tray/mouse comparison was available for this release.
See the [v0.4.3 release notes](release-notes-v0.4.3.md) for validation scope and
the [Windows guide](windows.md) for setup.

## Windows Codex quota (v0.4.2)

This records the v0.4.2 change. The freshness, expiry, and display rules in
[v0.4.3](#windows-quota-accuracy-v043) supersede its reset-expiry behavior.

Windows now compares the newest valid General Codex rate-limit event from
`%USERPROFILE%\.codex\logs_2.sqlite` with session `token_count` events under
`%USERPROFILE%\.codex\sessions`. Previously Windows read only the session
files, so a newer live database value could be missed even after refreshing.
A regression fixture reproduces the old 80% remaining display while the live
event has 25% remaining. Model-specific limits must not replace the General
Codex quota; explicit non-`codex` limit identifiers are excluded.

The database is opened read-only through bundled Microsoft.Data.Sqlite. No CLI
authentication is needed for this local source. Missing, unreadable, incompatible,
or malformed live data falls back to the session logs. Auxiliary statistics in
`state_5.sqlite` remain macOS-only.

In v0.4.2, failed official reads could fall back to a local record. Since v0.4.3, failed official Codex reads leave quota unknown. The current Windows release reads local Codex limits only when official Codex sync is off and local logs are enabled.

Event timestamps determine freshness, including subsecond live ordering. Unix reset timestamps and ISO 8601 offsets identify absolute instants. Relative reset delays are anchored to the recorded event. Regression checks for v0.4.2 used synthetic data.
