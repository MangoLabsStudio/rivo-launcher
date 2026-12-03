using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Rivo Launcher Setup")]
[assembly: AssemblyDescription("Rivo Launcher 一键安装程序")]
[assembly: AssemblyCompany("Rivo")]
[assembly: AssemblyProduct("Rivo Launcher")]
[assembly: AssemblyCopyright("Copyright © 2026")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]

namespace ErisedAILauncherSetup
{
    internal static class SetupProgram
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-2));
            }
            catch
            {
            }

            if (SetupSelfTest.TryRun(args))
            {
                return;
            }

            if (!Environment.Is64BitOperatingSystem)
            {
                MessageBox.Show(
                    "Rivo Launcher 需要 64 位 Windows 10 或 Windows 11。",
                    "Rivo Launcher Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            bool silent = HasArgument(args, "--install-silent");
            bool noLaunch = HasArgument(args, "--no-launch");
            if (silent)
            {
                try
                {
                    SetupInstaller.Install(null);
                    if (!noLaunch)
                    {
                        SetupInstaller.StartInstalledLauncher();
                    }
                }
                catch (Exception exception)
                {
                    Environment.ExitCode = 1;
                    WriteSetupLog(exception);
                }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm(noLaunch));
        }

        private static bool HasArgument(string[] args, string expected)
        {
            if (args == null)
            {
                return false;
            }
            foreach (string argument in args)
            {
                if (String.Equals(argument, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void WriteSetupLog(Exception exception)
        {
            try
            {
                string directory = SetupInstaller.InstallRoot;
                Directory.CreateDirectory(directory);
                File.AppendAllText(
                    Path.Combine(directory, "setup-error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " +
                    exception.GetType().FullName + ": " +
                    exception.Message + Environment.NewLine +
                    exception.StackTrace + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr window,
            int message,
            int wParam,
            int lParam);

        private readonly bool noLaunch;
        private Label eyebrow;
        private Label title;
        private Label status;
        private Label detail;
        private SetupProgressBar progress;
        private Button closeButton;
        private Button retryButton;
        private System.Windows.Forms.Timer launchTimer;
        private Action retryAction;
        private bool installing;

        public SetupForm(bool noLaunch)
        {
            this.noLaunch = noLaunch;
            Text = "Rivo Launcher Setup";
            ClientSize = new Size(760, 500);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = SetupTheme.Canvas;
            DoubleBuffered = true;
            ShowInTaskbar = true;
            ShowIcon = true;
            Icon = LoadAppIcon();
            BuildInterface();
            Shown += delegate { ConfirmAndInstall(); };
        }

        private static Icon LoadAppIcon()
        {
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("FastAgent.Setup.AppIcon.ico"))
            {
                if (stream == null)
                {
                    throw new SetupException("安装程序缺少启动器图标。");
                }
                return new Icon(stream);
            }
        }

        private void BuildInterface()
        {
            LogoBox logo = new LogoBox();
            logo.SetBounds(36, 34, 68, 68);
            Controls.Add(logo);

            eyebrow = SetupTheme.Label(
                "RIVO LAUNCHER · 一键安装",
                10.5f,
                FontStyle.Bold,
                SetupTheme.Accent);
            eyebrow.SetBounds(126, 32, 520, 24);
            Controls.Add(eyebrow);

            title = SetupTheme.Label(
                "正在安装启动器",
                25f,
                FontStyle.Bold,
                SetupTheme.Ink);
            title.SetBounds(126, 57, 540, 46);
            Controls.Add(title);

            detail = SetupTheme.Label(
                "安装程序会自动创建桌面入口，不需要管理员权限。",
                11.7f,
                FontStyle.Regular,
                SetupTheme.Muted);
            detail.SetBounds(36, 126, 680, 28);
            Controls.Add(detail);

            RoundedPanel steps = new RoundedPanel();
            steps.SetBounds(36, 174, 688, 110);
            Controls.Add(steps);

            AddStep(steps, 24, 18, "1", "写入启动器程序");
            AddStep(steps, 24, 46, "2", "创建桌面和开始菜单入口");
            AddStep(steps, 24, 74, "3", "注册一键卸载入口");

            Label safe = SetupTheme.Label(
                "安全安装 · 无需管理员权限 · 会保留已有 API Key",
                10.4f,
                FontStyle.Bold,
                SetupTheme.Success);
            safe.BackColor = SetupTheme.Surface;
            safe.SetBounds(390, 32, 270, 54);
            safe.TextAlign = ContentAlignment.MiddleRight;
            steps.Controls.Add(safe);

            progress = new SetupProgressBar();
            progress.SetBounds(36, 316, 688, 12);
            Controls.Add(progress);

            status = SetupTheme.Label(
                "正在准备…",
                11.2f,
                FontStyle.Bold,
                SetupTheme.Ink);
            status.SetBounds(36, 346, 688, 28);
            Controls.Add(status);

            Label installPath = SetupTheme.Label(
                "安装位置：" + SetupInstaller.ApplicationPath,
                9.6f,
                FontStyle.Regular,
                SetupTheme.Muted);
            installPath.SetBounds(36, 378, 688, 24);
            Controls.Add(installPath);

            retryButton = new Button();
            retryButton.Text = "重新安装";
            retryButton.Font = SetupTheme.Font(10.5f, FontStyle.Bold);
            retryButton.FlatStyle = FlatStyle.Flat;
            retryButton.FlatAppearance.BorderSize = 0;
            retryButton.BackColor = SetupTheme.Primary;
            retryButton.ForeColor = SetupTheme.PrimaryText;
            retryButton.SetBounds(514, 424, 210, 50);
            retryButton.Visible = false;
            retryButton.Click += delegate
            {
                if (retryAction != null)
                {
                    retryAction();
                }
            };
            Controls.Add(retryButton);

            closeButton = new Button();
            closeButton.Text = "×";
            closeButton.Font = new Font("Segoe UI", 14f, FontStyle.Regular);
            closeButton.FlatStyle = FlatStyle.Flat;
            closeButton.FlatAppearance.BorderSize = 0;
            closeButton.BackColor = SetupTheme.Canvas;
            closeButton.ForeColor = SetupTheme.Muted;
            closeButton.SetBounds(704, 12, 44, 34);
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);

            Label footnote = SetupTheme.Label(
                "ChatGPT 与 Claude Code 不会被卸载或重置。",
                9.2f,
                FontStyle.Regular,
                SetupTheme.Muted);
            footnote.SetBounds(36, 438, 420, 24);
            Controls.Add(footnote);

            launchTimer = new System.Windows.Forms.Timer();
            launchTimer.Interval = 850;
            launchTimer.Tick += delegate
            {
                launchTimer.Stop();
                try
                {
                    SetupInstaller.StartInstalledLauncher();
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        "安装已完成，但启动器没有自动打开。\n请从桌面双击 Rivo Launcher。" +
                        Environment.NewLine + exception.Message,
                        "Rivo Launcher",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                Close();
            };

            MouseDown += DragWindow;
            foreach (Control control in Controls)
            {
                if (control is Label || control is RoundedPanel)
                {
                    control.MouseDown += DragWindow;
                }
            }
        }

        private void AddStep(Control parent, int x, int y, string number, string text)
        {
            Label badge = SetupTheme.Label(
                number,
                8.5f,
                FontStyle.Bold,
                Color.White);
            badge.TextAlign = ContentAlignment.MiddleCenter;
            badge.BackColor = SetupTheme.AccentSoft;
            badge.SetBounds(x, y, 22, 22);
            parent.Controls.Add(badge);

            Label label = SetupTheme.Label(
                text,
                10.5f,
                FontStyle.Regular,
                SetupTheme.Ink);
            label.BackColor = SetupTheme.Surface;
            label.SetBounds(x + 34, y - 1, 290, 24);
            parent.Controls.Add(label);
        }

        private void ConfirmAndInstall()
        {
            if (!SetupInstaller.IsLauncherRunning())
            {
                StartInstallation();
                return;
            }

            DialogResult result = MessageBox.Show(
                "Rivo Launcher 正在运行。\n" +
                "安装程序需要先关闭当前窗口，然后继续安装。",
                "Rivo Launcher Setup",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (result != DialogResult.Yes)
            {
                Close();
                return;
            }

            try
            {
                SetupInstaller.CloseRunningLauncher();
                StartInstallation();
            }
            catch (Exception exception)
            {
                ShowFailure(exception);
            }
        }

        private void StartInstallation()
        {
            if (installing)
            {
                return;
            }
            installing = true;
            retryAction = StartInstallation;
            retryButton.Visible = false;
            closeButton.Enabled = false;
            title.Text = "正在安装启动器";
            eyebrow.Text = "RIVO LAUNCHER · 一键安装";
            eyebrow.ForeColor = SetupTheme.Accent;
            detail.Text = "安装程序会自动创建桌面入口，不需要管理员权限。";
            status.Text = "正在准备…";
            progress.Value = 2;

            Thread worker = new Thread(delegate()
            {
                try
                {
                    SetupInstaller.Install(delegate(int percent, string message)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            progress.Value = percent;
                            status.Text = message;
                        }));
                    });
                    BeginInvoke(new Action(ShowSuccess));
                }
                catch (Exception exception)
                {
                    BeginInvoke(new Action(delegate { ShowFailure(exception); }));
                }
            });
            worker.IsBackground = true;
            worker.Name = "Rivo Launcher Setup";
            worker.Start();
        }

        private void ShowSuccess()
        {
            installing = false;
            progress.Value = 100;
            eyebrow.Text = "RIVO LAUNCHER · 安装完成";
            eyebrow.ForeColor = SetupTheme.Success;
            title.Text = "已经可以使用了";
            detail.Text = "桌面快捷方式已经创建，现有 Key 和 AI 客户端配置均已保留。";
            status.Text = noLaunch
                ? "安装完成，可从桌面打开启动器。"
                : "安装完成，正在打开 Rivo Launcher…";
            closeButton.Enabled = true;
            if (noLaunch)
            {
                retryButton.Text = "完成";
                retryButton.Visible = true;
                retryAction = Close;
            }
            else
            {
                launchTimer.Start();
            }
        }

        private void ShowFailure(Exception exception)
        {
            installing = false;
            eyebrow.Text = "RIVO LAUNCHER · 安装未完成";
            eyebrow.ForeColor = SetupTheme.Error;
            title.Text = "暂时无法完成安装";
            detail.Text = exception.Message;
            status.Text = "请检查是否有安全软件拦截，然后重新安装。";
            progress.Value = 0;
            closeButton.Enabled = true;
            retryButton.Text = "重新安装";
            retryButton.Visible = true;
            retryAction = StartInstallation;
        }

        private void DragWindow(object sender, MouseEventArgs eventArgs)
        {
            if (eventArgs.Button != MouseButtons.Left || installing)
            {
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (installing)
            {
                eventArgs.Cancel = true;
                return;
            }
            base.OnFormClosing(eventArgs);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ClassStyle |= 0x20000;
                return parameters;
            }
        }
    }

    internal static class SetupInstaller
    {
        private const string ProductName = "Rivo Launcher";
        private const string ProductVersion = "1.0.2";
        private const string PayloadResource = "FastAgent.Setup.Payload.exe";
        private const string UninstallRegistryKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RivoLauncher";

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(
            uint eventId,
            uint flags,
            IntPtr item1,
            IntPtr item2);

        public static string InstallRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent");
            }
        }

        public static string AppDirectory
        {
            get { return Path.Combine(InstallRoot, "app"); }
        }

        public static string ApplicationPath
        {
            get { return Path.Combine(AppDirectory, ProductName + ".exe"); }
        }

        public static void Install(Action<int, string> report)
        {
            if (!Environment.Is64BitOperatingSystem)
            {
                throw new SetupException("需要 64 位 Windows 10 或 Windows 11。");
            }

            ValidateInstallPath();
            Report(report, 8, "正在创建安装目录…");
            Directory.CreateDirectory(AppDirectory);

            if (IsLauncherRunning())
            {
                Report(report, 18, "正在关闭旧版启动器…");
                CloseRunningLauncher();
            }

            Report(report, 32, "正在写入 Rivo Launcher…");
            string temporaryPath = ApplicationPath + ".new";
            using (Stream payload = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(PayloadResource))
            {
                if (payload == null)
                {
                    throw new SetupException("安装包缺少启动器程序，请重新下载安装包。");
                }
                using (FileStream output = new FileStream(
                    temporaryPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None))
                {
                    payload.CopyTo(output);
                }
            }
            if (File.Exists(ApplicationPath))
            {
                File.Delete(ApplicationPath);
            }
            File.Move(temporaryPath, ApplicationPath);
            string iconPath = EnsureLauncherIcon();

            Report(report, 62, "正在创建桌面快捷方式…");
            string desktop = Environment.GetFolderPath(
                Environment.SpecialFolder.DesktopDirectory);
            RemoveOldLauncherShortcuts(desktop);
            string desktopShortcut = Path.Combine(
                desktop,
                ProductName + ".lnk");
            CreateShortcut(
                desktopShortcut,
                ApplicationPath,
                AppDirectory,
                ProductName + "，AI 客户端安装、配置与更新",
                iconPath);

            Report(report, 78, "正在添加开始菜单入口…");
            string startMenuDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                ProductName);
            Directory.CreateDirectory(startMenuDirectory);
            CreateShortcut(
                Path.Combine(startMenuDirectory, ProductName + ".lnk"),
                ApplicationPath,
                AppDirectory,
                ProductName,
                iconPath);

            Report(report, 88, "正在创建 ChatGPT 和 Claude Code 快捷方式…");
            RepairClientShortcuts();
            Report(report, 90, "正在注册一键卸载…");
            RegisterUninstallEntry();
            Report(report, 94, "正在注册登录回跳…");
            RegisterProtocol();
            Report(report, 100, "安装完成");
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        public static bool IsLauncherRunning()
        {
            Process[] processes = Process.GetProcessesByName(ProductName);
            try
            {
                return processes.Length > 0;
            }
            finally
            {
                foreach (Process process in processes)
                {
                    process.Dispose();
                }
            }
        }

        public static void CloseRunningLauncher()
        {
            Process[] processes = Process.GetProcessesByName(ProductName);
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        if (process.MainWindowHandle != IntPtr.Zero)
                        {
                            process.CloseMainWindow();
                        }
                    }
                    catch
                    {
                    }
                }
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    bool anyRunning = false;
                    foreach (Process process in processes)
                    {
                        try
                        {
                            if (!process.HasExited)
                            {
                                anyRunning = true;
                                break;
                            }
                        }
                        catch
                        {
                        }
                    }
                    if (!anyRunning)
                    {
                        return;
                    }
                    Thread.Sleep(200);
                }
                throw new SetupException(
                    "请先关闭正在运行的 Rivo Launcher，然后再重新安装。");
            }
            finally
            {
                foreach (Process process in processes)
                {
                    process.Dispose();
                }
            }
        }

        public static void StartInstalledLauncher()
        {
            if (!File.Exists(ApplicationPath))
            {
                throw new SetupException("没有找到已安装的启动器程序。");
            }
            Process.Start(new ProcessStartInfo(ApplicationPath)
            {
                UseShellExecute = true,
                WorkingDirectory = AppDirectory
            });
        }

        public static void ValidateInstallPath()
        {
            string local = Path.GetFullPath(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData));
            string root = Path.GetFullPath(InstallRoot);
            string app = Path.GetFullPath(AppDirectory);
            string target = Path.GetFullPath(ApplicationPath);
            if (!root.StartsWith(local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !app.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !target.StartsWith(app + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new SetupException("安装路径校验失败，请重新下载安装包。");
            }
        }

        private static void RegisterUninstallEntry()
        {
            long sizeKb = Math.Max(1, new FileInfo(ApplicationPath).Length / 1024);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegistryKey))
            {
                if (key == null)
                {
                    throw new SetupException("无法写入 Windows 卸载信息。");
                }
                key.SetValue("DisplayName", ProductName, RegistryValueKind.String);
                key.SetValue("DisplayVersion", ProductVersion, RegistryValueKind.String);
                key.SetValue("Publisher", "Rivo", RegistryValueKind.String);
                key.SetValue("DisplayIcon", ApplicationPath + ",0", RegistryValueKind.String);
                key.SetValue("InstallLocation", InstallRoot, RegistryValueKind.String);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                key.SetValue("EstimatedSize", (int)Math.Min(Int32.MaxValue, sizeKb), RegistryValueKind.DWord);
                key.SetValue(
                    "UninstallString",
                    "\"" + ApplicationPath + "\" --uninstall",
                    RegistryValueKind.String);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("URLInfoAbout", "https://rivoapi.ai/", RegistryValueKind.String);
            }
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ErisedAILauncher",
                    false);
            }
            catch
            {
            }
        }

        private static void RegisterProtocol()
        {
            RegisterScheme("rivo-launcher", ApplicationPath);
            RegisterScheme("erised-launcher", ApplicationPath);
        }

        private static void RegisterScheme(string scheme, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(
                @"Software\Classes\" + scheme))
            {
                if (key == null)
                {
                    throw new SetupException("无法注册登录回跳协议。");
                }
                key.SetValue("", "URL:" + ProductName, RegistryValueKind.String);
                key.SetValue("URL Protocol", "", RegistryValueKind.String);
                using (RegistryKey icon = key.CreateSubKey("DefaultIcon"))
                {
                    if (icon != null)
                    {
                        icon.SetValue("", exePath + ",0", RegistryValueKind.String);
                    }
                }
                using (RegistryKey command = key.CreateSubKey(@"shell\open\command"))
                {
                    if (command == null)
                    {
                        throw new SetupException("无法注册登录回跳协议。");
                    }
                    command.SetValue(
                        "",
                        "\"" + exePath + "\" \"%1\"",
                        RegistryValueKind.String);
                }
            }
        }

        private static void RepairClientShortcuts()
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = ApplicationPath;
            startInfo.Arguments = "--repair-shortcuts";
            startInfo.WorkingDirectory = AppDirectory;
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process process = Process.Start(startInfo))
            {
                if (process != null)
                {
                    process.WaitForExit(15000);
                }
            }
        }

        private static void CreateShortcut(
            string shortcutPath,
            string targetPath,
            string workingDirectory,
            string description,
            string iconPath)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new SetupException("Windows 快捷方式组件不可用。");
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember(
                    "TargetPath",
                    BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { targetPath });
                shortcutType.InvokeMember(
                    "WorkingDirectory",
                    BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { workingDirectory });
                shortcutType.InvokeMember(
                    "Description",
                    BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { description });
                shortcutType.InvokeMember(
                    "IconLocation",
                    BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { iconPath + ",0" });
                shortcutType.InvokeMember(
                    "Save",
                    BindingFlags.InvokeMethod,
                    null,
                    shortcut,
                    null);
            }
            catch (Exception exception)
            {
                throw new SetupException(
                    "创建快捷方式失败：" + exception.Message,
                    exception);
            }
            finally
            {
                if (shortcut != null)
                {
                    Marshal.FinalReleaseComObject(shortcut);
                }
                if (shell != null)
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
        }

        private static string EnsureLauncherIcon()
        {
            string iconDirectory = Path.Combine(InstallRoot, "icons");
            Directory.CreateDirectory(iconDirectory);
            string iconPath = Path.Combine(iconDirectory, "erisedai.ico");
            using (Stream source = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("FastAgent.Setup.AppIcon.ico"))
            {
                if (source == null)
                {
                    throw new SetupException("安装程序缺少启动器图标。");
                }
                using (FileStream output = new FileStream(
                    iconPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.Read))
                {
                    source.CopyTo(output);
                }
            }
            return iconPath;
        }

        private static void RemoveOldLauncherShortcuts(string desktop)
        {
            string[] oldShortcuts =
            {
                Path.Combine(desktop, ProductName + ".exe.lnk"),
                Path.Combine(desktop, "极速 Agent.lnk"),
                Path.Combine(desktop, "极速Agent.lnk")
            };
            foreach (string shortcut in oldShortcuts)
            {
                if (File.Exists(shortcut))
                {
                    File.Delete(shortcut);
                }
            }
        }

        private static void Report(Action<int, string> report, int percent, string text)
        {
            if (report != null)
            {
                report(percent, text);
            }
        }
    }

    internal sealed class SetupProgressBar : Control
    {
        private int value;

        public SetupProgressBar()
        {
            DoubleBuffered = true;
        }

        public int Value
        {
            get { return value; }
            set
            {
                this.value = Math.Max(0, Math.Min(100, value));
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            base.OnPaint(eventArgs);
            eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 1, Width - 1, Height - 3);
            using (GraphicsPath path = SetupTheme.RoundedRectangle(track, 5))
            using (SolidBrush background = new SolidBrush(SetupTheme.Border))
            using (SolidBrush fill = new SolidBrush(SetupTheme.Accent))
            {
                eventArgs.Graphics.FillPath(background, path);
                int fillWidth = (int)Math.Round(track.Width * (value / 100f));
                if (fillWidth > 1)
                {
                    Rectangle filled = new Rectangle(
                        track.X,
                        track.Y,
                        fillWidth,
                        track.Height);
                    using (GraphicsPath fillPath = SetupTheme.RoundedRectangle(filled, 5))
                    {
                        eventArgs.Graphics.FillPath(fill, fillPath);
                    }
                }
            }
        }
    }

    internal sealed class RoundedPanel : Panel
    {
        public RoundedPanel()
        {
            BackColor = SetupTheme.Surface;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            base.OnPaint(eventArgs);
            eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = SetupTheme.RoundedRectangle(bounds, 16))
            using (Pen border = new Pen(SetupTheme.Border))
            {
                eventArgs.Graphics.DrawPath(border, path);
            }
        }
    }

    internal sealed class LogoBox : Control
    {
        private readonly Bitmap logo;

        public LogoBox()
        {
            DoubleBuffered = true;
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("FastAgent.Setup.Logo.png"))
            {
                if (stream != null)
                {
                    using (Image image = Image.FromStream(stream))
                    {
                        logo = new Bitmap(image);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            base.OnPaint(eventArgs);
            eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            eventArgs.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = SetupTheme.RoundedRectangle(bounds, 16))
            using (SolidBrush background = new SolidBrush(Color.White))
            {
                eventArgs.Graphics.FillPath(background, path);
            }
            if (logo != null)
            {
                Rectangle imageBounds = new Rectangle(10, 10, Width - 20, Height - 20);
                eventArgs.Graphics.DrawImage(
                    logo,
                    imageBounds,
                    0,
                    0,
                    logo.Width,
                    logo.Height,
                    GraphicsUnit.Pixel);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && logo != null)
            {
                logo.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class SetupTheme
    {
        public static readonly Color Canvas = Color.FromArgb(16, 17, 20);
        public static readonly Color Surface = Color.FromArgb(24, 26, 32);
        public static readonly Color Ink = Color.FromArgb(247, 247, 244);
        public static readonly Color Muted = Color.FromArgb(197, 202, 216);
        public static readonly Color Border = Color.FromArgb(42, 46, 56);
        public static readonly Color Accent = Color.FromArgb(142, 166, 185);
        public static readonly Color AccentSoft = Color.FromArgb(35, 42, 52);
        public static readonly Color Success = Color.FromArgb(155, 199, 189);
        public static readonly Color Error = Color.FromArgb(253, 162, 155);
        public static readonly Color Primary = Color.FromArgb(232, 235, 239);
        public static readonly Color PrimaryText = Color.FromArgb(18, 20, 26);

        public static Font Font(float size, FontStyle style)
        {
            float pixels = size * 96f / 72f;
            try
            {
                return new Font("Microsoft YaHei UI", pixels, style, GraphicsUnit.Pixel);
            }
            catch
            {
                return new Font("Segoe UI", pixels, style, GraphicsUnit.Pixel);
            }
        }

        public static Label Label(string text, float size, FontStyle style, Color color)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.Text = text;
            label.Font = Font(size, style);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            return label;
        }

        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(1, radius * 2);
            Rectangle arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class SetupException : Exception
    {
        public SetupException(string message)
            : base(message)
        {
        }

        public SetupException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    internal static class SetupSelfTest
    {
        public static bool TryRun(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            bool requested = false;
            string logPath = Path.Combine(Path.GetTempPath(), "RivoLauncher-setup-self-test.log");
            foreach (string argument in args)
            {
                if (argument == "--self-test")
                {
                    requested = true;
                }
                else if (argument.StartsWith("--self-test-log=", StringComparison.Ordinal))
                {
                    requested = true;
                    logPath = argument.Substring("--self-test-log=".Length);
                }
            }
            if (!requested)
            {
                return false;
            }

            List<string> results = new List<string>();
            int failures = 0;
            try
            {
                using (Stream payload = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("FastAgent.Setup.Payload.exe"))
                {
                    if (payload == null || payload.Length < 100000)
                    {
                        throw new InvalidOperationException("embedded launcher payload missing");
                    }
                }
                results.Add("PASS embedded launcher payload");

                using (Stream logo = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("FastAgent.Setup.Logo.png"))
                {
                    if (logo == null)
                    {
                        throw new InvalidOperationException("embedded launcher logo missing");
                    }
                }
                results.Add("PASS embedded launcher logo");

                using (Stream icon = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("FastAgent.Setup.AppIcon.ico"))
                {
                    if (icon == null)
                    {
                        throw new InvalidOperationException("embedded launcher icon missing");
                    }
                }
                results.Add("PASS embedded launcher icon");

                SetupInstaller.ValidateInstallPath();
                if (!SetupInstaller.ApplicationPath.EndsWith(
                    "Rivo Launcher.exe",
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("unexpected install target");
                }
                results.Add("PASS safe install target");
            }
            catch (Exception exception)
            {
                failures++;
                results.Add("FAIL " + exception.GetType().Name + ": " + exception.Message);
            }

            results.Add(failures == 0 ? "PASS all setup tests" : "FAIL " + failures + " setup test(s)");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(logPath)));
                File.WriteAllLines(logPath, results.ToArray(), new UTF8Encoding(false));
            }
            catch
            {
            }
            Environment.ExitCode = failures == 0 ? 0 : 1;
            return true;
        }
    }
}
