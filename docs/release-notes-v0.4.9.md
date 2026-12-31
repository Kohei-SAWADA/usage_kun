# UsageKun v0.4.9 for macOS

**Apple Silicon · macOS 14 or later · Build 13**

Download `UsageKun-macOS.zip` and `UsageKun-macOS.zip.sha256` into the same folder. Run `shasum -a 256 -c UsageKun-macOS.zip.sha256` there before opening the ZIP. After a successful check, quit the previous version and move `UsageKun.app` to Applications. Keep your existing settings. The app is ad-hoc signed and has not been notarized by Apple.

## Changes since v0.4.4

- UsageKun reads new lines from local logs in the background. A `~` marks local values in the menu and on the main percentage displays.
- Codex reset times from relative log entries count from the time of the entry. The popover heading now follows the same window as the card and desktop meter. It shows `Codex 1w` for a weekly-only limit, `Codex 5h` for a five-hour limit or both limits, and `Codex limit` if the duration is unknown.
- Antigravity now recognizes the local hub used by IDE 2.10.0. Enable **Settings → Providers → Antigravity** with the IDE running and signed in.
- An unanswered Claude Keychain prompt stops blocking the refresh after three seconds. After a denial, toggle official Claude sync off and on or restart UsageKun to request access again.

## Display limits

- Reset times update when the view redraws and can show `0m` in the final minute.
- If either Antigravity quota is unavailable, the numeric menu shows `A--`. The combined icon can show `?` when any enabled provider lacks a value. Check **View Usage** in the IDE and refresh.

Windows downloads remain separate. See [Windows x64 v0.4.7](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.7) or the [.NET 10 preview](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.8-net10-test.1).

## 日本語

**Apple Silicon 搭載 Mac、macOS 14 以降、ビルド 13**

`UsageKun-macOS.zip` と `UsageKun-macOS.zip.sha256` を同じフォルダに保存し、そこで `shasum -a 256 -c UsageKun-macOS.zip.sha256` を実行してください。照合に成功したら旧版を終了し、ZIP 内の `UsageKun.app` を「アプリケーション」に移します。既存の設定はそのまま使えます。アドホック署名済みで、Apple の公証は受けていません。

### v0.4.4 からの変更点

- ローカルログの追記分をバックグラウンドで読み取ります。ローカル由来の残量には、メニューやカードなどの主要な数値に `~` が付きます。
- Codex のログにリセットまでの秒数が記録されている場合は、記録時刻を基準に計算します。ポップオーバー上部の見出しを、カードと固定メーターの利用枠に合わせました。週枠だけなら `Codex 1w`、5 時間枠だけの場合や両方の枠がある場合は `Codex 5h`、期間が不明なら `Codex limit` と表示します。
- Antigravity IDE 2.10.0 の接続方式に対応しました。IDE を起動してサインインし、**Settings → Providers → Antigravity** をオンにしてください。
- Claude のキーチェーン確認が未回答でも、3 秒後に更新処理を続けます。拒否後に再確認するには、公式同期をオフにして再度オンにするか、アプリを再起動してください。

### 表示上の注意

- 残り時間は再描画時に更新され、1 分未満では `0m` と表示されます。
- Antigravity の 5 時間枠と週間枠のどちらかが取得できないと、数値メニューは `A--` になります。有効なサービスに不明な残量があると、集約アイコンに `?` が表示されることがあります。IDE の **View Usage** を確認してから更新してください。

Windows 版は引き続き [x64 安定版 v0.4.7](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.7) と [.NET 10 プレビュー](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.8-net10-test.1) から入手できます。
