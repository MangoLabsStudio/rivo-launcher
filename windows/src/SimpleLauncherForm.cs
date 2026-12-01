using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class LauncherSelectionUiState
    {
        public string ActionText;
        public bool ActionEnabled;
        public bool HasSelection;
        public bool HasWarning;
        public string StatusText;
        public string ActivityTitle;
        public StepState ActivityState;
    }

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
        private CardPanel installCard;
        private CardPanel completionPanel;
        private ToolLogoButton openChatGptButton;
        private ToolLogoButton openClaudeCodeButton;
        private ProgressBarThin progressBar;
        private Label status;
        private AccentButton configureButton;
        private OutlineButton deleteButton;
        private Thread worker;
        private System.Windows.Forms.Timer activityTimer;
        private System.Windows.Forms.Timer selectionTimer;
        private ProgressTaskRow activityRow;
        private DateTime activityStartedAt;
        private DateTime lastActivityAt;
        private string currentActivity;
        private bool autoStarted;
        private bool isBusy;
        private string lastSelectionRenderKey;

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
            ClientSize = new Size(820, 680);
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
            selectionTimer = new System.Windows.Forms.Timer();
            selectionTimer.Interval = 1500;
            selectionTimer.Tick += delegate { RefreshSelectionState(false); };
            selectionTimer.Start();
            UiScale.Apply(this, 820, 680);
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

            installCard = new CardPanel();
            installCard.SetBounds(36, 156, 748, 288);
            Controls.Add(installCard);
            CardPanel card = installCard;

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
            chatGptOption.Name = "ChatGptOption";
            chatGptOption.Title = "ChatGPT / Codex";
            chatGptOption.Description = "";
            chatGptOption.Glyph = ToolGlyphKind.ChatGpt;
            chatGptOption.Checked = true;
            chatGptOption.SetBounds(24, 90, 338, 72);
            card.Controls.Add(chatGptOption);

            claudeOption = new OptionCard();
            claudeOption.Name = "ClaudeCodeOption";
            claudeOption.Title = "Claude Code";
            claudeOption.Description = "";
            claudeOption.Glyph = ToolGlyphKind.ClaudeCode;
            claudeOption.Checked = true;
            claudeOption.SetBounds(386, 90, 338, 72);
            card.Controls.Add(claudeOption);
            chatGptOption.CheckedChanged += delegate { HandleSelectionChanged(); };
            claudeOption.CheckedChanged += delegate { HandleSelectionChanged(); };

            Label guideTitle = AppTheme.Label(
                "开始前请注意 · Key 已由 Rivo 自动准备好",
                10.9f,
                FontStyle.Bold,
                AppTheme.Ink);
            guideTitle.BackColor = AppTheme.Surface;
            guideTitle.SetBounds(24, 174, 700, 22);
            card.Controls.Add(guideTitle);

            Label guide = AppTheme.Label(
                "1. 请保持联网。首次安装通常需要 3–10 分钟，不要关闭窗口或重复点击。\n" +
                "2. 会自动备份并清理旧登录，不会删除对话、项目或工作区。\n" +
                "3. 完成后桌面会出现 ChatGPT 和 Claude Code 快捷方式。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            guide.BackColor = AppTheme.Surface;
            guide.SetBounds(24, 200, 700, 78);
            card.Controls.Add(guide);

            activityRow = new ProgressTaskRow();
            activityRow.Name = "ActivityRow";
            activityRow.SetBounds(36, 452, 748, 64);
            activityRow.Title = "等待开始";
            activityRow.Detail = "点击下方按钮后，Codex CLI 会自动下载、安装并完成配置。";
            activityRow.State = StepState.Pending;
            Controls.Add(activityRow);

            progressBar = new ProgressBarThin();
            progressBar.SetBounds(36, 526, 748, 10);
            progressBar.Value = 0;
            Controls.Add(progressBar);

            status = AppTheme.Label(
                autoOnboard
                    ? "登录完成，正在接入官方应用…"
                    : "使用刚才验证过的 Key，点一键接入即可。",
                10.8f,
                FontStyle.Bold,
                AppTheme.Muted);
            status.SetBounds(36, 542, 748, 48);
            status.Name = "StatusLabel";
            status.AutoEllipsis = true;
            Controls.Add(status);

            configureButton = new AccentButton();
            configureButton.Name = "ConfigureButton";
            configureButton.Text = "一键接入 ChatGPT 和 Claude Code";
            configureButton.SetBounds(248, 602, 536, 48);
            configureButton.Click += delegate { StartConfiguration(); };
            Controls.Add(configureButton);
            AcceptButton = configureButton;

            deleteButton = new OutlineButton();
            deleteButton.Name = "DeleteLauncherButton";
            deleteButton.Text = "一键删除启动器";
            deleteButton.SetBounds(36, 602, 196, 48);
            deleteButton.Click += delegate { OpenUninstaller(); };
            Controls.Add(deleteButton);

            BuildCompletionPanel();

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
            RefreshSelectionState(false);
        }

        private void BuildCompletionPanel()
        {
            completionPanel = new CardPanel();
            completionPanel.Name = "CompletionPanel";
            completionPanel.SetBounds(36, 150, 748, 376);
            completionPanel.Visible = false;
            Controls.Add(completionPanel);

            SuccessMark mark = new SuccessMark();
            mark.SetBounds(28, 24, 60, 60);
            completionPanel.Controls.Add(mark);

            Label title = AppTheme.Label(
                "配置完成，桌面入口已创建",
                24f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.BackColor = AppTheme.Surface;
            title.SetBounds(108, 24, 590, 40);
            completionPanel.Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "双击桌面上的快捷方式即可打开。Rivo 的 API 地址、Key 和模型已经自动配置好，无需再次填写。",
                11.5f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.BackColor = AppTheme.Surface;
            subtitle.SetBounds(108, 66, 590, 56);
            completionPanel.Controls.Add(subtitle);

            Label shortcutsLabel = AppTheme.Label(
                "已创建的桌面启动入口",
                12f,
                FontStyle.Bold,
                AppTheme.Ink);
            shortcutsLabel.BackColor = AppTheme.Surface;
            shortcutsLabel.SetBounds(28, 136, 660, 26);
            completionPanel.Controls.Add(shortcutsLabel);

            openChatGptButton = new ToolLogoButton();
            openChatGptButton.Name = "OpenChatGptFromCompletion";
            openChatGptButton.Glyph = ToolGlyphKind.ChatGpt;
            openChatGptButton.Text = "打开 ChatGPT";
            openChatGptButton.SetBounds(28, 174, 330, 60);
            openChatGptButton.Click += delegate { OpenChatGptFromCompletion(); };
            completionPanel.Controls.Add(openChatGptButton);

            openClaudeCodeButton = new ToolLogoButton();
            openClaudeCodeButton.Name = "OpenClaudeFromCompletion";
            openClaudeCodeButton.Glyph = ToolGlyphKind.ClaudeCode;
            openClaudeCodeButton.Text = "打开 Claude Code";
            openClaudeCodeButton.SetBounds(374, 174, 330, 60);
            openClaudeCodeButton.Click += delegate { OpenClaudeCodeFromCompletion(); };
            completionPanel.Controls.Add(openClaudeCodeButton);

            Label note = AppTheme.Label(
                "如果桌面暂时没有显示，请刷新桌面或稍等几秒。以后需要更新或重新配置时，重新打开 Rivo Launcher 即可。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            note.BackColor = AppTheme.Surface;
            note.SetBounds(28, 264, 676, 62);
            completionPanel.Controls.Add(note);

            Label safe = AppTheme.Label(
                "旧登录与冲突配置已处理 · 对话、项目和工作区均已保留",
                10.7f,
                FontStyle.Bold,
                AppTheme.Success);
            safe.BackColor = AppTheme.Surface;
            safe.SetBounds(28, 344, 676, 32);
            completionPanel.Controls.Add(safe);
        }

        private void HandleSelectionChanged()
        {
            RefreshSelectionState(true);
        }

        private void RefreshSelectionState(bool resetProgress)
        {
            if (isBusy || completionPanel.Visible)
            {
                return;
            }
            LauncherSelectionUiState state = BuildSelectionUiState(
                chatGptOption.Checked,
                claudeOption.Checked,
                chatGptOption.Checked &&
                    IsProcessRunning("ChatGPT", "OpenAI.Codex"),
                claudeOption.Checked && IsProcessRunning("claude"));
            string stateKey = state.ActionText + "|" + state.StatusText;
            if (!resetProgress && stateKey == lastSelectionRenderKey)
            {
                return;
            }
            lastSelectionRenderKey = stateKey;

            configureButton.Text = state.ActionText;
            configureButton.Enabled = state.ActionEnabled;
            if (state.HasWarning)
            {
                status.ForeColor = AppTheme.Warning;
            }
            else
            {
                status.ForeColor = state.HasSelection
                    ? AppTheme.Muted
                    : AppTheme.Error;
            }
            status.Text = state.StatusText;
            activityRow.State = state.ActivityState;
            activityRow.Title = state.ActivityTitle;
            activityRow.Detail = state.StatusText;
            activityRow.Invalidate();
            if (resetProgress)
            {
                progressBar.Value = 0;
            }
        }

        internal static LauncherSelectionUiState BuildSelectionUiState(
            bool chatGpt,
            bool claudeCode,
            bool chatGptRunning,
            bool claudeCodeRunning)
        {
            List<string> running = new List<string>();
            if (chatGpt && chatGptRunning)
            {
                running.Add("ChatGPT / Codex");
            }
            if (claudeCode && claudeCodeRunning)
            {
                running.Add("Claude Code");
            }

            string summary;
            string activityTitle;
            if (chatGpt && claudeCode)
            {
                summary = "将接入 ChatGPT 和 Claude Code；两边的连接信息会分别写入。";
                activityTitle = "准备接入两个应用";
            }
            else if (chatGpt)
            {
                summary = "将只接入 ChatGPT，不会修改 Claude Code 的配置。";
                activityTitle = "准备接入 ChatGPT";
            }
            else if (claudeCode)
            {
                summary = "将只接入 Claude Code，不会修改 ChatGPT 的配置。";
                activityTitle = "准备接入 Claude Code";
            }
            else
            {
                summary = "请至少选择 ChatGPT 或 Claude Code。";
                activityTitle = "请选择客户端";
            }

            string warning = running.Count == 0
                ? String.Empty
                : "检测到 " + String.Join(" 和 ", running.ToArray()) +
                    " 正在运行。请从托盘完全退出后再点击一键接入。";
            bool hasSelection = chatGpt || claudeCode;
            return new LauncherSelectionUiState
            {
                HasSelection = hasSelection,
                HasWarning = warning.Length > 0,
                ActionText = warning.Length > 0
                    ? "请先退出正在运行的应用"
                    : chatGpt && claudeCode
                        ? "一键接入 ChatGPT 和 Claude Code"
                        : chatGpt
                            ? "一键接入 ChatGPT"
                            : claudeCode
                                ? "一键接入 Claude Code"
                                : "请选择要接入的应用",
                ActionEnabled = hasSelection && warning.Length == 0,
                StatusText = warning.Length > 0 ? warning : summary,
                ActivityTitle = warning.Length > 0
                    ? "需要先退出客户端"
                    : activityTitle,
                ActivityState = warning.Length > 0
                    ? StepState.Warning
                    : StepState.Pending
            };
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
            bool chatGptRunning =
                chatGptOption.Checked &&
                IsProcessRunning("ChatGPT", "OpenAI.Codex");
            bool claudeRunning =
                claudeOption.Checked &&
                IsProcessRunning("claude");
            if (chatGptRunning || claudeRunning)
            {
                RefreshSelectionState(true);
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
                            " 桌面快捷方式已创建 · 总耗时 " +
                            FormatElapsed(DateTime.Now - activityStartedAt);
                        SetBusy(false);
                        ShowCompletionPanel(installChatGpt, installClaude);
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
            isBusy = busy;
            chatGptOption.Enabled = !busy;
            claudeOption.Enabled = !busy;
            deleteButton.Enabled = !busy;
            if (busy)
            {
                selectionTimer.Stop();
            }
            else
            {
                selectionTimer.Start();
                RefreshSelectionState(false);
            }
        }

        private void ShowCompletionPanel(bool chatGpt, bool claudeCode)
        {
            installCard.Visible = false;
            activityRow.Visible = false;
            progressBar.Visible = false;
            configureButton.Visible = false;
            openChatGptButton.Visible = chatGpt;
            openClaudeCodeButton.Visible = claudeCode;
            if (chatGpt && claudeCode)
            {
                openChatGptButton.SetBounds(28, 174, 330, 60);
                openClaudeCodeButton.SetBounds(374, 174, 330, 60);
            }
            else
            {
                ToolLogoButton visibleButton = chatGpt
                    ? openChatGptButton
                    : openClaudeCodeButton;
                visibleButton.SetBounds(28, 174, 676, 60);
            }
            completionPanel.Visible = true;
            completionPanel.BringToFront();
            selectionTimer.Stop();
            deleteButton.BringToFront();
            status.BringToFront();
        }

        private void OpenChatGptFromCompletion()
        {
            try
            {
                ChatGptApp.Launch();
            }
            catch (Exception exception)
            {
                status.ForeColor = AppTheme.Error;
                status.Text = exception.Message;
            }
        }

        private void OpenClaudeCodeFromCompletion()
        {
            try
            {
                string path = ToolLocator.FindClaude();
                if (String.IsNullOrWhiteSpace(path))
                {
                    throw new UserFacingException(
                        "尚未找到 Claude Code，请重新执行一键接入。");
                }
                Process.Start(new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Environment.GetFolderPath(
                        Environment.SpecialFolder.UserProfile)
                });
            }
            catch (Exception exception)
            {
                status.ForeColor = AppTheme.Error;
                status.Text = exception.Message;
            }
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
            if (selectionTimer != null)
            {
                selectionTimer.Stop();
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
