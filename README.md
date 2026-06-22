# Feishu Minutes Hotkey

## 中文说明

Feishu Minutes Hotkey 是一个 Windows 托盘小工具，用全局快捷键一键开始或停止飞书妙记录音。默认快捷键是 `Win + F10`。

它使用 Microsoft Edge WebView2 打开飞书妙记网页端，使用独立浏览器资料目录保存登录态。录音结束后，程序会自动释放 WebView2 浏览器内核，平时只保留轻量托盘进程。

### 功能特性

- 用全局快捷键开始/停止飞书妙记录音。
- 默认快捷键为 `Win + F10`，可在托盘菜单里自定义。
- 托盘图标会显示录音状态，录音时变为红色录音态。
- 可选右下角小状态窗，显示“录音中”和录音时长。
- 状态窗可拖动，也可以收起到托盘。
- 使用独立 WebView2 登录态，不影响用户自己的 Edge/Chrome。
- 支持 4K 和多显示器高 DPI 缩放。
- 停止录音后默认 10 秒自动释放 WebView2 内存。
- 绿色便携版，无需安装。

### 下载与运行

1. 从 GitHub Release 下载 `FeishuMinutesHotkey-portable-v0.1.0.zip`。
2. 解压到一个普通目录，例如桌面、下载目录或公司工具目录。
3. 运行 `FeishuMinutesHotkey.exe`。
4. 程序启动后不会打开主窗口，只会出现在 Windows 右下角托盘区域。
5. 如果托盘图标被 Windows 折叠，可以在任务栏右侧的隐藏图标区域找到它。

### 第一次使用会发生什么

第一次按 `Win + F10` 时，程序会打开一个内置的 WebView2 浏览器窗口，并进入飞书妙记网页端。

首次使用通常需要做三件事：

1. 登录飞书账号。
2. 进入飞书妙记主页。
3. 浏览器请求麦克风权限时选择允许。

登录完成后，程序会把登录态保存在本机：

```text
%APPDATA%\FeishuMinutesHotkey\EdgeProfile
```

后续再使用时一般不需要重新登录，按快捷键即可直接打开已有会话。

### 如何登录

1. 运行程序。
2. 按一次 `Win + F10`。
3. 在弹出的飞书妙记窗口中按飞书页面提示登录。
4. 登录完成后，确认页面能看到“记录面聊”“录音”或类似入口。
5. 如果系统或浏览器弹出麦克风权限提示，选择允许。

如果你的公司使用企业专属飞书域名，请先修改 `appsettings.json` 里的 `TargetUrl`，再运行程序。

默认入口是：

```text
https://minutes.feishu.cn/minutes/home?op_tracking=appstore
```

企业专属入口通常类似：

```text
https://your-company.feishu.cn/minutes/home
```

不要把真实企业域名提交到公开仓库。

### 日常录音流程

开始录音：

1. 按 `Win + F10`。
2. 程序会打开或复用飞书妙记页面。
3. 程序会点击页面里的“记录面聊”“录音”或配置中匹配的开始按钮。
4. 成功开始后，飞书窗口会自动隐藏。
5. 托盘图标变成录音态；如果启用了状态窗，右下角会显示录音计时。

停止录音：

1. 再按一次 `Win + F10`。
2. 程序会点击页面里的“结束录音”“停止录音”“关闭录音”或配置中匹配的停止按钮。
3. 如果页面出现确认按钮，程序会尝试点击“关闭”“结束并保存”“确定”等确认文案。
4. 托盘图标恢复未录音状态。
5. 默认 10 秒后，程序释放 WebView2 浏览器内核，内存占用会回落。

### 托盘菜单功能

右键点击托盘图标可以看到菜单：

- `打开飞书妙记`：打开内置飞书妙记窗口，适合首次登录或查看页面状态。
- `显示/隐藏飞书窗口`：显示或隐藏 WebView2 浏览器窗口。
- `切换录音`：等价于按一次全局快捷键。
- `标记为未录音`：当程序状态和网页真实状态不同步时使用，只重置本地状态。
- `显示/隐藏录音状态窗`：显示或隐藏右下角状态窗。
- `设置快捷键`：自定义全局快捷键。
- `释放浏览器内存`：手动关闭 WebView2 页面并释放浏览器子进程。
- `重新加载配置`：修改 `appsettings.json` 后无需重启，直接重新读取配置。
- `退出`：关闭托盘程序。

### 录音状态窗

录音状态窗是一个小型悬浮窗：

- 显示当前是否正在录音。
- 显示录音时长。
- `停止` 按钮等价于按一次快捷键停止录音。
- `收起` 按钮会隐藏状态窗，只保留托盘图标。
- 可以按住窗口空白区域拖动位置。
- 双击托盘图标或使用托盘菜单可以再次显示它。

### 如何设置快捷键

1. 右键点击托盘图标。
2. 点击 `设置快捷键`。
3. 在弹出的窗口里按下新的组合键。
4. 至少需要包含 `Ctrl`、`Alt`、`Shift` 或 `Win` 中的一个修饰键。
5. 点击保存。

示例：

- `Win + F10`
- `Ctrl + Alt + R`
- `Ctrl + Shift + F9`

如果快捷键已被其他软件占用，程序会提示注册失败，并保留原来的快捷键。

### 配置文件

程序优先读取运行目录下的 `appsettings.json`。如果运行目录没有配置文件，会在用户目录创建配置：

```text
%APPDATA%\FeishuMinutesHotkey\appsettings.json
```

常用配置：

- `TargetUrl`：飞书妙记网页入口。
- `Hotkey.Modifiers`：快捷键修饰键，例如 `Win`、`Ctrl`、`Alt`、`Shift`。
- `Hotkey.Key`：快捷键主键，例如 `F10`、`R`、`F9`。
- `Automation.StartTexts`：开始录音按钮可能出现的文案。
- `Automation.StopTexts`：停止录音按钮可能出现的文案。
- `Automation.ConfirmStopTexts`：确认停止时可能出现的按钮文案。
- `Automation.StopConfirmDelayMs`：点击停止后等待确认按钮出现的时间。
- `Browser.CloseWebViewAfterStopSeconds`：停止录音后多少秒释放 WebView2；设为 `0` 表示不自动释放。
- `Status.ShowWindowWhileRecording`：录音时是否显示右下角状态窗。

### 内存与资源占用

录音期间，WebView2 会加载完整飞书网页，内存可能达到数百 MB，这是浏览器内核的正常行为。

停止录音后，程序默认等待 10 秒，然后：

1. 停止 WebView2 页面活动。
2. 关闭内置浏览器窗口。
3. 释放 WebView2 控件。
4. 清理浏览器子进程。
5. 保留轻量托盘进程继续监听快捷键。

如果需要立即释放，可以右键托盘图标，点击 `释放浏览器内存`。

### 隐私说明

- 程序不收集遥测数据。
- 程序不会把数据上传到飞书以外的服务。
- 飞书登录态只保存在本机 WebView2 资料目录。
- 公开仓库中不要提交企业专属飞书域名、真实会议标题、参会人姓名、测试报告或登录态目录。

更多说明见 [docs/PRIVACY.md](docs/PRIVACY.md)。

### 构建

环境要求：

- Windows
- .NET Framework 编译器 `csc.exe`
- Microsoft Edge WebView2 Runtime
- Microsoft WebView2 WinForms SDK

构建默认发布目录：

```powershell
.\scripts\build.ps1
```

构建到指定目录：

```powershell
.\scripts\build.ps1 -OutputDirectory dist-release
```

构建结果是一个便携目录，包含主程序、配置文件、文档和 WebView2 桥接 DLL。

### 验证

本地模拟页自检：

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

只读检查真实飞书页面：

```powershell
.\dist\FeishuMinutesHotkey.exe --live-inspect .\dist\live-inspect-report.json
```

真实录音测试：

```powershell
.\dist\FeishuMinutesHotkey.exe --live-test .\dist\live-test-report.json
```

真实录音测试会创建一条很短的飞书妙记录音，只应在允许产生测试录音的账号上运行。

### 常见问题

**按快捷键没反应怎么办？**

先右键托盘图标，确认程序正在运行。然后检查快捷键是否被其他软件占用。可以在托盘菜单里重新设置快捷键。

**第一次打开需要登录，后面还要登录吗？**

通常不需要。登录态保存在独立 WebView2 资料目录里，除非飞书登录态过期、用户主动清理目录，或公司安全策略要求重新登录。

**任务管理器里内存为什么录音时很高？**

录音期间会加载飞书网页和浏览器内核，所以可能达到数百 MB。停止录音后默认 10 秒释放 WebView2，内存会回落。

**飞书页面改版后不能点击怎么办？**

更新 `appsettings.json` 里的 `Automation.StartTexts`、`Automation.StopTexts` 和 `Automation.ConfirmStopTexts`，加入新按钮文案。

**可以放到开机启动吗？**

可以。把 `FeishuMinutesHotkey.exe` 的快捷方式放到 Windows 启动文件夹即可。

### 已知限制

- 程序通过已登录的飞书网页界面操作录音，不是飞书官方录音 API。
- 飞书页面结构或按钮文案变化时，可能需要更新配置。
- 全局快捷键可能与其他软件冲突。
- 首次使用必须手动登录飞书并允许麦克风权限。

### 许可证

MIT

---

## English

Feishu Minutes Hotkey is a Windows tray utility for starting and stopping Feishu Minutes recording with a global hotkey. The default hotkey is `Win + F10`.

It opens Feishu Minutes in Microsoft Edge WebView2 and keeps a dedicated browser profile for the Feishu login session. After recording stops, the app can release the WebView2 browser engine so only the lightweight tray process remains idle.

### Features

- Start and stop Feishu Minutes recording from a global hotkey.
- Default hotkey is `Win + F10`, and it can be customized from the tray menu.
- Tray icon shows the recording state and turns red while recording.
- Optional lower-right status window showing recording state and elapsed time.
- Status window can be dragged or minimized back to the tray.
- Uses an independent WebView2 login profile and does not affect the user's Edge/Chrome profile.
- Supports high-DPI scaling for 4K and multi-monitor setups.
- Automatically releases WebView2 memory 10 seconds after recording stops by default.
- Portable build; no installer is required.

### Download and Run

1. Download `FeishuMinutesHotkey-portable-v0.1.0.zip` from GitHub Releases.
2. Unzip it to a normal folder, such as Desktop, Downloads, or a company tools folder.
3. Run `FeishuMinutesHotkey.exe`.
4. After startup, the app does not open a main window. It appears in the Windows tray area.
5. If Windows hides the tray icon, find it in the hidden icons area on the right side of the taskbar.

### What Happens on First Use

When you press `Win + F10` for the first time, the app opens an embedded WebView2 browser window and navigates to Feishu Minutes.

First use usually requires three steps:

1. Sign in to your Feishu account.
2. Enter the Feishu Minutes home page.
3. Allow microphone access when the browser asks for permission.

After sign-in, the app stores the login session locally:

```text
%APPDATA%\FeishuMinutesHotkey\EdgeProfile
```

On later runs, you usually do not need to sign in again. Pressing the hotkey reuses the existing session.

### How to Sign In

1. Run the app.
2. Press `Win + F10` once.
3. Follow the Feishu page instructions in the popup Feishu Minutes window.
4. After sign-in, confirm that the page shows `记录面聊`, `录音`, or a similar recording entry.
5. If Windows or the browser asks for microphone permission, allow it.

If your organization uses a tenant-specific Feishu domain, update `TargetUrl` in `appsettings.json` before running the app.

The default URL is:

```text
https://minutes.feishu.cn/minutes/home?op_tracking=appstore
```

A tenant-specific URL usually looks like:

```text
https://your-company.feishu.cn/minutes/home
```

Do not commit real tenant domains to a public repository.

### Daily Recording Workflow

Start recording:

1. Press `Win + F10`.
2. The app opens or reuses the Feishu Minutes page.
3. The app clicks `记录面聊`, `录音`, or another configured start button.
4. After recording starts, the Feishu window is hidden automatically.
5. The tray icon switches to the recording state. If enabled, the status window shows elapsed recording time.

Stop recording:

1. Press `Win + F10` again.
2. The app clicks `结束录音`, `停止录音`, `关闭录音`, or another configured stop button.
3. If a confirmation button appears, the app tries to click `关闭`, `结束并保存`, `确定`, or another configured confirmation text.
4. The tray icon returns to the idle state.
5. After 10 seconds by default, the app releases the WebView2 browser engine and memory usage drops.

### Tray Menu

Right-click the tray icon to open the menu:

- `打开飞书妙记`: open the embedded Feishu Minutes window, useful for first sign-in or checking page state.
- `显示/隐藏飞书窗口`: show or hide the WebView2 browser window.
- `切换录音`: equivalent to pressing the global hotkey once.
- `标记为未录音`: reset the local state when the app state and page state are out of sync.
- `显示/隐藏录音状态窗`: show or hide the lower-right status window.
- `设置快捷键`: customize the global hotkey.
- `释放浏览器内存`: manually close the WebView2 page and release browser child processes.
- `重新加载配置`: reload `appsettings.json` without restarting the app.
- `退出`: close the tray app.

### Recording Status Window

The recording status window is a small floating window:

- Shows whether recording is active.
- Shows elapsed recording time.
- The `停止` button is equivalent to pressing the hotkey once to stop recording.
- The `收起` button hides the status window and keeps only the tray icon.
- Drag the blank area of the window to move it.
- Double-click the tray icon or use the tray menu to show it again.

### How to Set the Hotkey

1. Right-click the tray icon.
2. Click `设置快捷键`.
3. Press the new key combination in the dialog.
4. The hotkey must include at least one modifier: `Ctrl`, `Alt`, `Shift`, or `Win`.
5. Click save.

Examples:

- `Win + F10`
- `Ctrl + Alt + R`
- `Ctrl + Shift + F9`

If another app already uses the hotkey, registration fails and the previous hotkey is kept.

### Configuration File

The app reads `appsettings.json` from the application folder first. If it is missing, the app creates a user-level config:

```text
%APPDATA%\FeishuMinutesHotkey\appsettings.json
```

Common settings:

- `TargetUrl`: Feishu Minutes web entry URL.
- `Hotkey.Modifiers`: hotkey modifiers, such as `Win`, `Ctrl`, `Alt`, or `Shift`.
- `Hotkey.Key`: main hotkey key, such as `F10`, `R`, or `F9`.
- `Automation.StartTexts`: possible button texts for starting recording.
- `Automation.StopTexts`: possible button texts for stopping recording.
- `Automation.ConfirmStopTexts`: possible confirmation button texts after stopping.
- `Automation.StopConfirmDelayMs`: delay before looking for a confirmation button after clicking stop.
- `Browser.CloseWebViewAfterStopSeconds`: seconds to wait before releasing WebView2 after recording stops. Use `0` to disable automatic release.
- `Status.ShowWindowWhileRecording`: whether to show the lower-right status window while recording.

### Memory and Resource Usage

During recording, WebView2 loads the full Feishu web page, so memory usage can reach hundreds of MB. This is normal browser engine behavior.

After recording stops, the app waits 10 seconds by default and then:

1. Stops WebView2 page activity.
2. Closes the embedded browser window.
3. Disposes the WebView2 control.
4. Cleans up browser child processes.
5. Keeps the lightweight tray process running for the hotkey.

To release memory immediately, right-click the tray icon and click `释放浏览器内存`.

### Privacy

- The app does not collect telemetry.
- The app does not upload data to any service other than Feishu pages loaded in WebView2.
- Feishu login state stays in the local WebView2 profile.
- Do not commit tenant-specific Feishu domains, real meeting titles, attendee names, test reports, or login profile directories to a public repository.

See [docs/PRIVACY.md](docs/PRIVACY.md) for more detail.

### Build

Requirements:

- Windows
- .NET Framework compiler `csc.exe`
- Microsoft Edge WebView2 Runtime
- Microsoft WebView2 WinForms SDK

Build to the default output directory:

```powershell
.\scripts\build.ps1
```

Build to a custom output directory:

```powershell
.\scripts\build.ps1 -OutputDirectory dist-release
```

The build output is a portable folder containing the executable, config, docs, and required WebView2 bridge DLLs.

### Verification

Local mock-page self-test:

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

Read-only live Feishu page inspection:

```powershell
.\dist\FeishuMinutesHotkey.exe --live-inspect .\dist\live-inspect-report.json
```

Real recording test:

```powershell
.\dist\FeishuMinutesHotkey.exe --live-test .\dist\live-test-report.json
```

The real recording test creates a short Feishu Minutes recording. Run it only with an account where a test recording is acceptable.

### FAQ

**What should I do if the hotkey does nothing?**

First right-click the tray icon and confirm that the app is running. Then check whether another app is using the same hotkey. You can set another hotkey from the tray menu.

**Do I need to sign in again after the first run?**

Usually no. The login session is stored in the independent WebView2 profile, unless Feishu expires the session, the user clears the profile directory, or company security policy requires sign-in again.

**Why is memory usage high while recording?**

The app loads the Feishu web page and browser engine during recording, so memory usage can reach hundreds of MB. After recording stops, WebView2 is released after 10 seconds by default and memory usage drops.

**What should I do if Feishu changes the page and clicking stops working?**

Update `Automation.StartTexts`, `Automation.StopTexts`, and `Automation.ConfirmStopTexts` in `appsettings.json` with the new button texts.

**Can I run it at Windows startup?**

Yes. Put a shortcut to `FeishuMinutesHotkey.exe` in the Windows Startup folder.

### Known Limitations

- The app controls recording through the signed-in Feishu web UI, not an official Feishu recording API.
- If Feishu changes page structure or button text, configuration updates may be needed.
- Global hotkeys can conflict with other apps.
- First use requires manual Feishu sign-in and microphone permission.

### License

MIT
