# usage-kun

<p align="right">
  <a href="README.md">English</a> |
  <strong>日本語</strong>
</p>

**Claude Code・Codex・Geminiの使用状況をひと目で確認。**

macOSのメニューバーやWindows x64のトレイで、残量とリセット時刻を確認できます。任意のGemini対応はAntigravity IDEの利用枠を読み取るもので、Geminiアプリの使用量やAPI課金ではありません。

**[macOS版をダウンロード（Apple Silicon）](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.9/UsageKun-macOS.zip)** · **[Windows x64版をダウンロード](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.7/UsageKun-Windows-x64.zip)** · [導入手順](#すぐ試す) · [GIFデモ](#デモ)

macOS 14以降、Windows 10/11のIntel/AMD x64に対応。Windows ARMは非対応です。macOS版はアドホック署名・未公証、Windows版は未署名です。

## デモ

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/demo.gif" alt="Mac 版の Usage と Settings で残量表示と設定を切り替えるデモ" width="336">
  <br>
  <em>macOS v0.4.9 の画面例。利用状況と設定はすべて架空のサンプルです。</em>
</p>

<details>
<summary>旧版のデモ収録について</summary>

このMacで実際に収録した映像を編集し、メニューバー小窓のUsage・Settingsタブ、デスクトップメーターの実表示、サービス表示切替を紹介しています。表示値にはClaudeの空ログ時の代替表示など、ローカルログの推定が含まれる場合があります。確認時にはAntigravityがインストール済みでも起動していなかったため、Geminiの残量取得は収録していません。IDEの起動・ログイン・トークン設定は行っていません。Windowsの操作も映像に含みません。

</details>

## 主な機能

- コンパクトなメニューバー／システムトレイ表示とデスクトップメーター。
- Claude Code・Codexの利用状況、実期間に合う利用枠ラベルとリセット時刻。
- サービス表示切替と、起動・サインイン済みAntigravity IDEからの任意のGemini利用枠取得。

[詳しい機能](#機能) · [データソース](#データソース) · [プライバシー](#プライバシー方針)

<p align="center">
  <img src="assets/usage-kun-thumbnail.png" alt="Codex、Claude、Gemini の使用量メーターを示す usage-kun サムネイル">
</p>

<p align="center">
  <img src="assets/usage-kun-icon.png" alt="Usage Kun アプリアイコン" width="160">
</p>



usage-kun は、Codex、Claude、Gemini（Antigravity）の使用量を作業中にすぐ確認できる、プライバシーを重視した小さな常駐アプリです。macOS ではメニューバー、Windows ではシステムトレイとデスクトップのメーターから確認できます。Gemini の表示は設定から有効にできます。

これは個人用の小さなユーティリティとして作っています。大きな分析ダッシュボードではなく、作業中に一瞬見るための使用量メーターです。macOS は初期状態でローカル CLI ログを読みます。Windows 0.4.7 は Start sync で明示的に承認を保存した後に読み出しを開始します。必要な場合だけ Claude Code / Codex CLI の既存のサインイン状態を読み取り専用で再利用し、公式の残量を取得します。Codex は実際の制限期間に合わせて 5 時間・1 週間などを表示します。このアプリは認証トークンを保存・更新・ログ出力しません。

このプロジェクトは OpenAI、Anthropic、その他 provider の公式アプリではありません。各社による承認・提携・提供を受けたものでもありません。

## ダウンロード

[Windows x64向け .NET 10 LTS プレビュー](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.8-net10-test.1)を別枠で公開しています。通常のダウンロードは従来版へのリンクです。従来版に同梱の.NET 8はサポートが終了しています。

Windows の従来の安定版は [v0.4.7](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.7)（2026-10-11）です。macOS 版は [v0.4.9](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.9) です。ログイン時の自動起動を設定でき、既存のオフ選択を保持します。Windows v0.4.3 の残量精度修正も維持しています。Windows は Intel / AMD x64、macOS は Apple Silicon に対応し、Windows ARM は未対応です。

お使いの環境に合う最新版の ZIP を、下のリンクから直接ダウンロードできます。

| 環境 | ZIP |
| --- | --- |
| macOS（Apple Silicon） | [UsageKun-macOS.zip](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.9/UsageKun-macOS.zip) |
| Windows（Intel / AMD、x64） | [UsageKun-Windows-x64.zip](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.7/UsageKun-Windows-x64.zip) |

Windows v0.4.3 では、期限切れ・古い記録・不正な値・取得できない残量を 100% とせず、不明にします。Claude のローカルトークン数だけでは契約の残量を求められないため、取得済みの利用枠を表示するには任意の認証済み使用量同期を有効にしてください。Codex の利用枠は通常の ChatGPT チャット制限や API 課金量とは別です。[Windows の修正内容](docs/release-notes-v0.4.3.md)。

Windows 版は .NET ランタイムを同梱しているため、追加の .NET インストールやビルドは不要です。GitHub の **Code > Download ZIP** やリリース欄の **Source code** は開発用ソースなので、アプリを使う場合は上記の ZIP を選んでください。

導入手順: [Windows](#windows-版をインストール) / [macOS](#release-zip-からインストール) / [Gemini を有効にする](#geminiantigravityを有効にする)。Windows の詳細は [Windows ガイド](docs/windows.md)を参照してください。

Windows **0.4.7** は最新ソースから再ビルドし、Windows 上でチェック済みです。[v0.4.7 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.7)に対応する Windows ソース ZIP、ソース入力のハッシュ、配布 ZIP のチェックサム、ビルド記録をまとめています。[ビルド情報](docs/windows-build-v0.4.7.json)も参照できます。初期チェックがオンでも、設定で **Start sync** を選び承認を保存するまで、使用量ソース・認証情報の読み出しや通信は始まりません。**Save** だけでは同期を承認しません。詳細は [Windows ガイド](docs/windows.md#current-windows-release)を参照してください。

## スクリーンショット

usage-kun は、作業画面の邪魔をせずに常に見えることを意識しています。macOS 右上のメニューバーアイコンをクリックすると popover が開き、左上には固定ホームメーターを表示できます。Settings > Providers で Codex、Claude、Gemini（Antigravity）の表示を個別に切り替えられます。Windows ではシステムトレイと移動可能なフローティングメーターから確認できます。

<details>
<summary>旧版のスクリーンショットについて</summary>

以下は Codex と Claude を表示した macOS 版の画像です。設定画面の画像は Gemini 追加前のもので、現在は Gemini（Antigravity）の項目もあります。

</details>

<p align="center">
  <strong>macOS v0.4.9 · 架空データによる画面例</strong><br>
  <img src="assets/screenshots/macos-v0.4.9/usage.png" alt="ポップオーバーに表示された Codex と Claude の残量とリセットまでの時間の例" width="400">
</p>

<p align="center">
  <em>macOS 右上のメニューバーアイコンから開く app 画面。</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/single-provider.png" alt="Codex だけを表示した固定メーター" width="312">
  <img src="assets/screenshots/macos-v0.4.9/desktop.png" alt="Codex、Claude Code、Antigravity の 3 種類を表示した固定メーターの例" width="312">
</p>

<p align="center">
  <em>PC ホーム画面の左上に表示する固定ホームメーター。</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/providers.png" alt="Settings の Providers で Codex、Claude、Antigravity を選ぶ画面" width="364">
  <img src="assets/screenshots/macos-v0.4.9/meter.png" alt="Meter で自動起動、固定表示、メニューの数値、通知、更新間隔を設定する画面" width="364">
</p>

<p align="center">
  <em>Settings の provider checkbox で Codex だけ / Claude だけ / 両方を切り替えられます。</em>
</p>

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/five-hour.png" alt="5 時間枠だけのときは見出しが Codex 5h" width="352">
  <img src="assets/screenshots/macos-v0.4.9/weekly.png" alt="週間枠だけのときは見出しが Codex 1w" width="352">
  <br>
  <em>Mac 版の Codex で 5 時間枠だけの場合と週間枠だけの場合の表示例です。</em>
</p>

## 機能

- SwiftPM、AppKit、SwiftUI で作った native macOS メニューバーアプリ
- .NET 10 / WPF で作った Windows システムトレイアプリ（Intel / AMD、x64）
- メニューバーから開く provider card つき compact popover
- ひと目確認用の固定デスクトップウィジェット
- Claude Code の使用量バーと、実際の制限期間に合った Codex の表示（週制限のみのプランにも対応）
- 起動中の Antigravity IDE から Gemini の 5 時間・1 週間の残量を表示（任意で有効化）
- Codex、Claude、Gemini（Antigravity）を個別に選べるプロバイダ表示チェック欄
- macOS のローカルログに基づく使用量推定と、Windows の新しい記録に基づく Codex 利用枠表示（取得できない残量は不明）
- Claude Code / Codex CLI サインインを利用した opt-in の公式使用量 sync
- macOS の `.app` 版での低残量・reset 通知
- token を保存・更新・log 出力しない read-only な token 再利用
- telemetry や analytics SDK は含めない

## 必要環境

- macOS 14 以降、または Windows 10 / 11（Intel / AMD、x64 のみ）
- macOS の配布 ZIP は Apple Silicon 用です。Intel Mac ではソースからビルドしてください。
- ソースからビルドする場合のみ、macOS は Swift 6 以降と Xcode Command Line Tools、Windows は .NET 10 SDK が必要です。
- 公式同期を使う場合は、usage-kun と同じ OS・ユーザーで Claude Code / Codex CLI にサインインしてください。Gemini を使う場合は、その環境で Antigravity IDE を起動し、サインインしたままにしてください。

## すぐ試す

### Release ZIP からインストール

以下は macOS 版の手順です。

1. [macOS v0.4.9 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.9) から `UsageKun-macOS.zip` を download します。
2. 展開して `UsageKun.app` を `/Applications` など好きな場所に移動します。
3. `UsageKun.app` を開きます。
4. 公式残量を使う場合は、この Mac 上の Claude Code / Codex CLI でサインインし、**Settings > Official usage** の **Claude official usage** / **Codex official usage** を有効にします。Gemini は[以下の手順](#geminiantigravityを有効にする)で設定してください。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/first-launch.png" alt="サインインを検出したときの Use official sync と Keep estimates の選択肢" width="364">
  <img src="assets/screenshots/macos-v0.4.9/official-usage.png" alt="Codex と Claude Code の公式同期を選ぶ設定例" width="364">
  <br>
  <em>Mac 版の初回起動時の選択肢と、Settings の Official usage。いずれも表示例です。</em>
</p>

### 初回起動時:「マルウェアが含まれていないことを確認できませんでした」と出る場合

初回起動時に、macOS が次のような dialog で app をブロックします。

> Apple は、"UsageKun" にマルウェアが含まれていないことを確認できませんでした。

**これは想定内の表示で、download が壊れているわけではありません。** この app は署名済みですが Apple の notarization(公証)を受けていないため(有料の Apple Developer アカウントが必要)、macOS が自動では安全性を保証できず、この警告が出ます。次の手順で一度だけ許可すれば、以後は普通に起動できます。

1. 警告 dialog では **「完了」** を押します(**「ゴミ箱に入れる」は押さない**でください)。
2. **システム設定** > **プライバシーとセキュリティ** を開きます。
3. 下にスクロールすると、**セキュリティ** の欄に「"UsageKun" はブロックされました」というメッセージが表示されています。
4. その横の **「このまま開く」** を押します。
5. 確認 dialog でもう一度 **「このまま開く」** を押し、Touch ID または password で認証します。

これ以降、警告は表示されません(新しい version を download したときに再度同じ手順が必要になるだけです)。

dialog を経由せず Terminal で quarantine flag を外す方法もあります(効果は同じです):

```sh
xattr -d com.apple.quarantine /Applications/UsageKun.app
```

download した binary をそもそも信頼したくない場合は、下記の手順でソースから build してください。結果は同じで、Gatekeeper の承認も不要です。

### トラブルシューティング: macOSで起動後にメニューバーに表示されない場合

`UsageKun.app` を開いても画面上部のメニューバーに `usage` が見当たらない場合、アプリが動作していても、項目の混雑で隠れている可能性があります。次の順に確認してください。

**1. 起動を確認:** アクティビティモニタを開き、検索欄で `usage_kun` を探します。見つからなければ `UsageKun.app` を開き直します。それでもプロセスが現れない場合は、メニューバーの混雑とは別の問題の可能性があります。

**2. メニューバーに空きを作る:** システム設定の「メニューバー」で、不要な項目の表示を一時的にオフにします。例えば Spotlight、Wi-Fi、バッテリー、テキスト入力の表示を減らし、`usage` が現れるか確認します。設定項目の名前や場所は macOS のバージョンによって異なる場合があります。

**3. 位置を変える:** `usage` が現れたら、Command キーを押しながら `usage` をメニューバーの右側へドラッグし、見える位置に移動します。

**4. 設定を戻して確認:** 一時的にオフにした項目を元の設定に戻し、`usage` が表示されたままか確認します。`usage` をクリックして、使用量の画面が開くことも確認してください。

### Windows 版をインストール

1. Windows の **設定 > システム > バージョン情報 > システムの種類** で、Intel / AMD の x64 ベースのプロセッサであることを確認します。Apple Silicon の Mac 上で動く Windows を含め、Windows ARM は対象外です。
2. 上の[ダウンロード表](#ダウンロード)から `UsageKun-Windows-x64.zip` をダウンロードします。リリースページでは v0.4.7 の **Assets** 内にあります。
3. ZIP を右クリックして **すべて展開** を選び、任意のフォルダへ展開します。
4. 展開先の `UsageKun.exe` を起動します。ZIP 内から直接実行せず、展開したファイルは同じフォルダに保存してください。インストーラーや追加の .NET インストールは不要です。
5. デスクトップに使用量メーター、タスクバー右側の通知領域にアイコンが表示されます。見当たらない場合は、隠れているアイコンの一覧も確認してください。トレイアイコンを右クリックして **Settings...** を開き、**Providers** で表示したいサービスを選びます。
6. Windows 0.4.7 で Claude / Codex の公式残量を使う場合は、先に **Windows 内の**各 CLI でサインインし、**Sync sources** で使うソースを確認して **Start sync** を押し、同期の承認を保存します。**Save** だけでは同期を承認しません。既存の明示的なオフ設定は保持されます。Mac 側のサインイン状態は Windows の仮想環境へ自動では引き継がれません。
7. Gemini は[以下の手順](#geminiantigravityを有効にする)で設定してください。トレイメニューの **Refresh now** でメーターを更新できます。自動起動は、Settings > Behavior の **Start with Windows** で切り替え、**Save** を押してください。

### Gemini（Antigravity）を有効にする

対象は **Antigravity IDE の Models & Usage > Gemini Models** に表示される 5 時間・1 週間の残量です。Gemini アプリや Gemini API の利用料金を表示する機能ではありません。初期状態では無効です。

1. usage-kun と同じ OS・ユーザーで Antigravity IDE を起動し、サインインします。Antigravity は開いたままにしてください。
2. usage-kun の **Settings** を開き、お使いの OS に合わせて設定します。

| 環境 | 有効にする項目 |
| --- | --- |
| macOS | **Providers > Antigravity** をオンにします。変更は自動で保存されます。 |
| Windows（0.4.7） | **Providers > Show Gemini (Antigravity)** をオンにし、**Sync sources > Read Gemini quota from Antigravity** を確認して **Start sync** で承認を保存します。**Save** だけでは同期を承認しません。 |

3. usage-kun の更新ボタン（Windows はトレイメニューの **Refresh now** も利用可）を押して残量を確認します。

取得できない場合は、Antigravity の **Models & Usage** を開いて Gemini の残量が表示されることを確認し、もう一度更新してください。取得できない値は不明のまま表示し、残量 0% として扱いません。Antigravity の認証トークンを usage-kun に入力する必要はありません。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/antigravity.png" alt="Antigravity の 5 時間枠と週間枠の残量とリセット時間の例" width="352">
  <img src="assets/screenshots/macos-v0.4.9/antigravity-unknown.png" alt="Antigravity の残量が不明で View Usage の確認を促す表示" width="352">
  <br>
  <em>Mac 版の Antigravity。残量を取得できた場合と、両方の枠を取得できず Unknown になった場合の例です。</em>
</p>

### ソースから実行

以下は macOS 用です。Windows のビルド手順は [Windows ガイド](docs/windows.md#build-and-check)を参照してください。

ソースから実行:

```sh
swift run
```

`.app` bundle を作成:

```sh
./Scripts/package_app.sh
open UsageKun.app
```

軽量な core check を実行:

```sh
swift build
swift run UsageKunCoreCheck
```

この repo には `UsageKunCoreCheck` が含まれています。Command Line Tools だけの環境では `XCTest` や Swift Testing がうまく使えない場合があるため、実行可能 target として最低限の core check を用意しています。

Claude のローカル 5-hour 推定と較正状態を確認する場合:

```sh
swift run UsageKunCoreCheck --claude-estimate
```

## 既に使っている場合のアップデート

アップデートは手動です。アプリが自動で最新版をダウンロード・インストールする機能はありません。設定や較正データはアプリとは別に保存されているため、設定の書き出しや移行操作は不要です。macOS の `~/.codex`、`~/.claude`、`~/.claude.json`、`~/Library/Application Support/usage_kun`、Windows の `%USERPROFILE%\.codex`、`%USERPROFILE%\.claude`、`%USERPROFILE%\.claude.json`、`%APPDATA%\usage_kun` は削除しないでください。これらにある CLI のサインイン情報・ログ・プラン情報とアプリ設定を、更新後もそのまま利用します。

以下の Git / ソース ZIP / macOS リリース ZIP の手順は macOS 用です。

### Git clone で入れた場合

すでに clone してある repository directory で次を実行します:

```sh
cd usage_kun
git pull
./Scripts/package_app.sh
open UsageKun.app
```

`package_app.sh` は release executable を作り直し、起動中の `UsageKun` process があれば停止してから、ローカルの `UsageKun.app` bundle を新しいものに置き換えます。

### GitHub の Download ZIP で入れた場合

GitHub から最新の source ZIP を download して展開し、展開した `usage_kun` folder を Terminal で開いて次を実行します:

```sh
./Scripts/package_app.sh
open UsageKun.app
```

### Release ZIP で入れた場合

1. [macOS v0.4.9 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.9) から `UsageKun-macOS.zip` を download します。
2. メニューバーから古い usage-kun を終了します。
3. `UsageKun-macOS.zip` を展開します。
4. `/Applications/UsageKun.app` など、以前と同じ場所の古い `UsageKun.app` を新しいものに置き換えます。
5. 新しい `UsageKun.app` を開き、メーターを更新します。プロバイダや同期の設定は引き継がれます。

保存先も変更する場合は、先に古いアプリの **Settings > Meter > Launch at login** をオフにします。終了後に新しいアプリを移動し、その場所から開いて、必要に応じて **Launch at login** を再びオンにしてください。macOS が許可を求める場合は、**システム設定 > 一般 > ログイン項目** で usage-kun を許可します。

新しい version の初回起動時に「マルウェアが含まれていないことを確認できませんでした」の警告が再度出ることがあります。その場合は [初回起動時の手順](#初回起動時マルウェアが含まれていないことを確認できませんでしたと出る場合) と同じ方法で許可してください。Claude 公式 sync を有効にしている場合、更新後に macOS が Claude Code の Keychain access を再度確認することがあります。

### Windows 版の場合

1. Intel / AMD（x64）の Windows PC で、[v0.4.7 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.7)から Windows 0.4.7 の `UsageKun-Windows-x64.zip` をダウンロードします。Windows ARM には v0.4.2 以降の対応アップデートはありません。Windows ARM 上で x64 ZIP に置き換える方法もサポート対象外です。
2. 起動中の usage-kun のトレイアイコンを右クリックし、**Quit usage_kun** で終了します。
3. **すべて展開** で ZIP を展開し、以前の保存先のアプリ一式を新しい内容に置き換えます。同じ保存先を使うと、ショートカットや自動起動の参照先もそのまま利用できます。インストーラーやアンインストール操作は不要です。
4. 新しい `UsageKun.exe` を起動し、トレイメニューの **Refresh now** で更新します。設定と較正データは `%APPDATA%\usage_kun` に残ります。

保存先を変更した場合は、ショートカットの参照先も更新してください。新しい `UsageKun.exe` を開き、**Settings > Behavior** で必要に応じて **Start with Windows** にチェックを入れて **Save** を押すと、自動起動の参照先も更新できます。

## データソース

usage-kun は段階的なデータ取得モデルを使います。

1. Local logs: macOS は Claude Code と Codex のローカルログから推定します。Windows は新しい記録の Codex 利用枠と Claude のトークン数を読みます。トークン数だけでは Claude の残量は求めず、不明にします。
2. Official usage sync: 同じ OS の CLI サインイン状態を読み取り専用で再利用し、公式残量と制限期間を取得します。macOS と公開 Windows v0.4.4 は opt-in です。Windows 0.4.7 は初期チェックがオンでも **Start sync** で承認を保存するまで読み出しません。各ソースを個別にオフにできます。
3. Claude calibration（macOS のみ）: Claude 使用量 sync が成功した場合、その値でローカル推定用の 5-hour cap を較正できます。Windows はトークン上限から利用枠の残量を推定しません。
4. Gemini（Antigravity）: 有効にした場合のみ、起動中のローカル Antigravity IDE から Gemini の残量を取得します。取得できない場合に CLI ログや別サービスの値で補うことはしません。

詳細は [docs/providers.md](docs/providers.md) を参照してください。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/local-sync.png" alt="Sync にある Local log sync と Claude plan の設定例" width="364">
  <img src="assets/screenshots/macos-v0.4.9/local-estimates.png" alt="Codex の Local log と Claude の Local estimate を表示した固定メーターの例" width="312">
  <br>
  <em>Mac 版のローカルログ設定と固定メーターの例。ローカル由来の値には <code>~</code> が付きます。</em>
</p>

## プライバシー方針

- telemetry はありません。
- cloud sync はありません。
- analytics SDK はありません。
- 会話本文の表示や外部送信はしません。
- browser cookie の自動読み取りはしません。
- CLI sign-in token は refresh せず、app 内に保存せず、log に出しません。
- Antigravity の一時的な接続用認証情報は、そのローカルサービスへの接続にのみ使用し、保存・ログ出力しません。アカウント認証は Antigravity 自身が行います。
- この release では Admin API key や manual cookie header を収集しません。

詳しくは [PRIVACY.md](PRIVACY.md) を参照してください。

## リポジトリ構成

```text
Sources/UsageKun/
  main.swift
  Services/
    LaunchAtLoginService.swift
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
  src/UsageKun.App/
  src/UsageKun.Core/
  tests/UsageKun.Core.Check/
  tests/UsageKun.UI.Check/

assets/screenshots/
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

## なぜ別の使用量メーターを作るのか

AI 使用量 monitor や menu bar utility はすでに複数あります。usage-kun は、その中で「Codex、Claude、Antigravity 内の Gemini の残量を dashboard を開かずに見たい」という 1 つの workflow に絞った、小さく監査しやすい実装です。

重視している点:

- local-first な動作
- provider ごとの境界を混ぜない設計
- 小さな native macOS / Windows UI
- 読みやすい Swift / C# code
- privacy-first な credential handling

## 制限

- 公式 usage endpoint は予告なく変わる可能性があります。
- macOS の Claude local-log quota 推定は best-effort です。Windows は認証済みの利用枠を取得できない場合、Claude の残量を不明にします。`requestId` と `message.id` による重複排除を行い、opt-in の Claude 公式使用量 sync が成功した後は cap を自己較正できます。
- 公式 sync には、同じ OS・ユーザーでの Claude Code / Codex CLI のサインイン状態が必要です。Mac と Windows の間で自動共有はしません。
- Gemini は起動中・サインイン済みの Antigravity IDE が必要です。IDE の内部 API が変わると取得できなくなる場合があります。
- 通知は macOS の packaged app (`UsageKun.app`) 向けです。Windows の通知は未対応です。
- Windows は `logs_2.sqlite` とセッション JSONL ログから Codex の残量を読み取ります。`state_5.sqlite` の補助的なトークン数・スレッド数の統計は未対応です。Windows の検証範囲は [Windows ガイド](docs/windows.md#validation-and-limits)を参照してください。
- macOS 版は ad-hoc 署名のみで notarization はしていないため、download した copy の初回起動時に一度だけ Gatekeeper の許可が必要です。Windows 版の実行ファイルは未署名です。

## リリース履歴

### Windows 0.4.7 — 最新ソースと配布 ZIP を統一

- **Start sync** による明示的な承認処理を含む最新 Windows ソースを再ビルドし、アプリ・コアを 0.4.7 に統一しました。
- ソース ZIP、配布実行ファイルのハッシュ、Windows の隔離チェック結果を保存しました。Windows v0.4.7 の配布物に対応するソースとビルド情報を保存しています。macOS の配布物は v0.4.4 のままです。
- 詳細: [Windows 0.4.7](docs/release-notes-v0.4.7.md)。

### v0.4.3 — Windows の残量精度を修正

- 期限切れ・古い記録・不正な値・未取得の窓は不明にし、99.5% を 100% に丸めず小数を保持します。
- Windows の Claude 会話トークン上限から、契約の残量を推定する処理を廃止しました。
- Codex の期間と各サービスを分離します。macOS は既存の v0.4.2 配布ファイルのままです。

詳細: [docs/release-notes-v0.4.3.md](docs/release-notes-v0.4.3.md)

### v0.4.2

- Windows の対応・配布対象を Intel / AMD（x64）の PC のみにしました。Apple Silicon の Mac 上で動く Windows を含め、Windows ARM の対応を終了しました。
- Windows の Codex 使用量が古いままになる問題を修正しました。ローカルの live quota データベースも読み取り、セッションログと比較して通常の Codex 枠の最新の有効な制限情報を使います。モデル専用の制限枠が通常枠を上書きする問題も修正しました。
- macOS の動作と Apple Silicon 対応は維持し、Windows・macOS の既存インストールからの更新手順を明確にしました。

詳細: [docs/release-notes-v0.4.2.md](docs/release-notes-v0.4.2.md)

### v0.4.1

- Windows x64 / ARM64 版を公開しました。Claude / Codex の公式使用量同期と、Antigravity 内の Gemini の残量表示に対応しています。Windows ARM の対応は v0.4.2 で終了しました。
- Windows のビルド・コアチェック・WPF 統合チェック・パッケージ作成を CI に追加しました。
- macOS の動作は v0.4.0 と同じで、リリース番号を揃えました。

詳細: [docs/release-notes-v0.4.1.md](docs/release-notes-v0.4.1.md)

### v0.4.0

- macOS に Gemini（Antigravity）の使用量表示を追加しました。設定から有効にできます。
- 固定パネルの更新・設定ボタンを修正し、設定を独立したウィンドウで開きます。
- Codex の制限期間に応じて「1W」「5H」を表示します。週制限だけの場合に「5H」と表示される問題を修正しました。

詳細: [docs/release-notes-v0.4.0.md](docs/release-notes-v0.4.0.md)

### v0.3.1

表示サイズの可変化を反映した patch release です。

- provider 数に応じて表示サイズが変わる挙動を、公開版として更新しました。
- Claude だけ / Codex だけの表示では popover と固定ホームメーターの高さが自動で小さくなり、両方表示に戻すと通常サイズに戻ります。
- 上部の 5h メトリックと desktop status label も、表示中 provider に合わせて切り替わります。

詳細: [docs/release-notes-v0.3.1.md](docs/release-notes-v0.3.1.md)

### v0.3.0

プロバイダごとの表示切り替えを追加した release です。

- Settings > Providers に Claude / Codex のチェック欄を追加しました。チェックしたプロバイダだけがメニューバー、popover、デスクトップメーターに表示され、チェックを外したプロバイダは取得自体を行いません。既定では両方チェック済みです。
- Usage Kun の app icon を `.app` に同梱し、README のスクリーンショットを popover、固定ホームメーター、provider settings の新しい画像に更新しました。
- Claude だけ / Codex だけの表示では、popover と固定ホームメーターの高さが自動で小さくなるようにしました。上部の 5h メトリックも表示中 provider に合わせて切り替わります。

詳細: [docs/release-notes-v0.3.0.md](docs/release-notes-v0.3.0.md)

### v0.2.2

ローカル推定のプラン判別を修正した release です。

- ローカル Claude 推定で Max 20x プランが Max 5x として扱われ、使用率が約 4 倍過大表示されていた問題を修正しました。5x/20x の区別が実際に入っている `~/.claude.json` の rate-limit tier フィールドを読むようにしました。
- 自動判別が外れた場合のために「Claude plan」設定 (Auto / Pro / Max 5x / Max 20x) を追加しました。ローカル推定にのみ影響し、公式同期は常に正確です。
- Codex の live rate-limit 読み取りで primary window がちょうど 300 分であることを要求しないようにしました。

詳細: [docs/release-notes-v0.2.2.md](docs/release-notes-v0.2.2.md)

### v0.2.1

packaging とセキュリティ強化の release です。機能変更はありません。

- release zip 内の app の署名が不完全で、download した copy を Gatekeeper が「壊れているため開けません」と拒否していた問題を修正しました。bundle 全体を sealed resources つきで ad-hoc 署名し、packaging 時に検証するようにしました。
- release zip に拡張属性が AppleDouble `._*` ファイルとして混入しないようにしました。
- Codex のローカル database を `sqlite3 -readonly -batch` で開くようにしました。
- CI workflow の token を read-only に制限しました。
- Release ZIP からのインストール手順と、初回のみ必要な Gatekeeper 許可を README に記載しました。

詳細: [docs/release-notes-v0.2.1.md](docs/release-notes-v0.2.1.md)

### v0.2.0

今回の更新では、usage-kun を 5-hour と 1-week の両方を見やすく確認できる quota monitor として整理しました。

- Claude Code / Codex の 5-hour window と 1-week window を正式な表示対象として追加しました。
- 固定デスクトップメーターとメニューバー popover を再設計し、primary / secondary の quota bar を見やすくしました。
- メニューバー表示は `usage` と残量メーターの compact な形に保ちました。
- 公式 CLI usage sync の one-click onboarding を追加しました。
- packaged app での低残量通知と reset 通知を追加しました。
- 使わなくなった Admin API と Cookie/OAuth 系 code path を削除しました。
- ローカル専用ファイル、build output、app bundle、release artifact の混入を防ぐ publication preflight を追加しました。

詳細: [docs/release-notes-v0.2.0.md](docs/release-notes-v0.2.0.md)

### v0.1.1

この更新では、既存の Codex 表示ロジックは維持したまま、Claude Code の 5-hour 推定精度を重点的に改善しました。

- Claude local JSONL の重複行を `(requestId, message.id)` のペアで除外し、ローカル推定の精度を改善しました。
- 重複排除後の weighted token に合わせて、Claude の 5-hour cap 初期値を再較正しました。
- opt-in の Claude 公式使用量 sync が成功した後、Claude cap を自動較正できるようにしました。
- `swift run UsageKunCoreCheck --claude-estimate` で Claude のローカル推定を確認できるようにしました。
- Opus / Fable / Mythos の価格判定と cache-write token の二重計上を修正しました。

詳細: [docs/release-notes-v0.1.1.md](docs/release-notes-v0.1.1.md)

### v0.1.0

初回公開版です。

- Claude / Codex の native macOS メニューバー使用量メーターを公開しました。
- 固定デスクトップウィジェットを追加しました。
- local-first な使用量表示を中心にしました。
- privacy-first な credential handling と no telemetry を基本方針にしました。

## 開発

以下は macOS 用です。Windows のビルド・チェック・パッケージ作成は [Windows ガイド](docs/windows.md#build-and-check)を参照してください。

```sh
swift build
swift run UsageKunCoreCheck
```

release 風の app bundle を作成:

```sh
./Scripts/package_app.sh
```

公開前 preflight を実行:

```sh
./Scripts/preflight_publication.sh
```

release 用 zip を作成:

```sh
./Scripts/package_release_zip.sh
```

## ライセンス

MIT。詳細は [LICENSE](LICENSE) を参照してください。


### ログイン時の自動起動

新規インストールでは、macOS のアプリを `/Applications` または `~/Applications` に移動して起動した時点で一度だけ登録します。Windows は `UsageKun.exe` を継続利用する保存先から起動してください。設定の **Launch at Login**／**Start with Windows** でオン・オフを変更できます。更新時は既存の設定と OS 側の無効化を保持します。旧版でログイン項目がない場合は、明示的にオフにしたか未設定かを判別できないためオフを維持します。起動や使用量更新のたびに再登録しません。

macOS は `SMAppService.mainApp`、Windows はユーザー単位の `HKCU` Run 項目1件を使用します。設定には OS の状態・承認待ち・失敗を表示します。必要な承認は macOS の **一般 > ログイン項目** または Windows の **アプリ > スタートアップ** で行ってください。アプリは OS の制限を回避せず、管理者権限も要求しません。更新は同じ保存先で置換してください。有効なアプリを別の継続利用する保存先へ移した場合だけ既存の登録を一度更新し、無効な項目は無効のまま保持します。旧版を移動する前には古い保存先で自動起動をオフにしてください。

今回の変更でログアウト・ログインや Windows 実機の自動起動は検証していません。自動テストは隔離した登録処理と保存設定の再読み込みを使用し、実際のログイン項目を変更しません。
