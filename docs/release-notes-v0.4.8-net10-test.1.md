# Windows x64 .NET 10 LTS preview

- Windows application and tests now target .NET 10. The self-contained Windows x64 ZIP includes .NET Desktop Runtime 10; no separate SDK or runtime installation is required.
- Microsoft.Data.Sqlite was updated to 10.0.16. Usage display and explicit sync approval are unchanged. macOS is unchanged.
- The publish workflow must pass Windows core checks, WPF fixture checks and bundled x64 core checks before it can publish. Launch and tray display on a separate Windows PC have not been manually verified.
- Intel/AMD Windows x64 only. Extract into a new folder and run `UsageKun.exe`; do not overwrite the earlier installation for testing. Verify the ZIP using the supplied SHA-256 file.

This is a prerelease, not the default download. The prior releases remain available.

## 日本語

- Windows x64版を.NET 10 LTSに移行しました。ランタイムは同梱です。同期の承認手順・Mac版は変更していません。
- 自動テストを通ったビルドのみ公開します。別のWindows実機での起動やトレイ表示は未確認です。既存版は上書きせず、別フォルダに展開してお試しください。
