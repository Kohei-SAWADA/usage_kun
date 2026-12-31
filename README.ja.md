# usage-kun

<p align="right">
  <a href="README.md">English</a> |
  <strong>日本語</strong>
</p>

**Claude Code・Codex・Geminiの使用状況をひと目で確認。**

macOS のメニューバーや Windows x64 のトレイで、残量とリセット時刻を確認できます。必要に応じて Antigravity の Gemini 利用枠も表示できます。

**[macOS版をダウンロード（Apple Silicon）](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip)** · **[Windows x64版をダウンロード](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip)** · [導入手順](#すぐ試す) · [GIFデモ](#デモ)

macOS 14以降、Windows 10/11のIntel/AMD x64に対応。Windows ARMは非対応です。macOS版はアドホック署名・未公証、Windows版は未署名です。

**[v0.4.11 の変更点](docs/release-notes-v0.4.11.md)**　Claude の公式同期に失敗したとき、直前の公式値が使える場合は `~` 付きで残量の目安を表示します。[推定値の見方](#claude-の更新に失敗したとき)

## デモ

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/demo.gif" alt="Mac 版の Usage と Settings で残量表示と設定を切り替えるデモ" width="336">
  <br>
  <em>macOS v0.4.9 の画面例。利用状況と設定はすべて架空のサンプルです。</em>
</p>

## 主な機能

- コンパクトなメニューバー／システムトレイ表示とデスクトップメーター。
- Claude Code・Codexの利用状況、実期間に合う利用枠ラベルとリセット時刻。
- サービスごとに表示を切り替えられます。Gemini の利用枠は macOS では Antigravity IDE、Windows では公式 Antigravity CLI から取得します。

[詳しい機能](#機能) · [データソース](#データソース) · [プライバシー](#プライバシー方針)

<p align="center">
  <img src="assets/usage-kun-thumbnail.png" alt="Codex、Claude、Gemini の使用量メーターを示す usage-kun サムネイル">
</p>

<p align="center">
  <img src="assets/usage-kun-icon.png" alt="Usage Kun アプリアイコン" width="160">
</p>



usage-kun は、Codex、Claude、Gemini（Antigravity）の使用量を作業中にすぐ確認できる、プライバシーを重視した小さな常駐アプリです。macOS ではメニューバー、Windows ではシステムトレイとデスクトップのメーターから確認できます。Gemini の表示は設定から有効にできます。

macOS は初期状態でローカルの CLI ログを読みます。Windows では初回に **Start sync** で承認すると同期が始まります。両 OS とも、Claude Code と Codex CLI のサインイン情報で公式の残量を取得できます。Codex は 5 時間枠や週間枠など、実際の制限期間に合わせて表示します。

Gemini の表示対象は Antigravity の利用枠に限ります。Gemini アプリの使用量や API の課金額は対象外です。残量が表示されない場合は [Antigravity の残量を再取得する](#antigravity-の残量を再取得する) をご覧ください。

このプロジェクトは OpenAI、Anthropic、その他 provider の公式アプリではありません。各社による承認・提携・提供を受けたものでもありません。

## ダウンロード

| 環境 | アプリの ZIP | SHA-256 |
| --- | --- | --- |
| Windows 10/11 x64（Intel / AMD） | [UsageKun-Windows-x64.zip · v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip) | [チェックサム](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip.sha256) |
| macOS 14 以降（Apple Silicon） | [UsageKun-macOS.zip · v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip) | [チェックサム](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) |

**Windows v0.4.11 は .NET 10 デスクトップランタイムを同梱しています。** ZIP を展開して `UsageKun.exe` を起動するだけで使えます。.NET や SDK の別途インストールは不要です。GitHub の **Code > Download ZIP** と **Source code** は開発用です。

[Windows 版の導入](#windows-版をインストール) · [Windows 版の更新](#windows-版の場合) · [macOS 版の導入](#release-zip-からインストール) · [Gemini の設定](#geminiantigravityを有効にする)

[macOS & Windows v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11) · [リリースノート](docs/release-notes-v0.4.11.md) · [Windows ガイド](docs/windows.md) · [Windows ソース ZIP](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-source-v0.4.11.zip) · [Windows ビルド記録](docs/windows-build-v0.4.11.json)

## スクリーンショット

usage-kun は、作業画面の邪魔をせずに常に見えることを意識しています。macOS 右上のメニューバーアイコンをクリックすると popover が開き、左上には固定ホームメーターを表示できます。Settings > Providers で Codex、Claude、Gemini（Antigravity）の表示を個別に切り替えられます。Windows ではシステムトレイと移動可能なフローティングメーターから確認できます。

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
  <em>macOS 版で表示するサービスやメーター、通知を設定する画面です。</em>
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
- macOS の Antigravity IDE または Windows の公式 CLI で取得した Gemini の残量とリセット時刻の表示（任意）
- Codex、Claude、Gemini（Antigravity）を個別に選べるプロバイダ表示チェック欄
- macOS のローカルログに基づく使用量推定と、Windows の新しい記録に基づく Codex 利用枠表示（取得できない残量は不明）
- Claude Code / Codex CLI サインインを利用した opt-in の公式使用量 sync
- macOS の `.app` 版での低残量・reset 通知
- Claude と Codex のサインイン情報は読み取り専用で利用し、トークンの保存・更新・ログ出力は行いません。
- telemetry や analytics SDK は含めない

## 必要環境

- macOS 14 以降、または Windows 10 / 11（Intel / AMD、x64 のみ）
- macOS の配布 ZIP は Apple Silicon 用です。Intel Mac ではソースからビルドしてください。
- ソースからビルドする場合のみ、macOS では Swift 6 以降と Xcode Command Line Tools、Windows では .NET 10 SDK（配布版のビルドは 10.0.405）を使います。
- 公式同期には、同じ OS・ユーザーで Claude Code または Codex CLI へのサインインが必要です。
- Gemini を表示する場合は、macOS では Antigravity IDE、Windows では[対応する Antigravity CLI](#geminiantigravityを有効にする) にサインインしてください。

## すぐ試す

### Release ZIP からインストール

以下は macOS 版の手順です。

1. [macOS v0.4.11 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11) から `UsageKun-macOS.zip` と [照合用ファイル](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) を同じフォルダに保存します。そのフォルダで `shasum -a 256 -c UsageKun-macOS.zip.sha256` を実行し、`OK` と表示されることを確認します。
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
2. [Windows v0.4.11 の ZIP](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip) をダウンロードします。
3. ファイルを検証する場合は、ダウンロード先で PowerShell を開き、`Get-FileHash .\UsageKun-Windows-x64.zip -Algorithm SHA256` の結果と[チェックサム](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip.sha256) を照合します。
4. ZIP を右クリックして **すべて展開** を選びます。展開したファイルは同じフォルダに置いたまま、`UsageKun.exe` を起動します。時計の横にアイコンがなければ、隠れているアイコンの一覧を確認してください。
5. 公式の残量を使う場合は、**Windows 内で**同じユーザーの Claude Code または Codex CLI にサインインします。Mac 側のサインイン情報は Windows の仮想環境には引き継がれません。
6. トレイアイコンを右クリックして **Settings...** を開き、**Providers** で表示するサービスを選びます。**Sync sources** の 4 項目には初期状態でチェックが入っています。不要な項目を外し、**Start sync** を押すと、選んだ項目の読み取りや通信を承認して同期を開始します。同期の停止中に **Save** だけを押しても同期は始まりません。
7. トレイメニューの **Refresh now** で残量を更新できます。自動起動は **Behavior > Start with Windows** を切り替えて **Save** を押します。

### Gemini（Antigravity）を有効にする

Antigravity は初期状態では非表示です。usage-kun に認証トークンを入力する必要はありません。

**macOS** では、スタンドアロン版の Antigravity IDE にサインインして開いたままにします。usage-kun の **Settings > Providers > Antigravity** をオンにすると自動で保存されます。

**Windows** では、同じユーザーで公式 Antigravity CLI にサインインします。v0.4.11 は `%LOCALAPPDATA%\agy\bin\agy.exe` にある検証済みの Windows x64 版 1.6.7 のみに対応します。実行前にファイルの SHA-512 ハッシュを照合します。CLI はこの機能を使う場合に限り別途必要です。IDE は閉じていても使えます。

1. **Providers > Show Antigravity** と **Sync sources > Read quota from the official Antigravity CLI** をオンにします。
2. ほかの同期項目も確認し、同期が停止中なら **Start sync**、すでに承認済みなら **Save** を押します。

#### Antigravity の残量を再取得する

- **macOS** では、固定メーター右上の歯車の左隣にある **更新ボタン（↻）** を押します。5 時間枠または週間枠が表示されない場合は、サインイン済みの IDE で **View Usage** または **Models & Usage** を開き、**Gemini Models** の残量を確認してから再度更新します。
- **Windows** ではトレイメニューの **Refresh now** を押します。取得できない場合は CLI のバージョン、保存先、サインイン状態を確認してください。`agy login --status` と `agy usage --json` を使い、失敗時に IDE からの取得に切り替えることはありません。

Mac のメニューバーの `?` は、表示中のほかのサービスで残量が不明な場合にも出ます。残量が 0% という意味ではありません。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/antigravity.png" alt="Antigravity の 5 時間枠と週間枠の残量とリセット時間の例" width="352">
  <img src="assets/screenshots/macos-v0.4.9/antigravity-unknown.png" alt="Antigravity の残量が不明で View Usage の確認を促す表示" width="352">
  <br>
  <em>Mac 版の Antigravity。残量を取得できた場合と、両方の枠を取得できず Unknown になった場合の例です。</em>
</p>

### ソースから実行

以下は macOS 用です。Windows のビルド手順は [Windows ガイド](docs/windows.md#build-and-check)を参照してください。

公開中の macOS 版をビルドする場合は [v0.4.11 のソース](https://github.com/Kohei-SAWADA/usage_kun/tree/v0.4.11) を使い、ルートフォルダで次のコマンドを実行します。

```sh
swift run UsageKun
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

1. [macOS v0.4.11 のリリース](https://github.com/Kohei-SAWADA/usage_kun/releases/tag/v0.4.11) から `UsageKun-macOS.zip` と [照合用ファイル](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-macOS.zip.sha256) を同じフォルダに保存します。そのフォルダで `shasum -a 256 -c UsageKun-macOS.zip.sha256` を実行し、`OK` と表示されることを確認します。
2. メニューバーから古い usage-kun を終了します。
3. `UsageKun-macOS.zip` を展開します。
4. `/Applications/UsageKun.app` など、以前と同じ場所の古い `UsageKun.app` を新しいものに置き換えます。
5. 新しい `UsageKun.app` を開き、メーターを更新します。プロバイダや同期の設定は引き継がれます。

保存先も変更する場合は、先に古いアプリの **Settings > Meter > Launch at login** をオフにします。終了後に新しいアプリを移動し、その場所から開いて、必要に応じて **Launch at login** を再びオンにしてください。macOS が許可を求める場合は、**システム設定 > 一般 > ログイン項目** で usage-kun を許可します。

新しい version の初回起動時に「マルウェアが含まれていないことを確認できませんでした」の警告が再度出ることがあります。その場合は [初回起動時の手順](#初回起動時マルウェアが含まれていないことを確認できませんでしたと出る場合) と同じ方法で許可してください。Claude 公式 sync を有効にしている場合、更新後に macOS が Claude Code の Keychain access を再度確認することがあります。

### Windows 版の場合

1. [Windows v0.4.11](https://github.com/Kohei-SAWADA/usage_kun/releases/download/v0.4.11/UsageKun-Windows-x64.zip) をダウンロードし、[導入手順](#windows-版をインストール) に沿って検証します。
2. 旧版の **Providers** と **Sync sources** を確認します。承認済みの同期は更新後の起動時に再開することがあります。Antigravity の表示と同期が両方有効なら、公式 CLI の実行も対象です。不要な項目はオフにして保存してください。
3. トレイメニューから旧版を終了します。旧版のフォルダをバックアップし、元と同じパスに空のフォルダを用意して新しい ZIP をすべて展開します。ショートカットと自動起動のパスを維持できます。`%APPDATA%\usage_kun` は残してください。
4. `UsageKun.exe` を起動し、**Refresh now** を選びます。架空のデータで試す場合は、展開先で PowerShell を開き `.\UsageKun.exe --preview` を実行します。

保存先を変える場合は、移動前に自動起動をオフにして保存します。移動後にショートカットを更新し、新しい場所で **Start with Windows** を有効にして **Save** を押します。

## データソース

1. **ローカルログ** から macOS では Claude Code と Codex の使用量を推定し、Windows では最近記録された Codex の利用枠と Claude のトークン数を読みます。トークン数だけでは Claude の残量は分かりません。
2. **公式同期** は同じ OS 上の Claude Code と Codex CLI のサインイン情報を使います。Windows でローカルの記録を使うには **Local CLI logs** を有効にし、該当する **Claude usage sync** または **Codex usage sync** をオフにしてください。
3. **Claude の較正** は macOS で、公式値とローカルログが同じ 5 時間枠を示すときに限り、残量の推定に使う上限を調整します。
4. **Antigravity** は macOS では IDE のローカルサービス、Windows では検証済みの公式 CLI から取得します。[設定と再取得の方法](#geminiantigravityを有効にする)

詳細は [docs/providers.md](docs/providers.md) を参照してください。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.9/local-sync.png" alt="Sync にある Local log sync と Claude plan の設定例" width="364">
  <img src="assets/screenshots/macos-v0.4.9/local-estimates.png" alt="Codex の Local log と Claude の Local estimate を表示した固定メーターの例" width="312">
  <br>
  <em>Mac 版のローカルログ設定と固定メーターの例。ローカル由来の値には <code>~</code> が付きます。</em>
</p>

### Claude の更新に失敗したとき

`~62%` のように `~` が付いた残量は推定値です。公式同期が再び成功すると、新しい公式値に切り替わります。

- **macOS** では、直前の公式値を基に、ローカルログが有効なら、その後この Mac で使った Claude Code の分を 5 時間枠から差し引きます。週間枠や、ブラウザ・別の端末での利用分は更新されません。30 分を過ぎても、公式値とローカルログの両方で利用枠の継続を確認できる場合は推定を続けます。アカウントを切り替えたらアプリを再起動してください。
- **Windows** では、同じサインイン情報を読み取れる場合に限り、最後の公式値を取得時から最長 30 分間表示します。その後の使用分は反映されません。カードにマウスを合わせると、失敗の理由と取得時刻を確認できます。
- どちらの OS でも、5 時間枠か週間枠のリセットを確認したら、前の公式値は使いません。Mac ではローカルの推定値に切り替わることがあります。利用できる値がない場合は `--%` と表示します。

`HTTP 429` が出たら次の自動更新を待ってください。認証期限が切れたら同じ OS で Claude Code を開き、必要に応じてサインインし直します。Mac でキーチェーンへのアクセスを拒否した場合は、**Claude official usage** を一度オフにして再度オンにします。

<p align="center">
  <img src="assets/screenshots/macos-v0.4.11/claude-popover.png" alt="Claude の公式同期が失敗し、残量の目安と理由を表示するポップオーバー" width="360">
  <img src="assets/screenshots/macos-v0.4.11/claude-meter.png" alt="推定値の印とリセットまでの時間を表示する固定メーター" width="312">
  <br>
  <em>macOS v0.4.11 の表示例。数値とエラーはテスト用の架空データです。</em>
</p>

## プライバシー方針

- telemetry はありません。
- cloud sync はありません。
- analytics SDK はありません。
- 会話本文の表示や外部送信はしません。
- browser cookie の自動読み取りはしません。
- usage-kun は Claude Code と Codex CLI のトークンを更新・保存・ログ出力しません。
- macOS では Antigravity の一時的な認証情報を IDE のローカルサービスへの接続にだけ使い、保存・ログ出力しません。
- Windows で任意の Antigravity 連携を使うと、手動・定期更新時に公式 CLI が Google と通信する場合があります。セッションの更新、キャッシュ、ログ、テレメトリ設定は CLI 側で管理されます。
- この release では Admin API key や manual cookie header を収集しません。

詳しくは [PRIVACY.md](PRIVACY.md) を参照してください。

## リポジトリ構成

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
  src/UsageKun.App/
  src/UsageKun.Core/
  tests/UsageKun.Core.Check/
  tests/UsageKun.UI.Check/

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
- macOS の Claude 推定値は `requestId` と `message.id` で重複を除き、公式同期の成功時に較正できます。Windows で Claude の残量を表示するには認証済みの利用枠情報が必要です。
- 公式 sync には、同じ OS・ユーザーでの Claude Code / Codex CLI のサインイン状態が必要です。Mac と Windows の間で自動共有はしません。
- macOS の Antigravity IDE 内部サービスや Windows の検証済み CLI が変更されると、残量が取得できなくなる場合があります。
- 通知は macOS の packaged app (`UsageKun.app`) 向けです。Windows の通知は未対応です。
- Windows は `logs_2.sqlite` とセッション JSONL ログから Codex の記録済み残量を読み取れます。`state_5.sqlite` の補助的なトークン数・スレッド数の統計は未対応です。[Windows ガイド](docs/windows.md)
- macOS 版は ad-hoc 署名のみで notarization はしていないため、download した copy の初回起動時に一度だけ Gatekeeper の許可が必要です。Windows 版の実行ファイルは未署名です。

## リリース履歴

### v0.4.11 — macOS と Windows の Claude 残量表示

- 公式同期が一時的に失敗しても、条件を満たす直前の公式値から推定した残量を `~` 付きで表示します。
- Mac ではキーチェーンの確認に回答するとすぐに再取得し、リセットまでの時間を毎分更新します。Codex の全体枠からモデル別の記録を除外します。
- [リリースノートと更新手順](docs/release-notes-v0.4.11.md) · [推定値の見方](#claude-の更新に失敗したとき)

### Windows 0.4.10 — .NET 10 ランタイムを同梱

- x64 版を展開すると .NET を別途インストールせずに起動できます。`--preview` で架空のデータを使って表示を試せます。
- Antigravity の残量は検証済みの公式 CLI から取得します。Claude と Codex は公式同期とローカルログを選択できます。
- [Windows v0.4.10 リリースノート](docs/release-notes-v0.4.10.md) · [macOS v0.4.9 リリースノート](docs/release-notes-v0.4.9.md)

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

**macOS** は新規インストール時にアプリを `/Applications` または `~/Applications` に移動すると `SMAppService.mainApp` で一度だけ登録します。設定の **Launch at Login** で変更できます。既存の設定と OS 側の無効化は維持します。必要に応じて **一般 > ログイン項目** から承認してください。

**Windows** は **Settings > Behavior > Start with Windows** を切り替えて **Save** を押すと、ユーザー単位の `HKCU` Run 項目が更新されます。チェックが入っていても未登録の場合や、古い場所を指している場合は、一度オフにして保存し、新しい場所でオンにして保存します。OS 側で無効な場合は **アプリ > スタートアップ** を確認してください。

今回の変更でログアウト・ログインや Windows 実機の自動起動は検証していません。自動テストは隔離した登録処理と保存設定の再読み込みを使用し、実際のログイン項目を変更しません。
