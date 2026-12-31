# Windows WPF integration checks

This isolated executable uses temporary configuration and in-memory fixtures. Both modes skip product startup and real providers. The **Start with Windows** control is disabled, and the checks neither read nor change the Windows startup entry. The automated run opens no tray icon.

```powershell
dotnet run --project Windows/tests/UsageKun.UI.Check
```

The checks exercise the actual XAML Click handlers for refresh, settings callbacks, Save and Cancel, plus 1W / 5H / LIMIT labels and three-provider layout on small screens. The Claude checks cover the estimate marker on the card and tray, both quota windows, the accessible name, the tooltip timestamp and recovery on the next successful read. They do not simulate physical mouse input or validate native tray clicks. Success returns exit code 0; failures return 1 with diagnostics from synthetic test data.

## Settings rendering

The checks wait for the first frame on initial open, after Cancel and reopen, with sync already approved, and with limited height. They verify that Settings uses software rendering for its own window and check the contrast of the provider and Save controls in memory. With a refresh pending, they scroll to **Behavior** and check the controls and footer again. The checks do not capture the desktop or save images. A passing result cannot verify the final image delivered by remote desktop software.

## Inspect the meter and tray manually

To check the packaged app, run `.\UsageKun.exe --preview` in the extracted folder. This runs the actual floating meter with a separate test tray icon. Exit via **Quit usage_kun TEST DATA** in that icon's menu. Running without arguments opens the normal app and can resume approved sync. Only saving an explicit change to **Start with Windows** updates the startup entry.

For a framed meter in the isolated WPF test program, run the following command.

```powershell
dotnet run --project Windows/tests/UsageKun.UI.Check -c Release -- --preview
```

This mode opens a test meter and a separate **usage_kun TEST DATA** tray icon. Start with the weekly Codex limit. Refresh once for local 5H and 1W readings marked with `~`. Refresh again for an unknown Codex duration and a missing Antigravity weekly value. The known 5H value should stay visible while the tray shows `A --` and a question mark. Try dragging the meter, hiding and showing it from the test tray, and opening Settings. The preview uses fictional readings regardless of source selections. Close the meter or choose **Quit usage_kun TEST DATA** to finish.

Open Settings from the gear, check that the provider list and Save/Cancel are visible, scroll to Behavior, then cancel. Reopen from the TEST DATA tray menu. Check both windows again after moving or uncovering them. If available, compare the same session on the local display and through the remote client. Use only the TEST DATA tray icon. The framed test meter also uses software rendering. The real floating meter keeps its existing rendering path.
