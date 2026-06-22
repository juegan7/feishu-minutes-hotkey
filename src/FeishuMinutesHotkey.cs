using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FeishuMinutesHotkey
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            DpiBootstrap.Enable();

            if (args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = SelfTest.Run(args.Length > 1 ? args[1] : null);
                return;
            }

            if (args.Length > 0 && string.Equals(args[0], "--live-test", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = LiveTest.Run(args.Length > 1 ? args[1] : null, false);
                return;
            }

            if (args.Length > 0 && string.Equals(args[0], "--live-stop", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = LiveTest.Run(args.Length > 1 ? args[1] : null, true);
                return;
            }

            if (args.Length > 0 && string.Equals(args[0], "--live-inspect", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = LiveInspect.Run(args.Length > 1 ? args[1] : null);
                return;
            }

            using (var guard = SingleInstanceGuard.Acquire())
            {
                if (!guard.IsOwner)
                {
                    MessageBox.Show(
                        "飞书会议纪要快捷键已经在运行。请在右下角托盘里找到它。",
                        "已经启动",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayHotkeyForm());
            }
        }
    }

    internal static class DpiBootstrap
    {
        private static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);
        private static readonly IntPtr PerMonitorAware = new IntPtr(-3);

        public static void Enable()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(PerMonitorAwareV2))
                {
                    return;
                }

                if (SetProcessDpiAwarenessContext(PerMonitorAware))
                {
                    return;
                }
            }
            catch (EntryPointNotFoundException)
            {
            }
            catch (DllNotFoundException)
            {
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
    }

    internal sealed class SingleInstanceGuard : IDisposable
    {
        private readonly Mutex _mutex;

        private SingleInstanceGuard(Mutex mutex, bool isOwner)
        {
            _mutex = mutex;
            IsOwner = isOwner;
        }

        public bool IsOwner { get; private set; }

        public static SingleInstanceGuard Acquire()
        {
            bool createdNew;
            var mutex = new Mutex(true, @"Local\FeishuMinutesHotkey", out createdNew);
            return new SingleInstanceGuard(mutex, createdNew);
        }

        public void Dispose()
        {
            if (_mutex == null)
            {
                return;
            }

            if (IsOwner)
            {
                _mutex.ReleaseMutex();
            }

            _mutex.Dispose();
        }
    }

    internal static class UiFonts
    {
        public static readonly Font Default = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font DefaultBold = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Timer = new Font("Consolas", 11F, FontStyle.Regular, GraphicsUnit.Point);
    }

    internal static class NativeMemory
    {
        public static void Trim()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            try
            {
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
            }
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);
    }

    internal sealed class TrayHotkeyForm : Form
    {
        private const int HotkeyId = 0x464D;
        private const int WmHotkey = 0x0312;

        private readonly NotifyIcon _notifyIcon;
        private AppSettings _settings;
        private WebRecorderController _edge;
        private bool _busy;
        private bool _recording;
        private DateTime _recordingStartedAt;
        private readonly System.Windows.Forms.Timer _statusTimer;
        private readonly System.Windows.Forms.Timer _browserIdleTimer;
        private readonly RecordingStatusForm _statusForm;
        private readonly Icon _idleIcon;
        private readonly Icon _recordingIcon;

        public TrayHotkeyForm()
        {
            _settings = AppSettings.Load();
            _edge = new WebRecorderController(_settings);
            _idleIcon = TrayIconFactory.Create(false);
            _recordingIcon = TrayIconFactory.Create(true);

            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiFonts.Default;
            Text = "飞书会议纪要快捷键";
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            Size = new Size(0, 0);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _idleIcon;
            _notifyIcon.Text = "飞书会议纪要快捷键";
            _notifyIcon.Visible = true;
            _notifyIcon.ContextMenuStrip = BuildContextMenu();
            _notifyIcon.DoubleClick += delegate { ToggleStatusWindow(); };

            _statusForm = new RecordingStatusForm();
            _statusForm.StopRequested += delegate
            {
                ToggleRecordingAsync().ContinueWith(ShowUnhandledError, TaskScheduler.FromCurrentSynchronizationContext());
            };
            _statusForm.HideRequested += delegate
            {
                _settings.Status.ShowWindowWhileRecording = false;
                SaveSettingsQuietly();
                _statusForm.Hide();
            };

            _statusTimer = new System.Windows.Forms.Timer();
            _statusTimer.Interval = 1000;
            _statusTimer.Tick += delegate { UpdateRecordingUi(); };
            UpdateRecordingUi();

            _browserIdleTimer = new System.Windows.Forms.Timer();
            _browserIdleTimer.Tick += delegate
            {
                _browserIdleTimer.Stop();
                if (!_recording && !_busy)
                {
                    _edge.ReleaseBrowser();
                }
            };

            Load += delegate { RegisterConfiguredHotkey(); };
            Shown += delegate { Hide(); };
            FormClosing += OnFormClosing;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
            {
                ToggleRecordingAsync().ContinueWith(ShowUnhandledError, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }

            base.WndProc(ref m);
        }

        private ContextMenuStrip BuildContextMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Font = UiFonts.Default;
            menu.RenderMode = ToolStripRenderMode.System;
            menu.Items.Add("打开飞书妙记", null, delegate
            {
                OpenMinutesAsync().ContinueWith(ShowUnhandledError, TaskScheduler.FromCurrentSynchronizationContext());
            });
            menu.Items.Add("显示/隐藏飞书窗口", null, delegate { ToggleBrowserWindow(); });
            menu.Items.Add("切换录音  " + _settings.Hotkey.DisplayName, null, delegate
            {
                ToggleRecordingAsync().ContinueWith(ShowUnhandledError, TaskScheduler.FromCurrentSynchronizationContext());
            });
            menu.Items.Add("标记为未录音", null, delegate
            {
                _recording = false;
                _statusTimer.Stop();
                _statusForm.Hide();
                UpdateRecordingUi();
                ScheduleBrowserIdleRelease();
                ShowInfo("状态已重置", "下次按 Win+F10 会按“开始录音”处理。");
            });
            menu.Items.Add("显示/隐藏录音状态窗", null, delegate { ToggleStatusWindow(); });
            menu.Items.Add("设置快捷键", null, delegate { ShowHotkeySettings(); });
            menu.Items.Add("释放浏览器内存", null, delegate { ReleaseBrowserMemory(); });
            menu.Items.Add("重新加载配置", null, delegate { ReloadSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Close(); });
            return menu;
        }

        private void RegisterConfiguredHotkey()
        {
            string error;
            if (!TryRegisterHotkey(_settings.Hotkey, out error))
            {
                ShowError("快捷键注册失败", error);
                return;
            }

            ShowInfo("已启动", "按 " + _settings.Hotkey.DisplayName + " 开始/关闭飞书妙记录音。");
        }

        private bool TryRegisterHotkey(HotkeySettings hotkey, out string error)
        {
            UnregisterHotKey(Handle, HotkeyId);

            var modifiers = NativeHotkeyModifiers.None;
            foreach (var modifier in hotkey.Modifiers)
            {
                if (EqualsIgnoreCase(modifier, "Alt"))
                {
                    modifiers |= NativeHotkeyModifiers.Alt;
                }
                else if (EqualsIgnoreCase(modifier, "Ctrl") || EqualsIgnoreCase(modifier, "Control"))
                {
                    modifiers |= NativeHotkeyModifiers.Control;
                }
                else if (EqualsIgnoreCase(modifier, "Shift"))
                {
                    modifiers |= NativeHotkeyModifiers.Shift;
                }
                else if (EqualsIgnoreCase(modifier, "Win") || EqualsIgnoreCase(modifier, "Windows"))
                {
                    modifiers |= NativeHotkeyModifiers.Win;
                }
            }

            Keys key;
            if (!Enum.TryParse(hotkey.Key, true, out key))
            {
                error = "配置里的按键“" + hotkey.Key + "”不是有效 Windows 按键。";
                return false;
            }

            if (RegisterHotKey(Handle, HotkeyId, (uint)modifiers, (uint)key))
            {
                error = "";
                return true;
            }

            var win32 = new Win32Exception(Marshal.GetLastWin32Error());
            error = hotkey.DisplayName + " 可能已被其他程序占用。系统返回：" + win32.Message;
            return false;
        }

        private async Task OpenMinutesAsync()
        {
            try
            {
                CancelBrowserIdleRelease();
                await _edge.EnsureOpenAsync(CancellationToken.None);
                ShowInfo("飞书妙记已打开", "首次使用请登录并允许麦克风权限。");
            }
            catch (Exception ex)
            {
                ShowError("打开失败", ex.Message);
            }
        }

        private async Task ToggleRecordingAsync()
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            try
            {
                CancelBrowserIdleRelease();
                await _edge.EnsureOpenAsync(CancellationToken.None);
                var intent = _recording ? RecordingIntent.Stop : RecordingIntent.Start;
                var result = await _edge.ToggleRecordingAsync(intent, CancellationToken.None);

                if (!result.Ok)
                {
                    ShowError(result.Title, result.Message);
                    return;
                }

                _recording = intent == RecordingIntent.Start;
                if (_recording)
                {
                    _recordingStartedAt = DateTime.Now;
                    _statusTimer.Start();
                    _edge.HideBrowserWindow();
                }
                else
                {
                    _statusTimer.Stop();
                    if (CanAutoReleaseBrowser(result))
                    {
                        ScheduleBrowserIdleRelease();
                    }
                }
                UpdateRecordingUi();
                ShowInfo(result.Title, result.Message);
            }
            catch (Exception ex)
            {
                ShowError("操作失败", ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        private void ReloadSettings()
        {
            try
            {
                _settings = AppSettings.Load();
                CancelBrowserIdleRelease();
                _edge.Dispose();
                _edge = new WebRecorderController(_settings);
                RegisterConfiguredHotkey();
                RefreshTrayMenu();
                ShowInfo("配置已重载", "新的网址、按钮文案和快捷键已生效。");
            }
            catch (Exception ex)
            {
                ShowError("配置读取失败", ex.Message);
            }
        }

        private void ShowHotkeySettings()
        {
            using (var dialog = new HotkeyCaptureForm(_settings.Hotkey))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                var previousHotkey = _settings.Hotkey;
                _settings.Hotkey = dialog.SelectedHotkey;

                string error;
                if (!TryRegisterHotkey(_settings.Hotkey, out error))
                {
                    _settings.Hotkey = previousHotkey;
                    TryRegisterHotkey(_settings.Hotkey, out error);
                    ShowError("快捷键不可用", "新快捷键已被占用或无效，已恢复原快捷键。");
                    return;
                }

                try
                {
                    _settings.Save();
                    RefreshTrayMenu();
                    ShowInfo("快捷键已更新", _settings.Hotkey.DisplayName + " 已生效。");
                }
                catch (Exception ex)
                {
                    ShowError("配置保存失败", ex.Message);
                }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _idleIcon.Dispose();
            _recordingIcon.Dispose();
            _statusTimer.Dispose();
            _statusForm.Dispose();
            _browserIdleTimer.Dispose();

            if (_edge != null)
            {
                _edge.Dispose();
            }
        }

        private void ShowUnhandledError(Task task)
        {
            if (task != null && task.Exception != null)
            {
                ShowError("操作失败", task.Exception.GetBaseException().Message);
            }
        }

        private void ToggleStatusWindow()
        {
            _settings.Status.ShowWindowWhileRecording = !_statusForm.Visible;
            SaveSettingsQuietly();

            if (_settings.Status.ShowWindowWhileRecording)
            {
                _statusForm.ShowNearTray();
                _statusForm.Activate();
            }
            else
            {
                _statusForm.Hide();
            }
        }

        private void ToggleBrowserWindow()
        {
            CancelBrowserIdleRelease();
            _edge.ToggleBrowserWindow();
        }

        private void ReleaseBrowserMemory()
        {
            if (_recording)
            {
                ShowInfo("正在录音", "录音期间会保持飞书妙记页面，以免影响录音。");
                return;
            }

            CancelBrowserIdleRelease();
            _edge.ReleaseBrowser();
            ShowInfo("浏览器内存已释放", "下次按快捷键会自动重新打开飞书妙记，登录态仍会保留。");
        }

        private void ScheduleBrowserIdleRelease()
        {
            var seconds = _settings.Browser.CloseWebViewAfterStopSeconds;
            if (seconds <= 0)
            {
                return;
            }

            _browserIdleTimer.Stop();
            _browserIdleTimer.Interval = Math.Max(1000, Math.Min(seconds, 3600) * 1000);
            _browserIdleTimer.Start();
        }

        private static bool CanAutoReleaseBrowser(RecordingResult result)
        {
            return result != null && result.Ok;
        }

        private void CancelBrowserIdleRelease()
        {
            if (_browserIdleTimer != null)
            {
                _browserIdleTimer.Stop();
            }
        }

        private void RefreshTrayMenu()
        {
            var oldMenu = _notifyIcon.ContextMenuStrip;
            _notifyIcon.ContextMenuStrip = BuildContextMenu();
            if (oldMenu != null)
            {
                oldMenu.Dispose();
            }
        }

        private void UpdateRecordingUi()
        {
            var elapsed = _recording ? DateTime.Now - _recordingStartedAt : TimeSpan.Zero;
            var text = _recording
                ? "录音中 " + elapsed.ToString(@"hh\:mm\:ss")
                : "未录音";

            _notifyIcon.Text = TrimNotifyText("飞书会议纪要 - " + text);
            _notifyIcon.Icon = _recording ? _recordingIcon : _idleIcon;
            _statusForm.SetState(_recording, elapsed);

            if (_recording && _settings.Status.ShowWindowWhileRecording && !_statusForm.Visible)
            {
                _statusForm.ShowNearTray();
            }
            else if (!_recording)
            {
                _statusForm.Hide();
            }
        }

        private void SaveSettingsQuietly()
        {
            try
            {
                _settings.Save();
            }
            catch
            {
            }
        }

        private static string TrimNotifyText(string text)
        {
            return text.Length <= 63 ? text : text.Substring(0, 63);
        }

        private void ShowInfo(string title, string message)
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.ShowBalloonTip(3500);
        }

        private void ShowError(string title, string message)
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.ShowBalloonTip(5500);
        }

        private static bool EqualsIgnoreCase(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }

    [Flags]
    internal enum NativeHotkeyModifiers : uint
    {
        None = 0,
        Alt = 0x0001,
        Control = 0x0002,
        Shift = 0x0004,
        Win = 0x0008
    }

    internal sealed class AppSettings
    {
        private static string _loadedPath;

        public string TargetUrl { get; set; }
        public BrowserSettings Browser { get; set; }
        public AutomationSettings Automation { get; set; }
        public HotkeySettings Hotkey { get; set; }
        public StatusSettings Status { get; set; }

        public AppSettings()
        {
            TargetUrl = "https://minutes.feishu.cn/minutes/home?op_tracking=appstore";
            Browser = new BrowserSettings();
            Automation = new AutomationSettings();
            Hotkey = new HotkeySettings();
            Status = new StatusSettings();
        }

        public static AppSettings Load()
        {
            var appDir = AppDomain.CurrentDomain.BaseDirectory;
            var localFile = Path.Combine(appDir, "appsettings.json");
            var userDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FeishuMinutesHotkey");
            var userFile = Path.Combine(userDir, "appsettings.json");

            var path = File.Exists(localFile) ? localFile : userFile;
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(userDir);
                var defaults = new AppSettings();
                File.WriteAllText(userFile, defaults.ToJson(), Encoding.UTF8);
                path = userFile;
            }

            var serializer = new JavaScriptSerializer();
            var settings = serializer.Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8)) ?? new AppSettings();
            settings.Normalize();
            _loadedPath = path;
            return settings;
        }

        public void Save()
        {
            Normalize();
            var path = _loadedPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, ToPrettyJson(), Encoding.UTF8);
            _loadedPath = path;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(TargetUrl))
            {
                TargetUrl = "https://minutes.feishu.cn/minutes/home?op_tracking=appstore";
            }
            else
            {
                TargetUrl = TargetUrl.Trim();
            }

            if (Browser == null)
            {
                Browser = new BrowserSettings();
            }
            if (Automation == null)
            {
                Automation = new AutomationSettings();
            }
            if (Hotkey == null)
            {
                Hotkey = new HotkeySettings();
            }
            if (Status == null)
            {
                Status = new StatusSettings();
            }

            if (string.IsNullOrWhiteSpace(Browser.UserDataDir))
            {
                Browser.UserDataDir = "%APPDATA%\\FeishuMinutesHotkey\\EdgeProfile";
            }
            Browser.UserDataDir = ExpandPath(Browser.UserDataDir);
            Browser.ExecutablePath = ExpandPath(Browser.ExecutablePath);
            if (Browser.RemoteDebuggingPort <= 0)
            {
                Browser.RemoteDebuggingPort = 55210;
            }
            if (Browser.CloseWebViewAfterStopSeconds < 0)
            {
                Browser.CloseWebViewAfterStopSeconds = 0;
            }
            if (Browser.CloseWebViewAfterStopSeconds > 3600)
            {
                Browser.CloseWebViewAfterStopSeconds = 3600;
            }
            if (Automation.StartTexts == null || Automation.StartTexts.Length == 0)
            {
                Automation.StartTexts = new[] { "开始录音", "录音", "记录面聊", "记录" };
            }
            if (Automation.StopTexts == null || Automation.StopTexts.Length == 0)
            {
                Automation.StopTexts = new[] { "停止录音", "结束录音", "关闭录音", "停止" };
            }
            if (Automation.ConfirmStopTexts == null || Automation.ConfirmStopTexts.Length == 0)
            {
                Automation.ConfirmStopTexts = new[] { "关闭", "结束并保存", "结束录音", "确定" };
            }
            if (Hotkey.Modifiers == null || Hotkey.Modifiers.Length == 0)
            {
                Hotkey.Modifiers = new[] { "Win" };
            }
            if (string.IsNullOrWhiteSpace(Hotkey.Key))
            {
                Hotkey.Key = "F10";
            }
        }

        private string ToJson()
        {
            return new JavaScriptSerializer().Serialize(this);
        }

        private string ToPrettyJson()
        {
            return "{\r\n" +
                "  \"TargetUrl\": " + JsonString(TargetUrl) + ",\r\n" +
                "  \"Browser\": {\r\n" +
                "    \"ExecutablePath\": " + JsonString(Browser.ExecutablePath) + ",\r\n" +
                "    \"UserDataDir\": " + JsonString(Browser.UserDataDir) + ",\r\n" +
                "    \"RemoteDebuggingPort\": " + Browser.RemoteDebuggingPort + ",\r\n" +
                "    \"AutoAllowMediaPermission\": " + JsonBool(Browser.AutoAllowMediaPermission) + ",\r\n" +
                "    \"CloseEdgeOnExit\": " + JsonBool(Browser.CloseEdgeOnExit) + ",\r\n" +
                "    \"CloseWebViewAfterStopSeconds\": " + Browser.CloseWebViewAfterStopSeconds + "\r\n" +
                "  },\r\n" +
                "  \"Automation\": {\r\n" +
                "    \"StartTexts\": " + JsonArray(Automation.StartTexts) + ",\r\n" +
                "    \"StopTexts\": " + JsonArray(Automation.StopTexts) + ",\r\n" +
                "    \"ConfirmStopTexts\": " + JsonArray(Automation.ConfirmStopTexts) + ",\r\n" +
                "    \"StopConfirmDelayMs\": " + Automation.StopConfirmDelayMs + "\r\n" +
                "  },\r\n" +
                "  \"Hotkey\": {\r\n" +
                "    \"Modifiers\": " + JsonArray(Hotkey.Modifiers) + ",\r\n" +
                "    \"Key\": " + JsonString(Hotkey.Key) + "\r\n" +
                "  },\r\n" +
                "  \"Status\": {\r\n" +
                "    \"ShowWindowWhileRecording\": " + JsonBool(Status.ShowWindowWhileRecording) + "\r\n" +
                "  }\r\n" +
                "}\r\n";
        }

        private static string JsonString(string value)
        {
            return new JavaScriptSerializer().Serialize(value ?? "");
        }

        private static string JsonArray(string[] values)
        {
            return new JavaScriptSerializer().Serialize(values ?? new string[0]);
        }

        private static string JsonBool(bool value)
        {
            return value ? "true" : "false";
        }

        private static string ExpandPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "";
            }

            var expanded = Environment.ExpandEnvironmentVariables(value.Trim());
            return Path.GetFullPath(expanded);
        }
    }

    internal sealed class BrowserSettings
    {
        public string ExecutablePath { get; set; }
        public string UserDataDir { get; set; }
        public int RemoteDebuggingPort { get; set; }
        public bool AutoAllowMediaPermission { get; set; }
        public bool CloseEdgeOnExit { get; set; }
        public int CloseWebViewAfterStopSeconds { get; set; }

        public BrowserSettings()
        {
            ExecutablePath = "";
            UserDataDir = "%APPDATA%\\FeishuMinutesHotkey\\EdgeProfile";
            RemoteDebuggingPort = 55210;
            AutoAllowMediaPermission = true;
            CloseEdgeOnExit = false;
            CloseWebViewAfterStopSeconds = 10;
        }
    }

    internal sealed class AutomationSettings
    {
        public string[] StartTexts { get; set; }
        public string[] StopTexts { get; set; }
        public string[] ConfirmStopTexts { get; set; }
        public int StopConfirmDelayMs { get; set; }

        public AutomationSettings()
        {
            StartTexts = new[] { "开始录音", "录音", "记录面聊", "记录" };
            StopTexts = new[] { "停止录音", "结束录音", "关闭录音", "停止" };
            ConfirmStopTexts = new[] { "关闭", "结束并保存", "结束录音", "确定" };
            StopConfirmDelayMs = 650;
        }
    }

    internal sealed class HotkeySettings
    {
        public string[] Modifiers { get; set; }
        public string Key { get; set; }

        public HotkeySettings()
        {
            Modifiers = new[] { "Win" };
            Key = "F10";
        }

        public string DisplayName
        {
            get
            {
                var parts = new List<string>();
                if (Modifiers != null)
                {
                    parts.AddRange(Modifiers);
                }
                parts.Add(Key);
                return string.Join(" + ", parts.ToArray());
            }
        }
    }

    internal sealed class StatusSettings
    {
        public bool ShowWindowWhileRecording { get; set; }

        public StatusSettings()
        {
            ShowWindowWhileRecording = true;
        }
    }

    internal sealed class WebRecorderController : IDisposable
    {
        private readonly AppSettings _settings;
        private BrowserHostForm _browser;

        public WebRecorderController(AppSettings settings)
        {
            _settings = settings;
        }

        public async Task EnsureOpenAsync(CancellationToken cancellationToken)
        {
            if (_browser == null || _browser.IsDisposed)
            {
                _browser = new BrowserHostForm();
            }

            await _browser.EnsureReadyAsync(_settings, cancellationToken);
        }

        public async Task<RecordingResult> ToggleRecordingAsync(RecordingIntent intent, CancellationToken cancellationToken)
        {
            await EnsureOpenAsync(cancellationToken);
            return await _browser.ToggleRecordingAsync(intent, _settings.Automation, cancellationToken);
        }

        public string[] DebugElementNames()
        {
            return new[] { "WebView2 mode" };
        }

        public void Dispose()
        {
            ReleaseBrowser();
        }

        public void ReleaseBrowser()
        {
            if (_browser != null && !_browser.IsDisposed)
            {
                _browser.CloseForRelease();
            }

            _browser = null;
            NativeMemory.Trim();
        }

        public void ToggleBrowserWindow()
        {
            if (_browser == null || _browser.IsDisposed)
            {
                EnsureOpenAsync(CancellationToken.None).ContinueWith(delegate { }, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }

            if (_browser.Visible)
            {
                _browser.Hide();
            }
            else
            {
                _browser.ShowBrowser();
            }
        }

        public void HideBrowserWindow()
        {
            if (_browser != null && !_browser.IsDisposed)
            {
                _browser.Hide();
            }
        }

        public async Task<string> DumpVisibleControlsAsync()
        {
            await EnsureOpenAsync(CancellationToken.None);
            return await _browser.DumpVisibleControlsAsync();
        }
    }

    internal sealed class BrowserHostForm : Form
    {
        private readonly WebView2 _webView;
        private bool _initialized;
        private bool _releaseClosing;
        private string _loadedUrl;

        public BrowserHostForm()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiFonts.Default;
            Text = "飞书妙记";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1120, 760);
            ShowInTaskbar = true;

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            Controls.Add(_webView);
        }

        public async Task EnsureReadyAsync(AppSettings settings, CancellationToken cancellationToken)
        {
            if (!_initialized)
            {
                Directory.CreateDirectory(settings.Browser.UserDataDir);
                var environment = await CoreWebView2Environment.CreateAsync(
                    null,
                    settings.Browser.UserDataDir);

                await _webView.EnsureCoreWebView2Async(environment);
                _webView.CoreWebView2.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs e)
                {
                    if (e.PermissionKind == CoreWebView2PermissionKind.Microphone ||
                        e.PermissionKind == CoreWebView2PermissionKind.Camera)
                    {
                        e.State = CoreWebView2PermissionState.Allow;
                    }
                };
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _initialized = true;
            }

            var mustNavigate = !string.Equals(_loadedUrl, settings.TargetUrl, StringComparison.OrdinalIgnoreCase);
            if (!Visible && (!_initialized || mustNavigate))
            {
                ShowBrowser();
            }

            if (mustNavigate)
            {
                var loaded = new TaskCompletionSource<bool>();
                EventHandler<CoreWebView2NavigationCompletedEventArgs> handler = null;
                handler = delegate
                {
                    _webView.NavigationCompleted -= handler;
                    loaded.TrySetResult(true);
                };

                _webView.NavigationCompleted += handler;
                _webView.CoreWebView2.Navigate(settings.TargetUrl);
                _loadedUrl = settings.TargetUrl;

                var timeout = new System.Windows.Forms.Timer();
                timeout.Interval = 30000;
                timeout.Tick += delegate
                {
                    timeout.Stop();
                    loaded.TrySetException(new TimeoutException("飞书妙记页面加载超时。"));
                };
                timeout.Start();

                using (cancellationToken.Register(delegate { loaded.TrySetCanceled(); }))
                {
                    try
                    {
                        await loaded.Task;
                    }
                    finally
                    {
                        timeout.Stop();
                        timeout.Dispose();
                    }
                }
            }
        }

        public void ShowBrowser()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        public void CloseForRelease()
        {
            _releaseClosing = true;
            try
            {
                if (_initialized && _webView.CoreWebView2 != null)
                {
                    try
                    {
                        _webView.CoreWebView2.Stop();
                    }
                    catch
                    {
                    }

                    try
                    {
                        _webView.CoreWebView2.Navigate("about:blank");
                    }
                    catch
                    {
                    }
                }

                Close();
            }
            finally
            {
                Dispose();
            }
        }

        public async Task<RecordingResult> ToggleRecordingAsync(RecordingIntent intent, AutomationSettings settings, CancellationToken cancellationToken)
        {
            if (!_initialized)
            {
                return new RecordingResult(false, "页面未就绪", "飞书妙记页面还没有初始化完成。");
            }

            if (intent == RecordingIntent.Start)
            {
                return await ExecuteClickScriptAsync(
                    settings.StartTexts,
                    "已尝试开始录音",
                    "没有找到录音按钮",
                    "请确认已经登录飞书妙记，并且页面里能看到“录音/开始录音”。");
            }

            var stop = await ExecuteClickScriptAsync(
                settings.StopTexts,
                "已点击停止录音",
                "没有找到停止按钮",
                "请确认当前飞书妙记页面正在录音。");
            if (!stop.Ok)
            {
                return stop;
            }

            await Task.Delay(Math.Max(100, Math.Min(settings.StopConfirmDelayMs, 3000)), cancellationToken);
            var confirm = await ExecuteClickScriptAsync(
                settings.ConfirmStopTexts,
                "已尝试关闭录音",
                "没有找到确认按钮",
                "已点击停止录音；如果页面仍弹出确认框，请手动点“关闭/结束”。");

            if (!confirm.Ok)
            {
                return new RecordingResult(true, "已尝试关闭录音", stop.Message + "；" + confirm.Message);
            }

            return new RecordingResult(true, "已尝试关闭录音", stop.Message + "，并确认：" + confirm.Message);
        }

        private async Task<RecordingResult> ExecuteClickScriptAsync(string[] texts, string okTitle, string failTitle, string failMessage)
        {
            var raw = await _webView.CoreWebView2.ExecuteScriptAsync(RecorderAutomation.BuildClickScript(texts, okTitle, failTitle, failMessage));
            var serializer = new JavaScriptSerializer();
            var json = serializer.DeserializeObject(raw) as string;
            if (string.IsNullOrWhiteSpace(json))
            {
                return new RecordingResult(false, "脚本无返回", "请确认飞书妙记页面已经加载完成。");
            }

            return RecordingResult.FromJson(json);
        }

        public async Task<string> DumpVisibleControlsAsync()
        {
            var raw = await _webView.CoreWebView2.ExecuteScriptAsync(RecorderAutomation.BuildDumpScript());
            return new JavaScriptSerializer().DeserializeObject(raw) as string ?? "";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_releaseClosing && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _webView.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    internal sealed class HotkeyCaptureForm : Form
    {
        private readonly Label _valueLabel;
        private readonly Button _saveButton;
        private HotkeySettings _selectedHotkey;

        public HotkeyCaptureForm(HotkeySettings current)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiFonts.Default;
            Text = "设置快捷键";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(310, 126);
            KeyPreview = true;

            var hint = new Label();
            hint.AutoSize = false;
            hint.Text = "按下新的组合键";
            hint.Location = new Point(16, 14);
            hint.Size = new Size(270, 22);
            Controls.Add(hint);

            _valueLabel = new Label();
            _valueLabel.BorderStyle = BorderStyle.FixedSingle;
            _valueLabel.TextAlign = ContentAlignment.MiddleCenter;
            _valueLabel.Location = new Point(16, 42);
            _valueLabel.Size = new Size(278, 28);
            Controls.Add(_valueLabel);

            _saveButton = new Button();
            _saveButton.Text = "保存";
            _saveButton.Location = new Point(138, 86);
            _saveButton.Size = new Size(75, 26);
            _saveButton.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_saveButton);

            var cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Location = new Point(219, 86);
            cancelButton.Size = new Size(75, 26);
            cancelButton.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(cancelButton);

            AcceptButton = _saveButton;
            CancelButton = cancelButton;

            _selectedHotkey = CloneHotkey(current);
            UpdateDisplay();

            KeyDown += OnKeyDown;
        }

        public HotkeySettings SelectedHotkey
        {
            get { return _selectedHotkey; }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu ||
                key == Keys.LWin || key == Keys.RWin)
            {
                return;
            }

            var modifiers = new List<string>();
            if (e.Control)
            {
                modifiers.Add("Ctrl");
            }
            if (e.Alt)
            {
                modifiers.Add("Alt");
            }
            if (e.Shift)
            {
                modifiers.Add("Shift");
            }
            if (IsKeyDown(Keys.LWin) || IsKeyDown(Keys.RWin))
            {
                modifiers.Add("Win");
            }

            if (modifiers.Count == 0)
            {
                _valueLabel.Text = "请至少包含 Ctrl、Alt、Shift 或 Win";
                _saveButton.Enabled = false;
                e.SuppressKeyPress = true;
                return;
            }

            _selectedHotkey = new HotkeySettings();
            _selectedHotkey.Modifiers = modifiers.ToArray();
            _selectedHotkey.Key = key.ToString();
            UpdateDisplay();
            e.SuppressKeyPress = true;
        }

        private void UpdateDisplay()
        {
            _valueLabel.Text = _selectedHotkey.DisplayName;
            _saveButton.Enabled = _selectedHotkey.Modifiers != null && _selectedHotkey.Modifiers.Length > 0 &&
                                  !string.IsNullOrWhiteSpace(_selectedHotkey.Key);
        }

        private static HotkeySettings CloneHotkey(HotkeySettings source)
        {
            var clone = new HotkeySettings();
            if (source != null)
            {
                clone.Key = source.Key;
                clone.Modifiers = source.Modifiers == null ? new string[0] : (string[])source.Modifiers.Clone();
            }
            return clone;
        }

        private static bool IsKeyDown(Keys key)
        {
            return (GetAsyncKeyState((int)key) & 0x8000) != 0;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
    }

    internal sealed class RecordingStatusForm : Form
    {
        private readonly Label _statusLabel;
        private readonly Label _timeLabel;
        private readonly Button _stopButton;
        private readonly Button _hideButton;
        private bool _dragging;
        private Point _dragOffset;

        public event EventHandler StopRequested;
        public event EventHandler HideRequested;

        public RecordingStatusForm()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiFonts.Default;
            Text = "飞书会议纪要";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(230, 72);
            BackColor = Color.FromArgb(30, 30, 34);
            ForeColor = Color.White;

            _statusLabel = new Label();
            _statusLabel.AutoSize = false;
            _statusLabel.Location = new Point(14, 10);
            _statusLabel.Size = new Size(116, 22);
            _statusLabel.Font = UiFonts.DefaultBold;
            Controls.Add(_statusLabel);

            _timeLabel = new Label();
            _timeLabel.AutoSize = false;
            _timeLabel.Location = new Point(14, 36);
            _timeLabel.Size = new Size(100, 22);
            _timeLabel.Font = UiFonts.Timer;
            Controls.Add(_timeLabel);

            _stopButton = new Button();
            _stopButton.Text = "停止";
            _stopButton.Location = new Point(128, 11);
            _stopButton.Size = new Size(42, 48);
            _stopButton.Click += delegate
            {
                var handler = StopRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_stopButton);

            _hideButton = new Button();
            _hideButton.Text = "收起";
            _hideButton.Location = new Point(176, 11);
            _hideButton.Size = new Size(42, 48);
            _hideButton.Click += delegate
            {
                var handler = HideRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_hideButton);

            MouseDown += BeginDrag;
            MouseMove += DragWindow;
            MouseUp += EndDrag;
            foreach (Control control in Controls)
            {
                if (control is Button)
                {
                    continue;
                }
                control.MouseDown += BeginDrag;
                control.MouseMove += DragWindow;
                control.MouseUp += EndDrag;
            }
        }

        public void SetState(bool recording, TimeSpan elapsed)
        {
            _statusLabel.Text = recording ? "● 录音中" : "未录音";
            _statusLabel.ForeColor = recording ? Color.FromArgb(255, 82, 82) : Color.White;
            _timeLabel.Text = recording ? elapsed.ToString(@"hh\:mm\:ss") : "--:--:--";
            _stopButton.Enabled = recording;
        }

        public void ShowNearTray()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            Show();
        }

        private void BeginDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            _dragging = true;
            _dragOffset = e.Location;
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (!_dragging)
            {
                return;
            }

            var screen = PointToScreen(e.Location);
            Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
        }

        private void EndDrag(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }
    }

    internal static class TrayIconFactory
    {
        public static Icon Create(bool recording)
        {
            var sizes = new[] { 16, 20, 24, 32, 40, 48, 64 };
            var images = new List<IconImage>();
            foreach (var size in sizes)
            {
                images.Add(new IconImage(size, RenderPng(size, recording)));
            }

            using (var stream = new MemoryStream())
            {
                var writer = new BinaryWriter(stream);
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)images.Count);

                var offset = 6 + images.Count * 16;
                foreach (var image in images)
                {
                    writer.Write(image.Size >= 256 ? (byte)0 : (byte)image.Size);
                    writer.Write(image.Size >= 256 ? (byte)0 : (byte)image.Size);
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write((uint)image.Data.Length);
                    writer.Write((uint)offset);
                    offset += image.Data.Length;
                }

                foreach (var image in images)
                {
                    writer.Write(image.Data);
                }
                writer.Flush();
                stream.Position = 0;

                using (var icon = new Icon(stream))
                {
                    return (Icon)icon.Clone();
                }
            }
        }

        private static byte[] RenderPng(int size, bool recording)
        {
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.Clear(Color.Transparent);
                using (var back = new SolidBrush(recording ? Color.FromArgb(180, 0, 0) : Color.FromArgb(52, 96, 180)))
                using (var dot = new SolidBrush(recording ? Color.FromArgb(255, 64, 64) : Color.White))
                using (var pen = new Pen(Color.White, Math.Max(1.25F, size * 0.07F)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;

                    var padding = Math.Max(1.0F, size * 0.08F);
                    graphics.FillEllipse(back, padding, padding, size - padding * 2, size - padding * 2);
                    if (recording)
                    {
                        var dotPadding = size * 0.31F;
                        graphics.FillEllipse(dot, dotPadding, dotPadding, size - dotPadding * 2, size - dotPadding * 2);
                    }
                    else
                    {
                        graphics.DrawLine(pen, size * 0.34F, size * 0.34F, size * 0.34F, size * 0.66F);
                        graphics.DrawLine(pen, size * 0.50F, size * 0.25F, size * 0.50F, size * 0.75F);
                        graphics.DrawLine(pen, size * 0.66F, size * 0.34F, size * 0.66F, size * 0.66F);
                    }
                }

                using (var png = new MemoryStream())
                {
                    bitmap.Save(png, ImageFormat.Png);
                    return png.ToArray();
                }
            }
        }

        private sealed class IconImage
        {
            public IconImage(int size, byte[] data)
            {
                Size = size;
                Data = data;
            }

            public int Size { get; private set; }
            public byte[] Data { get; private set; }
        }
    }


    internal static class RecorderAutomation
    {
        public static string BuildDumpScript()
        {
            return @"
(function () {
  var isVisible = function (element) {
    if (!element || !(element instanceof HTMLElement)) return false;
    var rect = element.getBoundingClientRect();
    var style = window.getComputedStyle(element);
    return rect.width > 0 && rect.height > 0 && style.display !== 'none' && style.visibility !== 'hidden' && Number(style.opacity || '1') > 0;
  };
  var textOf = function (element) {
    return String([
      element.innerText, element.textContent, element.getAttribute('aria-label'),
      element.getAttribute('title'), element.getAttribute('data-testid'), element.value
    ].filter(Boolean).join(' ')).replace(/\s+/g, ' ').trim();
  };
  var result = [];
  Array.prototype.slice.call(document.querySelectorAll(""button,[role='button'],a,input,[aria-label],[title],[data-testid]"")).forEach(function (element) {
    if (!isVisible(element)) return;
    var text = textOf(element);
    if (!text) return;
    if (result.indexOf(text) < 0) result.push(text);
  });
  return JSON.stringify({
    url: location.href,
    title: document.title,
    controls: result.slice(0, 80)
  });
})()";
        }

        public static string BuildClickScript(string[] texts, string okTitle, string failTitle, string failMessage)
        {
            var serializer = new JavaScriptSerializer();
            var serializedTexts = serializer.Serialize(texts ?? new string[0]);
            return @"
(function () {
  var texts = " + serializedTexts + @";
  var normalize = function (value) { return String(value || '').replace(/\s+/g, '').trim(); };
  var isVisible = function (element) {
    if (!element || !(element instanceof HTMLElement)) return false;
    var rect = element.getBoundingClientRect();
    var style = window.getComputedStyle(element);
    return rect.width > 0 && rect.height > 0 && style.display !== 'none' && style.visibility !== 'hidden' && Number(style.opacity || '1') > 0;
  };
  var textOf = function (element) { return normalize([
    element.innerText, element.textContent, element.getAttribute('aria-label'),
    element.getAttribute('title'), element.getAttribute('data-testid'), element.value
  ].filter(Boolean).join(' ')); };
  var clickableOf = function (element) { return element.closest(""button,[role='button'],a,[tabindex]"") || element; };
  var allCandidates = function () { return Array.prototype.slice.call(document.querySelectorAll(""button,[role='button'],a,input,[tabindex],[aria-label],[title],[data-testid]"")); };
  var needles = texts.map(normalize).filter(Boolean);
  var hits = [];
  allCandidates().forEach(function (element) {
    if (!isVisible(element)) return;
    var text = textOf(element);
    if (!text) return;
    if (text.length > 80) return;
    if (/开始新录音|新的录音|其它录音|其他录音|新录音|最近创建|共享内容回收站|个人热词|不限归属|\d{4}年/.test(text)) return;
    var needle = null;
    for (var i = 0; i < needles.length; i++) {
      var contains = text.indexOf(needles[i]) >= 0 && text.length <= needles[i].length + 8;
      if (text === needles[i] || contains) { needle = needles[i]; break; }
    }
    if (!needle) return;
    var clickable = clickableOf(element);
    if (!isVisible(clickable)) return;
    var tag = clickable.tagName.toLowerCase();
    var score = 0;
    if (tag === 'button') score += 12;
    if (clickable.getAttribute('role') === 'button') score += 10;
    if (clickable.hasAttribute('aria-label')) score += 4;
    if (/录音|记录|record/i.test(text)) score += 6;
    if (text === needle) score += 8;
    score -= Math.min(10, Math.floor(text.length / 6));
    hits.push({ element: clickable, text: text, score: score });
  });
  hits.sort(function (a, b) { return b.score - a.score; });
  if (!hits[0]) {
    return JSON.stringify({ ok: false, title: " + serializer.Serialize(failTitle) + @", message: " + serializer.Serialize(failMessage) + @" });
  }
  var item = hits[0];
  item.element.scrollIntoView({ block: 'center', inline: 'center' });
  item.element.dispatchEvent(new MouseEvent('pointerdown', { bubbles: true, cancelable: true, view: window }));
  item.element.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window }));
  item.element.click();
  item.element.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window }));
  item.element.dispatchEvent(new MouseEvent('pointerup', { bubbles: true, cancelable: true, view: window }));
  return JSON.stringify({ ok: true, title: " + serializer.Serialize(okTitle) + @", message: '已点击：' + item.text });
})()";
        }

        public static string BuildScript(RecordingIntent intent, AutomationSettings settings)
        {
            var serializer = new JavaScriptSerializer();
            var startTexts = serializer.Serialize(settings.StartTexts);
            var stopTexts = serializer.Serialize(settings.StopTexts);
            var confirmStopTexts = serializer.Serialize(settings.ConfirmStopTexts);
            var delay = Math.Max(100, Math.Min(settings.StopConfirmDelayMs, 3000));
            var mode = intent == RecordingIntent.Start ? "start" : "stop";

            var js = new StringBuilder();
            js.AppendLine("(async function () {");
            js.AppendLine("  var mode = " + serializer.Serialize(mode) + ";");
            js.AppendLine("  var startTexts = " + startTexts + ";");
            js.AppendLine("  var stopTexts = " + stopTexts + ";");
            js.AppendLine("  var confirmStopTexts = " + confirmStopTexts + ";");
            js.AppendLine("  var stopConfirmDelayMs = " + delay + ";");
            js.AppendLine("  var sleep = function (ms) { return new Promise(function (resolve) { setTimeout(resolve, ms); }); };");
            js.AppendLine("  var normalize = function (value) { return String(value || '').replace(/\\s+/g, '').trim(); };");
            js.AppendLine("  var isVisible = function (element) {");
            js.AppendLine("    if (!element || !(element instanceof HTMLElement)) return false;");
            js.AppendLine("    var rect = element.getBoundingClientRect();");
            js.AppendLine("    var style = window.getComputedStyle(element);");
            js.AppendLine("    return rect.width > 0 && rect.height > 0 && style.display !== 'none' && style.visibility !== 'hidden' && Number(style.opacity || '1') > 0;");
            js.AppendLine("  };");
            js.AppendLine("  var textOf = function (element) { return normalize([");
            js.AppendLine("    element.innerText, element.textContent, element.getAttribute('aria-label'),");
            js.AppendLine("    element.getAttribute('title'), element.getAttribute('data-testid'), element.value");
            js.AppendLine("  ].filter(Boolean).join(' ')); };");
            js.AppendLine("  var clickableOf = function (element) { return element.closest(\"button,[role='button'],a,[tabindex]\") || element; };");
            js.AppendLine("  var allCandidates = function () { return Array.prototype.slice.call(document.querySelectorAll(\"button,[role='button'],a,input,[tabindex],[aria-label],[title],[data-testid]\")); };");
            js.AppendLine("  var findByTexts = function (texts) {");
            js.AppendLine("    var needles = texts.map(normalize).filter(Boolean);");
            js.AppendLine("    var hits = [];");
            js.AppendLine("    allCandidates().forEach(function (element) {");
            js.AppendLine("      if (!isVisible(element)) return;");
            js.AppendLine("      var text = textOf(element);");
            js.AppendLine("      if (!text) return;");
            js.AppendLine("      if (text.length > 80) return;");
            js.AppendLine("      if (/开始新录音|新的录音|其它录音|其他录音|新录音|最近创建|共享内容回收站|个人热词|不限归属|\\d{4}年/.test(text)) return;");
            js.AppendLine("      var needle = null;");
            js.AppendLine("      for (var i = 0; i < needles.length; i++) {");
            js.AppendLine("        var contains = text.indexOf(needles[i]) >= 0 && text.length <= needles[i].length + 8;");
            js.AppendLine("        if (text === needles[i] || contains) { needle = needles[i]; break; }");
            js.AppendLine("      }");
            js.AppendLine("      if (!needle) return;");
            js.AppendLine("      var clickable = clickableOf(element);");
            js.AppendLine("      if (!isVisible(clickable)) return;");
            js.AppendLine("      var tag = clickable.tagName.toLowerCase();");
            js.AppendLine("      var score = 0;");
            js.AppendLine("      if (tag === 'button') score += 12;");
            js.AppendLine("      if (clickable.getAttribute('role') === 'button') score += 10;");
            js.AppendLine("      if (clickable.hasAttribute('aria-label')) score += 4;");
            js.AppendLine("      if (/录音|记录|record/i.test(text)) score += 6;");
            js.AppendLine("      if (text === needle) score += 8;");
            js.AppendLine("      score -= Math.min(10, Math.floor(text.length / 6));");
            js.AppendLine("      hits.push({ element: clickable, text: text, score: score });");
            js.AppendLine("    });");
            js.AppendLine("    hits.sort(function (a, b) { return b.score - a.score; });");
            js.AppendLine("    return hits[0] || null;");
            js.AppendLine("  };");
            js.AppendLine("  var clickItem = function (item) {");
            js.AppendLine("    item.element.scrollIntoView({ block: 'center', inline: 'center' });");
            js.AppendLine("    item.element.dispatchEvent(new MouseEvent('pointerdown', { bubbles: true, cancelable: true, view: window }));");
            js.AppendLine("    item.element.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, cancelable: true, view: window }));");
            js.AppendLine("    item.element.click();");
            js.AppendLine("    item.element.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, cancelable: true, view: window }));");
            js.AppendLine("    item.element.dispatchEvent(new MouseEvent('pointerup', { bubbles: true, cancelable: true, view: window }));");
            js.AppendLine("    return item.text;");
            js.AppendLine("  };");
            js.AppendLine("  if (mode === 'start') {");
            js.AppendLine("    var start = findByTexts(startTexts);");
            js.AppendLine("    if (!start) return JSON.stringify({ ok: false, title: '没有找到录音按钮', message: '请确认已经登录飞书妙记，并且页面里能看到“录音/开始录音”。' });");
            js.AppendLine("    var matched = clickItem(start);");
            js.AppendLine("    return JSON.stringify({ ok: true, title: '已尝试开始录音', message: '已点击：' + matched });");
            js.AppendLine("  }");
            js.AppendLine("  var stop = findByTexts(stopTexts);");
            js.AppendLine("  if (!stop) return JSON.stringify({ ok: false, title: '没有找到停止按钮', message: '请确认当前飞书妙记页面正在录音。也可以在托盘菜单点“标记为未录音”后重新开始。' });");
            js.AppendLine("  var firstMatched = clickItem(stop);");
            js.AppendLine("  await sleep(stopConfirmDelayMs);");
            js.AppendLine("  var confirm = findByTexts(confirmStopTexts);");
            js.AppendLine("  var confirmMatched = '';");
            js.AppendLine("  if (confirm) confirmMatched = clickItem(confirm);");
            js.AppendLine("  return JSON.stringify({ ok: true, title: '已尝试关闭录音', message: confirmMatched ? ('已点击：' + firstMatched + '，并确认：' + confirmMatched) : ('已点击：' + firstMatched + '。如果页面仍弹出确认框，请手动点“关闭/结束”。') });");
            js.AppendLine("})()");
            return js.ToString();
        }
    }

    internal enum RecordingIntent
    {
        Start,
        Stop
    }

    internal sealed class RecordingResult
    {
        public bool Ok;
        public string Title;
        public string Message;

        public RecordingResult(bool ok, string title, string message)
        {
            Ok = ok;
            Title = title;
            Message = message;
        }

        public static RecordingResult FromJson(string json)
        {
            var data = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (data == null)
            {
                return new RecordingResult(false, "结果解析失败", json);
            }

            var ok = data.ContainsKey("ok") && Convert.ToBoolean(data["ok"]);
            var title = data.ContainsKey("title") ? Convert.ToString(data["title"]) : "";
            var message = data.ContainsKey("message") ? Convert.ToString(data["message"]) : "";
            return new RecordingResult(ok, title, message);
        }
    }

    internal static class SelfTest
    {
        public static int Run(string reportPath)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var context = new SelfTestContext(reportPath);
            Application.Run(context);
            return context.ExitCode;
        }

        public static async Task<int> RunCoreAsync(string reportPath)
        {
            var report = new Dictionary<string, object>();
            WebRecorderController edge = null;
            HitServer server = null;
            var step = "start";
            try
            {
                report["step"] = step = "start hit server";
                server = new HitServer();
                report["step"] = step = "create settings";
                var settings = new AppSettings();
                settings.TargetUrl = BuildMockRecorderUrl(server.Port);
                settings.Browser.UserDataDir = Path.Combine(Path.GetTempPath(), "FeishuMinutesHotkeySelfTest-" + Guid.NewGuid().ToString("N"));
                settings.Browser.RemoteDebuggingPort = 56000 + Math.Abs(Environment.TickCount % 2000);
                settings.Browser.AutoAllowMediaPermission = true;
                settings.Browser.CloseEdgeOnExit = true;
                settings.Normalize();

                report["step"] = step = "create controller";
                edge = new WebRecorderController(settings);
                report["step"] = step = "ensure open";
                await edge.EnsureOpenAsync(CancellationToken.None);

                report["step"] = step = "toggle start";
                var start = await edge.ToggleRecordingAsync(RecordingIntent.Start, CancellationToken.None);
                report["step"] = step = "wait start hit";
                var startHit = server.WaitFor("/start", TimeSpan.FromSeconds(5));
                report["step"] = step = "toggle stop";
                var stop = await edge.ToggleRecordingAsync(RecordingIntent.Stop, CancellationToken.None);
                report["step"] = step = "wait stop hit";
                var stopHit = server.WaitFor("/stop", TimeSpan.FromSeconds(5));
                report["step"] = step = "wait confirm hit";
                var confirmHit = server.WaitFor("/confirm", TimeSpan.FromSeconds(5));

                report["ok"] = start.Ok && stop.Ok && startHit && stopHit && confirmHit;
                report["startOk"] = start.Ok;
                report["startHit"] = startHit;
                report["startTitle"] = start.Title;
                report["startMessage"] = start.Message;
                report["stopOk"] = stop.Ok;
                report["stopHit"] = stopHit;
                report["confirmHit"] = confirmHit;
                report["stopTitle"] = stop.Title;
                report["stopMessage"] = stop.Message;
                if (!start.Ok || !stop.Ok || !startHit || !stopHit || !confirmHit)
                {
                    report["debugNames"] = edge.DebugElementNames();
                }
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

                WriteReport(reportPath, report);
                return (start.Ok && stop.Ok && startHit && stopHit && confirmHit) ? 0 : 2;
            }
            catch (Exception ex)
            {
                report["ok"] = false;
                report["step"] = step;
                report["error"] = FullError(ex);
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                WriteReport(reportPath, report);
                return 1;
            }
            finally
            {
                if (edge != null)
                {
                    edge.Dispose();
                }
                if (server != null)
                {
                    server.Dispose();
                }
            }
        }

        private static string BuildMockRecorderUrl(int port)
        {
            var html =
                "<!doctype html><meta charset='utf-8'>" +
                "<title>Mock Feishu Minutes</title>" +
                "<style>html,body{margin:0;width:100%;height:100%;}button{position:fixed;inset:0;font-size:48px;}</style>" +
                "<button id='record' aria-label='录音'>录音</button>" +
                "<script>" +
                "function hit(p){new Image().src='http://127.0.0.1:" + port + "'+p+'?t='+Date.now();}" +
                "var state='idle';" +
                "var record=document.getElementById('record');" +
                "record.onclick=function(){" +
                " if(state==='idle'){" +
                "  hit('/start'); state='recording'; document.body.dataset.started='1'; record.textContent='停止录音'; record.setAttribute('aria-label','停止录音');" +
                " } else if(state==='recording'){" +
                "  hit('/stop'); var confirm=document.createElement('button'); confirm.id='confirm'; confirm.textContent='关闭';" +
                "  confirm.onclick=function(){ hit('/confirm'); state='stopped'; document.body.dataset.stopped='1'; record.textContent='录音'; record.setAttribute('aria-label','录音'); confirm.remove(); };" +
                "  document.body.appendChild(confirm);" +
                " }" +
                "};" +
                "</script>";
            var path = Path.Combine(Path.GetTempPath(), "FeishuMinutesHotkeySelfTest-" + Guid.NewGuid().ToString("N") + ".html");
            File.WriteAllText(path, html, Encoding.UTF8);
            return new Uri(path).AbsoluteUri;
        }

        private static double CurrentProcessMemoryMb()
        {
            using (var process = Process.GetCurrentProcess())
            {
                return Math.Round(process.WorkingSet64 / 1024.0 / 1024.0, 1);
            }
        }

        private static void WriteReport(string reportPath, Dictionary<string, object> report)
        {
            if (string.IsNullOrWhiteSpace(reportPath))
            {
                return;
            }

            File.WriteAllText(reportPath, new JavaScriptSerializer().Serialize(report), Encoding.UTF8);
        }

        private static string FullError(Exception ex)
        {
            var builder = new StringBuilder();
            var current = ex;
            while (current != null)
            {
                if (builder.Length > 0)
                {
                    builder.Append(" | ");
                }
                builder.Append(current.GetType().Name);
                builder.Append(": ");
                builder.Append(current.Message);
                current = current.InnerException;
            }
            return builder.ToString();
        }
    }

    internal sealed class SelfTestContext : ApplicationContext
    {
        private readonly string _reportPath;
        private readonly Form _runner;

        public int ExitCode { get; private set; }

        public SelfTestContext(string reportPath)
        {
            _reportPath = reportPath;
            _runner = new Form();
            _runner.ShowInTaskbar = false;
            _runner.WindowState = FormWindowState.Minimized;
            MainForm = _runner;
            _runner.Shown += async delegate
            {
                _runner.Hide();
                ExitCode = await SelfTest.RunCoreAsync(_reportPath);
                ExitThread();
            };
            _runner.Show();
        }
    }

    internal static class LiveTest
    {
        public static int Run(string reportPath, bool stopOnly)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var context = new LiveTestContext(reportPath, stopOnly);
            Application.Run(context);
            return context.ExitCode;
        }

        public static async Task<int> RunCoreAsync(string reportPath, bool stopOnly)
        {
            var report = new Dictionary<string, object>();
            WebRecorderController recorder = null;
            var step = "start";
            try
            {
                report["step"] = step = "load settings";
                var settings = AppSettings.Load();
                recorder = new WebRecorderController(settings);

                report["targetUrl"] = settings.TargetUrl;
                report["step"] = step = "ensure open";
                await recorder.EnsureOpenAsync(CancellationToken.None);

                if (stopOnly)
                {
                    report["step"] = step = "stop recording";
                    var onlyStop = await recorder.ToggleRecordingAsync(RecordingIntent.Stop, CancellationToken.None);
                    report["stopOk"] = onlyStop.Ok;
                    report["stopTitle"] = onlyStop.Title;
                    report["stopMessage"] = onlyStop.Message;
                    report["ok"] = onlyStop.Ok;
                    report["exeMemoryMb"] = CurrentProcessMemoryMb();
                    report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    WriteReport(reportPath, report);
                    return onlyStop.Ok ? 0 : 3;
                }

                report["step"] = step = "start recording";
                var start = await recorder.ToggleRecordingAsync(RecordingIntent.Start, CancellationToken.None);
                report["startOk"] = start.Ok;
                report["startTitle"] = start.Title;
                report["startMessage"] = start.Message;

                if (!start.Ok)
                {
                    report["ok"] = false;
                    report["reason"] = "start_failed";
                    WriteReport(reportPath, report);
                    return 2;
                }

                await Task.Delay(3000);

                report["step"] = step = "stop recording";
                var stop = await recorder.ToggleRecordingAsync(RecordingIntent.Stop, CancellationToken.None);
                report["stopOk"] = stop.Ok;
                report["stopTitle"] = stop.Title;
                report["stopMessage"] = stop.Message;
                report["ok"] = start.Ok && stop.Ok;
                if (!stop.Ok)
                {
                    report["debugDump"] = await recorder.DumpVisibleControlsAsync();
                }
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

                WriteReport(reportPath, report);
                return stop.Ok ? 0 : 3;
            }
            catch (Exception ex)
            {
                report["ok"] = false;
                report["step"] = step;
                report["error"] = FullError(ex);
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                WriteReport(reportPath, report);
                return 1;
            }
            finally
            {
                if (recorder != null)
                {
                    recorder.Dispose();
                }
            }
        }

        private static double CurrentProcessMemoryMb()
        {
            using (var process = Process.GetCurrentProcess())
            {
                return Math.Round(process.WorkingSet64 / 1024.0 / 1024.0, 1);
            }
        }

        private static void WriteReport(string reportPath, Dictionary<string, object> report)
        {
            if (string.IsNullOrWhiteSpace(reportPath))
            {
                return;
            }

            File.WriteAllText(reportPath, new JavaScriptSerializer().Serialize(report), Encoding.UTF8);
        }

        private static string FullError(Exception ex)
        {
            var builder = new StringBuilder();
            var current = ex;
            while (current != null)
            {
                if (builder.Length > 0)
                {
                    builder.Append(" | ");
                }
                builder.Append(current.GetType().Name);
                builder.Append(": ");
                builder.Append(current.Message);
                current = current.InnerException;
            }
            return builder.ToString();
        }
    }

    internal sealed class LiveTestContext : ApplicationContext
    {
        private readonly string _reportPath;
        private readonly bool _stopOnly;
        private readonly Form _runner;

        public int ExitCode { get; private set; }

        public LiveTestContext(string reportPath, bool stopOnly)
        {
            _reportPath = reportPath;
            _stopOnly = stopOnly;
            _runner = new Form();
            _runner.ShowInTaskbar = false;
            _runner.WindowState = FormWindowState.Minimized;
            MainForm = _runner;
            _runner.Shown += async delegate
            {
                _runner.Hide();
                ExitCode = await LiveTest.RunCoreAsync(_reportPath, _stopOnly);
                ExitThread();
            };
            _runner.Show();
        }
    }

    internal static class LiveInspect
    {
        public static int Run(string reportPath)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var context = new LiveInspectContext(reportPath);
            Application.Run(context);
            return context.ExitCode;
        }

        public static async Task<int> RunCoreAsync(string reportPath)
        {
            var report = new Dictionary<string, object>();
            WebRecorderController recorder = null;
            var step = "start";
            try
            {
                report["step"] = step = "load settings";
                var settings = AppSettings.Load();
                recorder = new WebRecorderController(settings);
                report["targetUrl"] = settings.TargetUrl;

                report["step"] = step = "dump controls";
                var dump = await recorder.DumpVisibleControlsAsync();
                report["ok"] = true;
                report["dump"] = dump;
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                WriteReport(reportPath, report);
                return 0;
            }
            catch (Exception ex)
            {
                report["ok"] = false;
                report["step"] = step;
                report["error"] = FullError(ex);
                report["exeMemoryMb"] = CurrentProcessMemoryMb();
                report["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                WriteReport(reportPath, report);
                return 1;
            }
            finally
            {
                if (recorder != null)
                {
                    recorder.Dispose();
                }
            }
        }

        private static double CurrentProcessMemoryMb()
        {
            using (var process = Process.GetCurrentProcess())
            {
                return Math.Round(process.WorkingSet64 / 1024.0 / 1024.0, 1);
            }
        }

        private static void WriteReport(string reportPath, Dictionary<string, object> report)
        {
            if (string.IsNullOrWhiteSpace(reportPath))
            {
                return;
            }

            File.WriteAllText(reportPath, new JavaScriptSerializer().Serialize(report), Encoding.UTF8);
        }

        private static string FullError(Exception ex)
        {
            var builder = new StringBuilder();
            var current = ex;
            while (current != null)
            {
                if (builder.Length > 0)
                {
                    builder.Append(" | ");
                }
                builder.Append(current.GetType().Name);
                builder.Append(": ");
                builder.Append(current.Message);
                current = current.InnerException;
            }
            return builder.ToString();
        }
    }

    internal sealed class LiveInspectContext : ApplicationContext
    {
        private readonly string _reportPath;
        private readonly Form _runner;

        public int ExitCode { get; private set; }

        public LiveInspectContext(string reportPath)
        {
            _reportPath = reportPath;
            _runner = new Form();
            _runner.ShowInTaskbar = false;
            _runner.WindowState = FormWindowState.Minimized;
            MainForm = _runner;
            _runner.Shown += async delegate
            {
                _runner.Hide();
                ExitCode = await LiveInspect.RunCoreAsync(_reportPath);
                ExitThread();
            };
            _runner.Show();
        }
    }

    internal sealed class HitServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly List<string> _hits;
        private readonly object _sync;
        private bool _disposed;

        public int Port { get; private set; }

        public HitServer()
        {
            _hits = new List<string>();
            _sync = new object();
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Task.Factory.StartNew(AcceptLoop, TaskCreationOptions.LongRunning);
        }

        public bool WaitFor(string path, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow.Add(timeout);
            while (DateTime.UtcNow < deadline)
            {
                lock (_sync)
                {
                    if (_hits.Contains(path))
                    {
                        return true;
                    }
                }

                Thread.Sleep(100);
            }

            return false;
        }

        public void Dispose()
        {
            _disposed = true;
            try
            {
                _listener.Stop();
            }
            catch
            {
            }
        }

        private void AcceptLoop()
        {
            while (!_disposed)
            {
                try
                {
                    var client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { Handle(client); });
                }
                catch
                {
                    if (_disposed)
                    {
                        return;
                    }
                }
            }
        }

        private void Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    var buffer = new byte[2048];
                    var read = stream.Read(buffer, 0, buffer.Length);
                    var text = Encoding.ASCII.GetString(buffer, 0, Math.Max(0, read));
                    var firstLine = text.Split('\n')[0].Trim();
                    var parts = firstLine.Split(' ');
                    if (parts.Length >= 2)
                    {
                        var path = parts[1].Split('?')[0];
                        lock (_sync)
                        {
                            _hits.Add(path);
                        }
                    }

                    var response = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");
                    stream.Write(response, 0, response.Length);
                }
                catch
                {
                }
            }
        }
    }
}
