# providers

For current Windows behavior, see [Windows quota accuracy](#windows-quota-accuracy-v043).
The CLI and local-log sections using macOS paths describe the existing macOS
implementation; Windows-specific sections call out its different behavior.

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
Windows supports Gemini (Antigravity) from v0.4.1. In Settings, enable both
**Providers → Show Gemini (Antigravity)** and **Sync sources → Read Gemini quota
from Antigravity**, then click **Save**. In Windows release 0.4.7, the sync checkbox is initially checked, but reading is blocked until explicit **Start sync** approval is saved; provider display remains off by default. **Save** alone does not grant approval. The public v0.4.4 ZIP retains its existing opt-in settings. Run and sign in to Antigravity
inside the same Windows user session. See the [Windows guide](windows.md) for
platform-specific setup and validation limits.

Validation: `swift build`, `swift run UsageKunCoreCheck`, and the optional
`swift run UsageKunCoreCheck --live-antigravity` (prints quota fields only).

## 公式使用量同期 (CLI sign-in)

初回バナーまたは Settings の `Official usage` でプロバイダごとに opt-in できます。CLI が保存しているサインイントークンを読み取り専用で再利用し、各ベンダー公式の使用量エンドポイントから CLI 表示と同じ数値を取得します。

### Claude

- token: macOS Keychain の `Claude Code-credentials`(項目がない場合、または取得した内容が JSON オブジェクトとして読めない場合は `~/.claude/.credentials.json`)
- Keychain の確認ダイアログ(macOS): 未回答なら3秒で待つのをやめ、ほかのプロバイダの更新を続ける。回答は次の更新で反映する。拒否された場合はファイルも読まず、Settings で公式同期をオフ→オンにするかアプリを再起動するまで再確認しない
- endpoint: `GET https://api.anthropic.com/api/oauth/usage`
- headers: `Authorization: Bearer`, `anthropic-beta: oauth-2025-04-20`, `User-Agent: claude-code/<version>`(この UA がないと厳しい 429 バケットに入る)
- response: `five_hour.utilization` / `five_hour.resets_at`, `seven_day.utilization` / `seven_day.resets_at`
- 表示: 5 hour left と 7 day left をそれぞれバー表示。weekly が先に尽きる場合は status も weekly に従う
- Claude Code の `/usage` と同じ数値

### Codex

- token: `~/.codex/auth.json` の `tokens.access_token` と `tokens.account_id`
- endpoint: `GET https://chatgpt.com/backend-api/wham/usage`
- headers: `Authorization: Bearer`, `ChatGPT-Account-Id`
- response: `rate_limits.primary` / `secondary`(`used_percent`, `resets_in_seconds` など。フィールド名のゆれはパーサで正規化)
- 表示: primary を 5 hour left、secondary を 7 day left としてバー表示。weekly が先に尽きる場合は status も weekly に従う
- Codex の `/status` と同じ数値

### 安全性

- トークンは更新 (refresh) しない。期限切れなら CLI を一度起動するよう促す
- トークンは保存・ログ出力しない。送信先は各ベンダーの公式エンドポイントのみ
- 取得に失敗したらローカルログの値にフォールバックし、理由をメッセージに表示する
- ローカルログの値(macOS): `~` と `LOCAL ESTIMATE • NOT OFFICIAL`(Codex は `LOCAL LOG • NOT OFFICIAL`)を付け、公式値と区別する
- どちらも非公開エンドポイントのため、予告なく変わる可能性がある

## Codex ローカルログ

現在の同期方法:

- `~/.codex/logs_2.sqlite`
- 読む内容: `codex.rate_limits` websocket event の `rate_limits.primary`
- 表示: General usage limits の `5 hour left`、reset、7 day left

補助的に読む内容:

- `~/.codex/state_5.sqlite`
- `threads.tokens_used`, `threads.updated_at`
- 表示補助: 今日のスレッド数、直近5時間/今週 token

ローカルログ連携で読まないもの:

- 認証トークン
- 会話本文

注意:

- `rate_limits.primary.window_minutes == 300` を 5 hour usage limit として扱います。
- Codex内部値の `used_percent` は使用済み%なので、UIでは `100 - used_percent` を left% として表示します。
- `rate_limits.secondary` は 7 day left としてサブ表示します。
- ライブログがない場合は `~/.codex/sessions/**/*.jsonl` の `token_count` を fallback として読みます。
- rate limit がまだ出ていない場合だけ、ローカルDBの token 集計を参考値として表示します。

## Windows quota accuracy (v0.4.3)

This section describes Windows only. The macOS provider implementations and
their existing behavior are unchanged; the other platform-specific descriptions
below remain applicable to macOS.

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
below is unchanged.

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

The opt-in official endpoint, account header, and preference order are unchanged:
a successful official request wins; local quota is used when official sync is
disabled or fails. The UI shows **remaining** quota (`100 - used_percent`), not
used quota, and the tray reflects the most constrained available window. Quotas
are snapshots, not sums of tokens or percentages across sessions. Actual window
durations determine 5H / 1W / LIMIT labels.

Event timestamps determine freshness, including subsecond live ordering. Unix
reset timestamps and ISO 8601 offsets identify absolute instants; relative reset
delays are anchored to the recorded event, not the time the meter rereads it.
Automatic refresh and manual refresh keep their existing behavior. Local reset
expiry handling is unchanged. Live account comparison on a physical Windows
x64 PC remains unverified; regression checks use synthetic data. The macOS
provider, display, and configuration implementations are unchanged.

## Claude ローカルログ

現在の同期方法:

- `~/.claude/projects/**/*.jsonl`
- 読む内容: `message.usage`, `message.model`, `timestamp`, `sessionId`, `requestId`, `message.id`
- 表示: General usage limits の `5 hour left`、reset、今週の token、概算コスト

ローカルログ連携で読まないもの:

- Claude の認証情報
- 会話本文の表示や外部送信

5 hour ブロックの算出方法:

- JSONL の `timestamp` を時系列に並べて、5 時間以上のブランクが空いた次のメッセージを新しいブロックの開始点として扱います。
- ブロックの開始時刻は時単位に切り捨て、そこから 5 時間で `reset` を表します。
- 同一 API 応答が複数行に記録されるため、`requestId` と `message.id` が両方ある行はこのペアで重複排除します。
- ブロック内の weighted token は `input + output + cache_creation_input_tokens + cache_read_input_tokens * 0.1` で計算します。`cache_creation_input_tokens` は `ephemeral_5m + ephemeral_1h` と同じ合計値なので二重に加算しません。
- プランは `~/.claude.json` の `oauthAccount.organizationType` と `oauthAccount.userRateLimitTier` / `oauthAccount.organizationRateLimitTier` から検出します。実際のアカウントでは Max 5x と 20x のどちらも `organizationType` は `claude_max` で、5x/20x の区別は rate-limit tier 文字列 (例: `default_claude_max_20x`) にだけ現れます:
  - Pro (`claude_pro`) → 2,000,000 weighted tok cap
  - Max + tier に `5x` → 10,000,000 weighted tok cap
  - Max + tier に `20x` → 40,000,000 weighted tok cap
  - Max で tier 不明 → 10,000,000 weighted tok cap (5x 相当を仮定)
  - Team / Enterprise → 2,000,000 tok から開始し較正に任せます
  - 未検出時は 2,000,000 tok (Pro 相当) を仮置きします
- 自動検出が外れる場合は、Settings の「Claude plan」で Pro / Max 5x / Max 20x を手動指定できます (local 推定にのみ影響し、公式同期の数値には影響しません)。
- 各プランの cap は重複排除後の初期推定値です。公式使用量同期が成功したときは、同時点のローカル weighted 使用量と公式 used% から `~/Library/Application Support/usage_kun/claude_calibration.json` に cap を自動較正します。
- `left% = 100 - used / cap * 100` を percent として表示します。Codex と同じく 35% 以下で warning、15% 以下で critical 扱いです。
- weekly cap はローカル推定ではまだ percent 化せず、今週 token の detail として表示します。公式同期が有効な場合は `seven_day` の left% を 7 day バーに表示します。

注意:

- 概算コストは公開価格をもとにした参考値です。
- 実請求やサブスクリプション残量とは一致しない場合があります。
- 5 時間ブロックの cap は公開された公式値ではなく、ローカルログから推定した参考値です。実際の Claude Code プラン上限と完全には一致しない場合があります。
- 手動確認には `swift run UsageKunCoreCheck --claude-estimate` を使い、その直後の Claude Code `/usage` と比べます。大きくずれる場合は公式使用量同期を一度有効にすると自動較正されます。
