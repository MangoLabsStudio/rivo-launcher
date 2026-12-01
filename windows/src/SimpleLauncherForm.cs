using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class SimpleLauncherForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr window,
            int message,
            int wParam,
            int lParam);

        private readonly LauncherCredentials launcherCredentials;
        private readonly bool autoOnboard;
        private OptionCard chatGptOption;
        private OptionCard claudeOption;
        private ProgressBarThin progressBar;
        private Label status;
        private AccentButton configureButton;
        private OutlineButton deleteButton;
        private Thread worker;
        private System.Windows.Forms.Timer activityTimer;
        private ProgressTaskRow activityRow;
        private DateTime activityStartedAt;
        private DateTime lastActivityAt;
        private string currentActivity;
        private bool autoStarted;

        public SimpleLauncherForm(LauncherCredentials launcherCredentials)
            : this(launcherCredentials, true)
        {
        }

        public SimpleLauncherForm(
            LauncherCredentials launcherCredentials,
            bool autoOnboard)
        {
            this.launcherCredentials = launcherCredentials;
            this.autoOnboard = autoOnboard;
            Text = "接入官方应用";
            ClientSize = new Size(820, 620);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            ShowInTaskbar = true;
            ShowIcon = true;
            Icon = EmbeddedAssets.LoadAppIcon(64);
            DoubleBuffered = true;
            BuildInterface();
            activityTimer = new System.Windows.Forms.Timer();
            activityTimer.Interval = 1000;
            activityTimer.Tick += delegate
            {
                activityRow.Tick();
                RenderActivityStatus();
            };
            UiScale.Apply(this, 820, 620);
            Shown += delegate
            {
                if (autoOnboard && !autoStarted)
                {
                    autoStarted = true;
                    StartConfiguration();
                }
            };
        }

        private void BuildInterface()
        {
            BrandMark mark = new BrandMark();
            mark.SetBounds(36, 28, 64, 64);
            Controls.Add(mark);

            Label eyebrow = AppTheme.Label(
                "RIVO LAUNCHER · 第二步",
                10.3f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(120, 28, 620, 24);
            Controls.Add(eyebrow);

            Label title = AppTheme.Label(
                "接入官方应用",
                27f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(120, 52, 620, 48);
            Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "使用刚才登录后自动创建的 Key。ChatGPT 和 Claude Code 一次接入，不用再填一次。",
                11.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(36, 108, 748, 36);
            Controls.Add(subtitle);

            CardPanel card = new CardPanel();
            card.SetBounds(36, 156, 748, 250);
            Controls.Add(card);

            Label toolsLabel = AppTheme.Label(
                "选择要配置的客户端",
                12f,
                FontStyle.Bold,
                AppTheme.Ink);
            toolsLabel.BackColor = AppTheme.Surface;
            toolsLabel.SetBounds(24, 22, 680, 24);
            card.Controls.Add(toolsLabel);

            Label toolsHint = AppTheme.Label(
                "登录后默认一次接入官方 ChatGPT 和 Claude Code。模型从目录自动选。",
                10.6f,
                FontStyle.Regular,
                AppTheme.Muted);
            toolsHint.BackColor = AppTheme.Surface;
            toolsHint.SetBounds(24, 50, 700, 24);
            card.Controls.Add(toolsHint);

            chatGptOption = new OptionCard();
            chatGptOption.Title = "ChatGPT / Codex";
            chatGptOption.Description = "";
            chatGptOption.Glyph = ToolGlyphKind.ChatGpt;
            chatGptOption.Checked = true;
            chatGptOption.SetBounds(24, 90, 338, 72);
            card.Controls.Add(chatGptOption);

            claudeOption = new OptionCard();
            claudeOption.Title = "Claude Code";
            claudeOption.Description = "";
            claudeOption.Glyph = ToolGlyphKind.ClaudeCode;
            claudeOption.Checked = true;
            claudeOption.SetBounds(386, 90, 338, 72);
            card.Controls.Add(claudeOption);

            Label keyHint = AppTheme.Label(
                "密钥已由 Rivo 站点创建。打开 ChatGPT 或 Claude Code 即可切换。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            keyHint.BackColor = AppTheme.Surface;
            keyHint.SetBounds(24, 180, 700, 40);
            card.Controls.Add(keyHint);

            activityRow = new ProgressTaskRow();
            activityRow.Name = "ActivityRow";
            activityRow.SetBounds(36, 410, 748, 64);
            activityRow.Title = "等待开始";
            activityRow.Detail = "登录后点击下方按钮，由 Codex CLI 自动完成安装与配置。";
            activityRow.State = StepState.Pending;
            Controls.Add(activityRow);

            progressBar = new ProgressBarThin();
            progressBar.SetBounds(36, 482, 748, 10);
            progressBar.Value = 0;
            Controls.Add(progressBar);

            status = AppTheme.Label(
                autoOnboard
                    ? "登录完成，正在接入官方应用…"
                    : "使用刚才验证过的 Key，点一键接入即可。",
                10.8f,
                FontStyle.Bold,
                AppTheme.Muted);
            status.SetBounds(36, 500, 748, 48);
            status.AutoEllipsis = true;
            Controls.Add(status);

            configureButton = new AccentButton();
            configureButton.Text = "一键接入 ChatGPT 和 Claude Code";
            configureButton.SetBounds(248, 558, 536, 48);
            configureButton.Click += delegate { StartConfiguration(); };
            Controls.Add(configureButton);
            AcceptButton = configureButton;

            deleteButton = new OutlineButton();
            deleteButton.Name = "DeleteLauncherButton";
            deleteButton.Text = "一键删除启动器";
            deleteButton.SetBounds(36, 558, 196, 48);
            deleteButton.Click += delegate { OpenUninstaller(); };
            Controls.Add(deleteButton);

            WindowButton closeButton = new WindowButton();
            closeButton.IsClose = true;
            closeButton.SetBounds(ClientSize.Width - 52, 12, 38, 30);
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);

            MouseDown += DragWindow;
            foreach (Control control in Controls)
            {
                if (control is Label)
                {
                    control.MouseDown += DragWindow;
                }
            }
        }

        private void StartConfiguration()
        {
            if (worker != null && worker.IsAlive)
            {
                return;
            }
            if (!chatGptOption.Checked && !claudeOption.Checked)
            {
                ShowError("请至少选择 ChatGPT 或 Claude Code。");
                return;
            }
            if (chatGptOption.Checked &&
                ChatGptApp.Detect().IsInstalled &&
                IsProcessRunning("ChatGPT", "OpenAI.Codex"))
            {
                ShowError("请先从托盘完全退出 ChatGPT / Codex，再点击一键接入。");
                return;
            }
            if (claudeOption.Checked &&
                !String.IsNullOrWhiteSpace(ToolLocator.FindClaude()) &&
                IsProcessRunning("claude"))
            {
                ShowError("请先关闭 Claude Code，再点击一键接入。");
                return;
            }

            if (launcherCredentials == null ||
                String.IsNullOrWhiteSpace(launcherCredentials.ApiKey) ||
                String.IsNullOrWhiteSpace(launcherCredentials.RelayBaseUrl) ||
                String.IsNullOrWhiteSpace(launcherCredentials.RelayModel))
            {
                ShowError("启动器连接信息已失效，请关闭后重新登录 Rivo。");
                return;
            }

            string origin = launcherCredentials.RelayBaseUrl;
            string key = launcherCredentials.ApiKey;
            string model = launcherCredentials.RelayModel;
            string claudeModel = String.IsNullOrWhiteSpace(launcherCredentials.ClaudeModel)
                ? ErisedRelayApi.DefaultClaudeModel
                : launcherCredentials.ClaudeModel;
            ConnectionKind connectionKind = ErisedRelayApi.Classify(origin);
            bool useCustomRelay = connectionKind == ConnectionKind.CustomRelay;
            try
            {
                if (connectionKind == ConnectionKind.DeepSeekOfficial)
                {
                    origin = "https://api.deepseek.com/v1";
                }
                else if (connectionKind == ConnectionKind.ErisedAI)
                {
                    origin = ErisedRelayApi.NormalizeOrigin(origin);
                }
                else
                {
                    string urlError;
                    origin = RelayConfigValidator.NormalizeBaseUrl(
                        origin,
                        out urlError);
                    if (!String.IsNullOrWhiteSpace(urlError))
                    {
                        throw new UserFacingException(urlError);
                    }
                }
            }
            catch (Exception exception)
            {
                ShowError(exception.Message);
                return;
            }

            bool installChatGpt = chatGptOption.Checked;
            bool installClaude = claudeOption.Checked;
            InstallRequest request = new InstallRequest
            {
                Operation = SetupOperation.Onboard,
                ApiKey = key,
                InstallChatGpt = installChatGpt,
                InstallClaudeCode = installClaude,
                ConnectionKind = connectionKind,
                UseCustomRelay = useCustomRelay,
                RelayBaseUrl = origin,
                RelayModel = model,
                ClaudeModel = claudeModel,
                LauncherApiKey = launcherCredentials.ApiKey,
                LauncherRelayBaseUrl = launcherCredentials.RelayBaseUrl,
                LauncherRelayModel = launcherCredentials.RelayModel
            };

            SetBusy(true);
            status.ForeColor = AppTheme.Muted;
            activityStartedAt = DateTime.Now;
            lastActivityAt = activityStartedAt;
            currentActivity = "正在准备 Codex CLI 并执行完整接入";
            activityRow.State = StepState.Running;
            activityRow.Title = "Codex CLI 正在自动接入";
            activityRow.Detail = currentActivity;
            RenderActivityStatus();
            activityTimer.Start();
            progressBar.Value = 2;

            worker = new Thread(delegate()
            {
                try
                {
                    InstallerService service = new InstallerService(
                        delegate(InstallUpdate update)
                        {
                            if (IsDisposed || !IsHandleCreated)
                            {
                                return;
                            }
                            BeginInvoke(new Action(delegate
                            {
                                if (update.OverallPercent >= 0)
                                {
                                    progressBar.Value = update.OverallPercent;
                                }
                                if (!String.IsNullOrWhiteSpace(update.Detail))
                                {
                                    currentActivity = update.Detail.Trim();
                                    lastActivityAt = DateTime.Now;
                                    status.ForeColor = AppTheme.Accent;
                                    RenderActivityStatus();
                                }
                            }));
                        });
                    InstalledTools tools = service.Run(request);
                    if (IsDisposed || !IsHandleCreated)
                    {
                        return;
                    }
                    BeginInvoke(new Action(delegate
                    {
                        activityTimer.Stop();
                        progressBar.Value = 100;
                        status.ForeColor = AppTheme.Success;
                        activityRow.State = StepState.Completed;
                        activityRow.Title = "自动接入完成";
                        activityRow.Detail = "客户端安装、旧登录清理和连接配置均已完成。";
                        string configuredClients =
                            installChatGpt && installClaude
                                ? "ChatGPT 和 Claude Code"
                                : installChatGpt
                                    ? "ChatGPT"
                                    : "Claude Code";
                        status.Text =
                            "配置完成。" + configuredClients +
                            " 已使用登录后创建的 Key · 总耗时 " +
                            FormatElapsed(DateTime.Now - activityStartedAt);
                        configureButton.Text = "配置完成";
                        SetBusy(false);
                        configureButton.Enabled = false;
                    }));
                }
                catch (Exception exception)
                {
                    if (IsDisposed || !IsHandleCreated)
                    {
                        return;
                    }
                    BeginInvoke(new Action(delegate
                    {
                        SetBusy(false);
                        ShowError(exception.Message);
                    }));
                }
                finally
                {
                    request.ApiKey = null;
                    request.LauncherApiKey = null;
                }
            });
            worker.IsBackground = true;
            worker.Name = "Rivo Launcher Onboarding";
            worker.Start();
        }

        private void SetBusy(bool busy)
        {
            chatGptOption.Enabled = !busy;
            claudeOption.Enabled = !busy;
            configureButton.Enabled = !busy;
            deleteButton.Enabled = !busy;
        }

        private void OpenUninstaller()
        {
            using (UninstallForm uninstall = new UninstallForm())
            {
                uninstall.ShowDialog(this);
                if (uninstall.UninstallStarted)
                {
                    Close();
                }
            }
        }

        private void ShowError(string message)
        {
            if (activityTimer != null)
            {
                activityTimer.Stop();
            }
            status.ForeColor = AppTheme.Error;
            activityRow.State = StepState.Failed;
            activityRow.Title = "接入未完成";
            activityRow.Detail = String.IsNullOrWhiteSpace(message)
                ? "操作没有完成，请重试。"
                : message;
            status.Text = String.IsNullOrWhiteSpace(message)
                ? "操作没有完成，请重试。"
                : message;
            progressBar.Value = 0;
            configureButton.Text = "一键接入 ChatGPT 和 Claude Code";
        }

        private void RenderActivityStatus()
        {
            if (activityTimer == null ||
                String.IsNullOrWhiteSpace(currentActivity) ||
                activityStartedAt == DateTime.MinValue)
            {
                return;
            }

            DateTime now = DateTime.Now;
            string activity = currentActivity;
            if ((now - lastActivityAt).TotalSeconds >= 12 &&
                activity.IndexOf("仍在工作", StringComparison.Ordinal) < 0)
            {
                activity = activity.TrimEnd('…', '.', '。') +
                    "，Codex CLI 仍在工作";
            }
            status.Text =
                "请保持窗口打开和网络连接 · 已等待 " +
                FormatElapsed(now - activityStartedAt);
            activityRow.Detail = activity;
            activityRow.Invalidate();
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
            {
                elapsed = TimeSpan.Zero;
            }
            return elapsed.TotalHours >= 1
                ? elapsed.ToString(@"hh\:mm\:ss")
                : elapsed.ToString(@"mm\:ss");
        }

        private static bool IsProcessRunning(params string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    if (Process.GetProcessesByName(name).Length > 0)
                    {
                        return true;
                    }
                }
                catch
                {
                }
            }
            return false;
        }

        private void DragWindow(object sender, MouseEventArgs eventArgs)
        {
            if (eventArgs.Button != MouseButtons.Left)
            {
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (worker != null && worker.IsAlive)
            {
                MessageBox.Show(
                    "启动器正在配置，请等待完成后再关闭窗口。",
                    ErisedConnection.ProductName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                eventArgs.Cancel = true;
                return;
            }
            if (activityTimer != null)
            {
                activityTimer.Stop();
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
}
