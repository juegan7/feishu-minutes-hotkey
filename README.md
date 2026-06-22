# Feishu Minutes Hotkey

Windows tray utility for toggling Feishu Minutes recording with a global hotkey. The default hotkey is `Win + F10`.

The app embeds Microsoft Edge WebView2, keeps its own browser profile, and can release the WebView2 process after recording stops so the tray app stays lightweight when idle.

## Features

- Start and stop Feishu Minutes recording from a global hotkey.
- Customizable hotkey from the tray menu.
- Tray icon switches to a recording state while active.
- Optional draggable status window with elapsed recording time.
- Independent WebView2 profile under `%APPDATA%\FeishuMinutesHotkey\EdgeProfile`.
- Per-monitor DPI awareness and multi-size tray icons for high-DPI displays.
- Automatic WebView2 release after recording stops; default delay is 10 seconds.
- Portable build; no installer is required.

## Quick Start

1. Download and unzip the portable release.
2. Run `FeishuMinutesHotkey.exe`.
3. Press `Win + F10` once to open Feishu Minutes in the embedded WebView2 window.
4. Sign in to Feishu and allow microphone access on first use.
5. Press `Win + F10` to start recording.
6. Press `Win + F10` again to stop recording.

The default target URL is:

```text
https://minutes.feishu.cn/minutes/home?op_tracking=appstore
```

If your organization uses a tenant-specific Feishu domain, update `TargetUrl` in `appsettings.json`.

## Configuration

`appsettings.json` is loaded from the application directory first. If it is missing, a user-level config is created under `%APPDATA%\FeishuMinutesHotkey`.

Important settings:

- `TargetUrl`: Feishu Minutes home URL for your organization.
- `Hotkey`: global hotkey modifiers and key.
- `Automation.StartTexts`: possible texts for starting a recording, including `记录面聊` for the current Feishu Minutes UI.
- `Automation.StopTexts`: possible texts for stopping a recording.
- `Automation.ConfirmStopTexts`: possible texts for confirming stop dialogs.
- `Browser.CloseWebViewAfterStopSeconds`: delay before releasing WebView2 after recording stops. Use `0` to keep the page loaded.
- `Status.ShowWindowWhileRecording`: whether to show the small recording status window.

## Privacy

- No telemetry is collected.
- The app does not upload data to any non-Feishu service.
- Feishu login state stays in the local WebView2 profile.
- The source repository should not contain tenant-specific Feishu domains, real meeting titles, names, or test reports.

See [docs/PRIVACY.md](docs/PRIVACY.md) for more detail.

## Build

Requirements:

- Windows
- .NET Framework compiler (`csc.exe`)
- Microsoft Edge WebView2 Runtime
- Microsoft WebView2 WinForms SDK installed somewhere under Program Files or the user profile

Build:

```powershell
.\scripts\build.ps1
```

Build to a custom output directory:

```powershell
.\scripts\build.ps1 -OutputDirectory dist-release
```

The build output is a portable folder containing the app executable, config, docs, and required WebView2 bridge DLLs.

## Verification

Local self-test:

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

Read-only live page inspection:

```powershell
.\dist\FeishuMinutesHotkey.exe --live-inspect .\dist\live-inspect-report.json
```

Real recording test:

```powershell
.\dist\FeishuMinutesHotkey.exe --live-test .\dist\live-test-report.json
```

The real test creates a short Feishu Minutes recording. Run it only with an account where a test recording is acceptable.

## Resource Usage

WebView2 is a browser engine, so recording mode can use hundreds of MB while the Feishu page is loaded. After recording stops, the app releases the WebView2 control and child processes after the configured delay. The tray process then remains lightweight.

The tray menu also includes `释放浏览器内存` for manual release.

## Limitations

- Feishu may change page text or DOM structure; update `Automation.*Texts` when needed.
- The app controls Feishu Minutes through the signed-in web UI, not through an official recording API.
- Global hotkeys can fail if another app has already registered the same combination.

## License

MIT
