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
        private OptionCard openCodeOption;
        private OptionCard t3Option;
        private CardPanel installCard;
        private CardPanel completionPanel;
        private ToolLogoButton openChatGptButton;
        private ToolLogoButton openClaudeCodeButton;
        private ToolLogoButton openOpenCodeButton;
        private ToolLogoButton openT3Button;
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
            ClientSize = new Size(820, 760);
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
            UiScale.Apply(this, 820, 760);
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
                "使用刚才登录后自动创建的 Key。默认一次接入 ChatGPT 和 Claude Code，也可另选 OpenCode 或 T3 Code。",
                11.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(36, 108, 748, 36);
            Controls.Add(subtitle);

            installCard = new CardPanel();
            installCard.SetBounds(36, 156, 748, 368);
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
                "登录后默认一次接入官方 ChatGPT 和 Claude Code。OpenCode 和 T3 Code 可另选。",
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
            chatGptOption.SetBounds(24, 84, 338, 72);
            card.Controls.Add(chatGptOption);

            claudeOption = new OptionCard();
            claudeOption.Name = "ClaudeCodeOption";
            claudeOption.Title = "Claude Code";
            claudeOption.Description = "";
            claudeOption.Glyph = ToolGlyphKind.ClaudeCode;
            claudeOption.Checked = true;
            claudeOption.SetBounds(386, 84, 338, 72);
            card.Controls.Add(claudeOption);

            openCodeOption = new OptionCard();
            openCodeOption.Name = "OpenCodeOption";
            openCodeOption.Title = "OpenCode";
            openCodeOption.Description = "";
            openCodeOption.Glyph = ToolGlyphKind.OpenCode;
            openCodeOption.Checked = false;
            openCodeOption.SetBounds(24, 164, 338, 72);
            card.Controls.Add(openCodeOption);

            t3Option = new OptionCard();
            t3Option.Name = "T3Option";
            t3Option.Title = "T3 Code";
            t3Option.Description = "";
            t3Option.Glyph = ToolGlyphKind.T3;
            t3Option.Checked = false;
            t3Option.SetBounds(386, 164, 338, 72);
            card.Controls.Add(t3Option);
            chatGptOption.CheckedChanged += delegate { HandleSelectionChanged(); };
            claudeOption.CheckedChanged += delegate { HandleSelectionChanged(); };
            openCodeOption.CheckedChanged += delegate { HandleSelectionChanged(); };
            t3Option.CheckedChanged += delegate { HandleSelectionChanged(); };

            Label guideTitle = AppTheme.Label(
                "开始前请注意 · Key 已由 Rivo 自动准备好",
                10.9f,
                FontStyle.Bold,
                AppTheme.Ink);
            guideTitle.BackColor = AppTheme.Surface;
            guideTitle.SetBounds(24, 248, 700, 22);
            card.Controls.Add(guideTitle);

            Label guide = AppTheme.Label(
                "1. 请保持联网。首次安装通常需要 3–10 分钟，不要关闭窗口或重复点击。\n" +
                "2. 会自动备份并清理旧登录，不会删除对话、项目或工作区。\n" +
                "3. 完成后桌面会为选中的客户端创建快捷方式。T3 Code 会驱动已配置的 Claude / Codex / OpenCode。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            guide.BackColor = AppTheme.Surface;
            guide.SetBounds(24, 274, 700, 78);
            card.Controls.Add(guide);

            activityRow = new ProgressTaskRow();
            activityRow.Name = "ActivityRow";
            activityRow.SetBounds(36, 536, 748, 64);
            activityRow.Title = "等待开始";
            activityRow.Detail = "点击下方按钮后，Codex CLI 会自动下载、安装并完成配置。";
            activityRow.State = StepState.Pending;
            Controls.Add(activityRow);

            progressBar = new ProgressBarThin();
            progressBar.SetBounds(36, 610, 748, 10);
            progressBar.Value = 0;
            Controls.Add(progressBar);

            status = AppTheme.Label(
                autoOnboard
                    ? "登录完成，正在接入官方应用…"
                    : "使用刚才验证过的 Key，点一键接入即可。",
                10.8f,
                FontStyle.Bold,
                AppTheme.Muted);
            status.SetBounds(36, 626, 748, 48);
            status.Name = "StatusLabel";
            status.AutoEllipsis = true;
            Controls.Add(status);

            configureButton = new AccentButton();
            configureButton.Name = "ConfigureButton";
            configureButton.Text = "一键接入 ChatGPT 和 Claude Code";
            configureButton.SetBounds(248, 682, 536, 48);
            configureButton.Click += delegate { StartConfiguration(); };
            Controls.Add(configureButton);
            AcceptButton = configureButton;

            deleteButton = new OutlineButton();
            deleteButton.Name = "DeleteLauncherButton";
            deleteButton.Text = "一键删除启动器";
            deleteButton.SetBounds(36, 682, 196, 48);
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
            completionPanel.SetBounds(36, 150, 748, 456);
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

            openOpenCodeButton = new ToolLogoButton();
            openOpenCodeButton.Name = "OpenOpenCodeFromCompletion";
            openOpenCodeButton.Glyph = ToolGlyphKind.OpenCode;
            openOpenCodeButton.Text = "打开 OpenCode";
            openOpenCodeButton.SetBounds(28, 242, 330, 60);
            openOpenCodeButton.Click += delegate { OpenOpenCodeFromCompletion(); };
            completionPanel.Controls.Add(openOpenCodeButton);

            openT3Button = new ToolLogoButton();
            openT3Button.Name = "OpenT3FromCompletion";
            openT3Button.Glyph = ToolGlyphKind.T3;
            openT3Button.Text = "打开 T3 Code";
            openT3Button.SetBounds(374, 242, 330, 60);
            openT3Button.Click += delegate { OpenT3FromCompletion(); };
            completionPanel.Controls.Add(openT3Button);

            Label note = AppTheme.Label(
                "如果桌面暂时没有显示，请刷新桌面或稍等几秒。以后需要更新或重新配置时，重新打开 Rivo Launcher 即可。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            note.BackColor = AppTheme.Surface;
            note.SetBounds(28, 314, 676, 62);
            completionPanel.Controls.Add(note);

            Label safe = AppTheme.Label(
                "旧登录与冲突配置已处理 · 对话、项目和工作区均已保留",
                10.7f,
                FontStyle.Bold,
                AppTheme.Success);
            safe.BackColor = AppTheme.Surface;
            safe.SetBounds(28, 390, 676, 32);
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
                openCodeOption.Checked,
                t3Option.Checked,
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
            bool openCode,
            bool t3,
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

            List<string> selected = new List<string>();
            if (chatGpt) selected.Add("ChatGPT");
            if (claudeCode) selected.Add("Claude Code");
            if (openCode) selected.Add("OpenCode");
            if (t3) selected.Add("T3 Code");
            string joined = JoinClientNames(selected.ToArray());
            string summary;
            string activityTitle;
            if (selected.Count == 0)
            {
                summary = "请至少选择一个客户端。";
                activityTitle = "请选择客户端";
            }
            else if (selected.Count == 1)
            {
                summary = "将只接入 " + joined + "。";
                activityTitle = "准备接入 " + joined;
            }
            else
            {
                summary = "将接入 " + joined + "；连接信息会分别写入。";
                activityTitle = "准备接入选中的应用";
            }

            string warning = running.Count == 0
                ? String.Empty
                : "检测到 " + String.Join(" 和 ", running.ToArray()) +
                    " 正在运行。请从托盘完全退出后再点击一键接入。";
            bool hasSelection = selected.Count > 0;
            return new LauncherSelectionUiState
            {
                HasSelection = hasSelection,
                HasWarning = warning.Length > 0,
                ActionText = warning.Length > 0
                    ? "请先退出正在运行的应用"
                    : hasSelection
                        ? "一键接入 " + joined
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

        internal static string JoinClientNames(string[] names)
        {
            if (names == null || names.Length == 0)
            {
                return "";
            }
            if (names.Length == 1)
            {
                return names[0];
            }
            if (names.Length == 2)
            {
                return names[0] + " 和 " + names[1];
            }
            return String.Join("、", names, 0, names.Length - 1) +
                " 和 " + names[names.Length - 1];
        }

        private void StartConfiguration()
        {
            if (worker != null && worker.IsAlive)
            {
                return;
            }
            if (!chatGptOption.Checked &&
                !claudeOption.Checked &&
                !openCodeOption.Checked &&
                !t3Option.Checked)
            {
                ShowError("请至少选择一个客户端。");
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
            bool installOpenCode = openCodeOption.Checked;
            bool installT3 = t3Option.Checked;
            InstallRequest request = new InstallRequest
            {
                Operation = SetupOperation.Onboard,
                ApiKey = key,
                InstallChatGpt = installChatGpt,
                InstallClaudeCode = installClaude,
                InstallOpenCode = installOpenCode,
                InstallT3 = installT3,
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
            currentActivity = "正在安装并配置选中的客户端";
            activityRow.State = StepState.Running;
            activityRow.Title = "正在安装客户端";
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
                        List<string> configured = new List<string>();
                        if (installChatGpt) configured.Add("ChatGPT");
                        if (installClaude) configured.Add("Claude Code");
                        if (installOpenCode) configured.Add("OpenCode");
                        if (installT3) configured.Add("T3 Code");
                        string configuredClients = JoinClientNames(configured.ToArray());
                        status.Text =
                            "配置完成。" + configuredClients +
                            " 桌面快捷方式已创建 · 总耗时 " +
                            FormatElapsed(DateTime.Now - activityStartedAt);
                        SetBusy(false);
                        ShowCompletionPanel(
                            installChatGpt,
                            installClaude,
                            installOpenCode,
                            installT3);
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
            openCodeOption.Enabled = !busy;
            t3Option.Enabled = !busy;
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

        private void ShowCompletionPanel(
            bool chatGpt,
            bool claudeCode,
            bool openCode,
            bool t3)
        {
            installCard.Visible = false;
            activityRow.Visible = false;
            progressBar.Visible = false;
            configureButton.Visible = false;
            openChatGptButton.Visible = chatGpt;
            openClaudeCodeButton.Visible = claudeCode;
            openOpenCodeButton.Visible = openCode;
            openT3Button.Visible = t3;
            List<ToolLogoButton> visible = new List<ToolLogoButton>();
            if (chatGpt) visible.Add(openChatGptButton);
            if (claudeCode) visible.Add(openClaudeCodeButton);
            if (openCode) visible.Add(openOpenCodeButton);
            if (t3) visible.Add(openT3Button);
            for (int i = 0; i < visible.Count; i++)
            {
                int row = i / 2;
                int column = i % 2;
                bool fullWidth = visible.Count == 1 ||
                    (visible.Count % 2 == 1 && i == visible.Count - 1 && column == 0);
                int width = fullWidth ? 676 : 330;
                int x = column == 0 ? 28 : 374;
                int y = 174 + row * 68;
                visible[i].SetBounds(x, y, width, 60);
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

        private void OpenOpenCodeFromCompletion()
        {
            try
            {
                OpenCodeApp.Launch();
            }
            catch (Exception exception)
            {
                status.ForeColor = AppTheme.Error;
                status.Text = exception.Message;
            }
        }

        private void OpenT3FromCompletion()
        {
            try
            {
                T3CodeApp.Launch();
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
