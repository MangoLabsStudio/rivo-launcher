using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FastAgent
{
    internal sealed class MainForm : Form
    {
        private const int SidebarWidth = 340;
        private const int HeaderHeight = 76;
        private const int WindowWidth = 1360;
        private const int WindowHeight = 1000;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, int wParam, int lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageIcon(
            IntPtr window,
            int message,
            IntPtr wParam,
            IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr window,
            int attribute,
            ref int value,
            int valueSize);

        private readonly SecretStore secretStore;
        private readonly List<string> logs;
        private Panel setupPanel;
        private Panel progressPanel;
        private Panel successPanel;
        private KeyInput keyInput;
        private PlainInput relayUrlInput;
        private PlainInput relayModelInput;
        private RadioButton erisedMode;
        private RadioButton deepSeekMode;
        private RadioButton relayMode;
        private Label keyFieldLabel;
        private Label keySafe;
        private Label relayUrlLabel;
        private Label relayModelLabel;
        private Label providerHint;
        private Label configHint;
        private LinkLabel deepSeekGetKey;
        private LinkLabel deepSeekRecharge;
        private Label deepSeekDot;
        private OptionCard chatGptOption;
        private OptionCard claudeOption;
        private OptionCard openCodeOption;
        private OptionCard t3Option;
        private AccentButton installUpdateButton;
        private AccentButton onboardButton;
        private OutlineButton configureButton;
        private ToolLogoButton openChatGptButton;
        private ToolLogoButton openClaudeButton;
        private Label configureHelp;
        private TipBanner setupError;
        private StepRail stepRail;
        private ProgressBarThin progressBar;
        private Label progressPercent;
        private ProgressTaskRow keyRow;
        private ProgressTaskRow chatGptRow;
        private ProgressTaskRow claudeRow;
        private ProgressTaskRow configRow;
        private ProgressTaskRow shortcutRow;
        private Label successTip;
        private Label successConnectionLabel;
        private Label successTitleLabel;
        private Label successSubtitleLabel;
        private Label progressDetail;
        private Label progressTitle;
        private LinkLabel uninstallLink;
        private TipBanner progressError;
        private Button retryButton;
        private OutlineButton progressBackButton;
        private System.Windows.Forms.Timer spinnerTimer;
        private Thread worker;
        private int lastPercent;
        private TimeSpan installStarted;
        private ConnectionKind savedConnectionKind;
        private int savedConnectionVersion;
        private SetupOperation currentOperation;
        private bool chatGptAvailable;
        private bool claudeAvailable;
        private Icon smallWindowIcon;
        private Icon largeWindowIcon;

        public MainForm()
        {
            logs = new List<string>();
            secretStore = new SecretStore();
            BuildWindow();
            BuildSidebar();
            BuildHeader();
            BuildSetupScreen();
            BuildProgressScreen();
            BuildSuccessScreen();
            ShowSetup();
            ApplyDisplayScale();
            Shown += delegate
            {
                ApplyTaskbarIcon();
                EnableRoundedCorners();
            };
        }

        internal void StartAutomaticOnboarding()
        {
            Shown += delegate
            {
                chatGptOption.Checked = true;
                claudeOption.Checked = true;
                SetConnectionMode(ConnectionKind.ErisedAI);
                BeginInvoke(new Action(delegate
                {
                    StartOperation(SetupOperation.Onboard);
                }));
            };
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            base.OnPaint(eventArgs);
            using (Pen border = new Pen(AppTheme.Border))
            {
                eventArgs.Graphics.DrawRectangle(
                    border,
                    0,
                    0,
                    ClientSize.Width - 1,
                    ClientSize.Height - 1);
            }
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

        private void BuildWindow()
        {
            Text = ErisedConnection.ProductName;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(WindowWidth, WindowHeight);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            DoubleBuffered = true;
            Font = AppTheme.Font(10.5f);
            ShowIcon = true;
            Icon = EmbeddedAssets.LoadAppIcon(64);

            spinnerTimer = new System.Windows.Forms.Timer();
            spinnerTimer.Interval = 90;
            spinnerTimer.Tick += delegate
            {
                keyRow.Tick();
                chatGptRow.Tick();
                claudeRow.Tick();
                configRow.Tick();
                shortcutRow.Tick();
            };
        }

        private void BuildSidebar()
        {
            SurfacePanel sidebar = new SurfacePanel();
            sidebar.BackColor = AppTheme.Sidebar;
            sidebar.SetBounds(0, 0, SidebarWidth, WindowHeight);
            sidebar.Paint += delegate(object sender, PaintEventArgs eventArgs)
            {
                AppTheme.DrawSidebarBackdrop(
                    eventArgs.Graphics,
                    sidebar.ClientRectangle);
            };
            Controls.Add(sidebar);

            BrandMark mark = new BrandMark();
            mark.SetBounds(32, 34, 60, 60);
            sidebar.Controls.Add(mark);

            Label brand = AppTheme.Label(ErisedConnection.ProductName, 14.3f, FontStyle.Bold, Color.White);
            brand.SetBounds(108, 35, 220, 34);
            sidebar.Controls.Add(brand);

            Label brandSub = AppTheme.Label(
                "AI 客户端配置与更新",
                11f,
                FontStyle.Regular,
                AppTheme.SidebarMuted);
            brandSub.SetBounds(109, 68, 200, 24);
            sidebar.Controls.Add(brandSub);

            Panel divider = new Panel();
            divider.BackColor = AppTheme.Border;
            divider.SetBounds(32, 126, 280, 1);
            sidebar.Controls.Add(divider);

            Label stepCaption = AppTheme.Label(
                "三分钟，从零开始",
                11.5f,
                FontStyle.Bold,
                AppTheme.SidebarMuted);
            stepCaption.SetBounds(32, 154, 270, 28);
            sidebar.Controls.Add(stepCaption);

            stepRail = new StepRail();
            stepRail.SetBounds(24, 194, 292, 410);
            sidebar.Controls.Add(stepRail);

            Panel separator = new Panel();
            separator.BackColor = AppTheme.Border;
            separator.SetBounds(32, 732, 280, 1);
            sidebar.Controls.Add(separator);

            Label privacyTitle = AppTheme.Label(
                "本地处理，更放心",
                11.5f,
                FontStyle.Bold,
                Color.White);
            privacyTitle.SetBounds(32, 754, 270, 28);
            sidebar.Controls.Add(privacyTitle);

            Label privacy = AppTheme.Label(
                "API Key 使用 Windows 当前用户加密保存\n只供本机启动器、Codex 和 Claude Code 使用",
                10.5f,
                FontStyle.Regular,
                AppTheme.SidebarMuted);
            privacy.SetBounds(32, 788, 280, 78);
            sidebar.Controls.Add(privacy);

            Label version = AppTheme.Label(
                ErisedConnection.ProductName + "  " + ErisedConnection.ProductVersion,
                10.2f,
                FontStyle.Regular,
                AppTheme.SidebarMuted);
            version.SetBounds(32, 930, 172, 24);
            sidebar.Controls.Add(version);

            uninstallLink = CreateLink("卸载启动器", 210, 928, 102);
            uninstallLink.TextAlign = ContentAlignment.MiddleRight;
            uninstallLink.LinkColor = AppTheme.SidebarMuted;
            uninstallLink.ActiveLinkColor = AppTheme.Warning;
            uninstallLink.Click += delegate { ShowUninstall(); };
            sidebar.Controls.Add(uninstallLink);

            Label disclaimer = AppTheme.Label(
                "非 OpenAI / Anthropic 官方产品",
                9.5f,
                FontStyle.Regular,
                AppTheme.SidebarMuted);
            disclaimer.SetBounds(32, 958, 290, 22);
            sidebar.Controls.Add(disclaimer);
        }

        private void BuildHeader()
        {
            SurfacePanel header = new SurfacePanel();
            header.BackColor = AppTheme.Canvas;
            header.SetBounds(SidebarWidth, 0, WindowWidth - SidebarWidth, HeaderHeight);
            header.MouseDown += DragWindow;
            Controls.Add(header);

            Label status = AppTheme.Label(
                "安全安装 · 无需管理员权限",
                11.5f,
                FontStyle.Bold,
                AppTheme.Muted);
            status.SetBounds(48, 27, 400, 28);
            status.MouseDown += DragWindow;
            header.Controls.Add(status);

            LinkLabel tutorial = CreateLink("新手教程", header.Width - 400, 24, 110);
            tutorial.BackColor = AppTheme.Canvas;
            tutorial.Click += delegate { ShowGuide(); };
            header.Controls.Add(tutorial);

            LinkLabel faq = CreateLink("常见问题", header.Width - 280, 24, 120);
            faq.BackColor = AppTheme.Canvas;
            faq.Click += delegate { ShowFaq(); };
            header.Controls.Add(faq);

            WindowButton minimize = new WindowButton();
            minimize.SetBounds(header.Width - 122, 18, 48, 38);
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            header.Controls.Add(minimize);

            WindowButton close = new WindowButton();
            close.IsClose = true;
            close.SetBounds(header.Width - 66, 18, 48, 38);
            close.Click += delegate { Close(); };
            header.Controls.Add(close);
        }

        private void BuildSetupScreen()
        {
            setupPanel = CreateScreenPanel();
            Controls.Add(setupPanel);

            Label eyebrow = AppTheme.Label(
                "ERISED AI × CODEX CLI 清理 × CODEX × CLAUDE CODE",
                11f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(54, 20, 820, 24);
            setupPanel.Controls.Add(eyebrow);

            Label title = AppTheme.Label(
                "客户端配置",
                32f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(54, 42, 912, 58);
            setupPanel.Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "可一键自动完成安装与配置，也可分别手动安装/更新和重新配置。",
                13f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(54, 106, 912, 34);
            setupPanel.Controls.Add(subtitle);

            CardPanel providerCard = new CardPanel();
            providerCard.SetBounds(54, 484, 912, 112);
            setupPanel.Controls.Add(providerCard);

            Label providerTitle = AppTheme.Label(
                "3   选择连接方式",
                13f,
                FontStyle.Bold,
                AppTheme.Ink);
            providerTitle.BackColor = AppTheme.Surface;
            providerTitle.SetBounds(22, 10, 420, 28);
            providerCard.Controls.Add(providerTitle);

            erisedMode = new RadioButton();
            erisedMode.AutoSize = false;
            erisedMode.Text = "Rivo 中转站（推荐）";
            erisedMode.Font = AppTheme.Font(11.8f, FontStyle.Bold);
            erisedMode.ForeColor = AppTheme.Ink;
            erisedMode.BackColor = AppTheme.Surface;
            erisedMode.SetBounds(22, 42, 270, 34);
            providerCard.Controls.Add(erisedMode);

            deepSeekMode = new RadioButton();
            deepSeekMode.AutoSize = false;
            deepSeekMode.Text = "DeepSeek 官方";
            deepSeekMode.Font = AppTheme.Font(11.8f, FontStyle.Bold);
            deepSeekMode.ForeColor = AppTheme.Ink;
            deepSeekMode.BackColor = AppTheme.Surface;
            deepSeekMode.SetBounds(300, 42, 190, 34);
            providerCard.Controls.Add(deepSeekMode);

            relayMode = new RadioButton();
            relayMode.AutoSize = false;
            relayMode.Text = "其他中转站（高级）";
            relayMode.Font = AppTheme.Font(11.8f, FontStyle.Bold);
            relayMode.ForeColor = AppTheme.Ink;
            relayMode.BackColor = AppTheme.Surface;
            relayMode.SetBounds(500, 42, 390, 34);
            providerCard.Controls.Add(relayMode);

            providerHint = AppTheme.Label(
                "接口固定为 https://api.rivoapi.ai/v1；登录后自动创建 Key。",
                11.1f,
                FontStyle.Regular,
                AppTheme.Muted);
            providerHint.BackColor = AppTheme.Surface;
            providerHint.SetBounds(22, 80, 868, 26);
            providerCard.Controls.Add(providerHint);

            erisedMode.CheckedChanged += delegate
            {
                if (erisedMode.Checked)
                {
                    SetConnectionMode(ConnectionKind.ErisedAI);
                }
            };
            deepSeekMode.CheckedChanged += delegate
            {
                if (deepSeekMode.Checked)
                {
                    SetConnectionMode(ConnectionKind.DeepSeekOfficial);
                }
            };
            relayMode.CheckedChanged += delegate
            {
                if (relayMode.Checked)
                {
                    SetConnectionMode(ConnectionKind.CustomRelay);
                }
            };

            CardPanel keyCard = new CardPanel();
            keyCard.SetBounds(54, 612, 912, 220);
            setupPanel.Controls.Add(keyCard);

            keyFieldLabel = AppTheme.Label(
                "Rivo API Key",
                13f,
                FontStyle.Bold,
                AppTheme.Ink);
            keyFieldLabel.BackColor = AppTheme.Surface;
            keyFieldLabel.SetBounds(22, 14, 500, 28);
            keyCard.Controls.Add(keyFieldLabel);

            keySafe = AppTheme.Label(
                "Windows 加密保存",
                11.2f,
                FontStyle.Bold,
                AppTheme.Success);
            keySafe.BackColor = AppTheme.Surface;
            keySafe.TextAlign = ContentAlignment.MiddleRight;
            keySafe.SetBounds(654, 14, 214, 28);
            keyCard.Controls.Add(keySafe);

            keyInput = new KeyInput();
            keyInput.SetBounds(22, 48, 868, 54);
            keyInput.KeyText = String.Empty;
            keyCard.Controls.Add(keyInput);

            deepSeekGetKey = CreateLink("去 Rivo 登录  →", 22, 116, 270);
            deepSeekGetKey.Click += delegate { OpenConnectionKeyPage(); };
            keyCard.Controls.Add(deepSeekGetKey);

            deepSeekDot = AppTheme.Label("·", 10f, FontStyle.Bold, AppTheme.Border);
            deepSeekDot.BackColor = AppTheme.Surface;
            deepSeekDot.SetBounds(298, 113, 24, 30);
            keyCard.Controls.Add(deepSeekDot);

            deepSeekRecharge = CreateLink("查看自动配置说明", 324, 116, 200);
            deepSeekRecharge.Click += delegate
            {
                if (deepSeekMode.Checked)
                {
                    OpenUrl("https://platform.deepseek.com/top_up", "DeepSeek");
                }
                else
                {
                    ShowGuide();
                }
            };
            keyCard.Controls.Add(deepSeekRecharge);

            relayUrlLabel = AppTheme.Label(
                "中转站 URL",
                11.4f,
                FontStyle.Bold,
                AppTheme.Ink);
            relayUrlLabel.BackColor = AppTheme.Surface;
            relayUrlLabel.SetBounds(22, 112, 580, 26);
            keyCard.Controls.Add(relayUrlLabel);

            relayModelLabel = AppTheme.Label(
                "Model Name",
                11.4f,
                FontStyle.Bold,
                AppTheme.Ink);
            relayModelLabel.BackColor = AppTheme.Surface;
            relayModelLabel.SetBounds(654, 112, 214, 26);
            keyCard.Controls.Add(relayModelLabel);

            relayUrlInput = new PlainInput();
            relayUrlInput.PlaceholderText = "https://your-relay.example.com";
            relayUrlInput.SetBounds(22, 138, 606, 52);
            keyCard.Controls.Add(relayUrlInput);

            relayModelInput = new PlainInput();
            relayModelInput.PlaceholderText = "例如 gpt-5.6-sol";
            relayModelInput.SetBounds(654, 138, 214, 52);
            keyCard.Controls.Add(relayModelInput);

            configHint = AppTheme.Label(
                "自动配置：启动器与 Codex 使用 gpt-5.6-sol，Claude Code 使用 claude-opus-5。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            configHint.BackColor = AppTheme.Surface;
            configHint.SetBounds(22, 194, 868, 24);
            keyCard.Controls.Add(configHint);

            CardPanel optionsCard = new CardPanel();
            optionsCard.SetBounds(54, 154, 912, 258);
            setupPanel.Controls.Add(optionsCard);

            Label optionsTitle = AppTheme.Label(
                "1   选择要操作的软件",
                13f,
                FontStyle.Bold,
                AppTheme.Ink);
            optionsTitle.BackColor = AppTheme.Surface;
            optionsTitle.SetBounds(22, 12, 520, 28);
            optionsCard.Controls.Add(optionsTitle);

            OutlineButton refreshStatus = new OutlineButton();
            refreshStatus.Text = "刷新状态";
            refreshStatus.Font = AppTheme.Font(10.8f, FontStyle.Bold);
            refreshStatus.SetBounds(770, 10, 120, 34);
            refreshStatus.Click += delegate { ShowSetup(false); };
            optionsCard.Controls.Add(refreshStatus);

            chatGptOption = new OptionCard();
            chatGptOption.Title = "Codex App";
            chatGptOption.Description = "codex_desktop · ChatGPT 桌面版";
            chatGptOption.Glyph = ToolGlyphKind.ChatGpt;
            chatGptOption.Checked = true;
            chatGptOption.SetBounds(22, 56, 426, 92);
            optionsCard.Controls.Add(chatGptOption);

            claudeOption = new OptionCard();
            claudeOption.Title = "Claude Code";
            claudeOption.Description = "claude_code · Anthropic Claude Code";
            claudeOption.Glyph = ToolGlyphKind.ClaudeCode;
            claudeOption.Checked = true;
            claudeOption.SetBounds(464, 56, 426, 92);
            optionsCard.Controls.Add(claudeOption);

            openCodeOption = new OptionCard();
            openCodeOption.Title = "OpenCode";
            openCodeOption.Description = "opencode · OpenAI 兼容 CLI";
            openCodeOption.Glyph = ToolGlyphKind.OpenCode;
            openCodeOption.Checked = false;
            openCodeOption.SetBounds(22, 154, 426, 92);
            optionsCard.Controls.Add(openCodeOption);

            t3Option = new OptionCard();
            t3Option.Title = "T3 Code";
            t3Option.Description = "t3 · 驱动 Claude / Codex / OpenCode";
            t3Option.Glyph = ToolGlyphKind.T3;
            t3Option.Checked = false;
            t3Option.SetBounds(464, 154, 426, 92);
            optionsCard.Controls.Add(t3Option);

            CardPanel installCard = new CardPanel();
            installCard.SetBounds(54, 428, 912, 132);
            setupPanel.Controls.Add(installCard);

            Label installTitle = AppTheme.Label(
                "2   安装或更新软件",
                13f,
                FontStyle.Bold,
                AppTheme.Ink);
            installTitle.BackColor = AppTheme.Surface;
            installTitle.SetBounds(22, 10, 480, 28);
            installCard.Controls.Add(installTitle);

            Label installHint = AppTheme.Label(
                "独立执行：只安装或更新所选软件，不需要 Key，也不会修改当前配置。",
                11.2f,
                FontStyle.Regular,
                AppTheme.Muted);
            installHint.BackColor = AppTheme.Surface;
            installHint.SetBounds(22, 40, 700, 26);
            installCard.Controls.Add(installHint);

            installUpdateButton = new AccentButton();
            installUpdateButton.Text = "一键安装或更新软件  →";
            installUpdateButton.SetBounds(22, 78, 340, 42);
            installUpdateButton.Click += delegate
            {
                StartOperation(SetupOperation.InstallOrUpdate);
            };
            installCard.Controls.Add(installUpdateButton);

            openChatGptButton = new ToolLogoButton();
            openChatGptButton.Glyph = ToolGlyphKind.ChatGpt;
            openChatGptButton.Text = "打开 ChatGPT";
            openChatGptButton.SetBounds(378, 78, 216, 42);
            openChatGptButton.Click += delegate { LaunchChatGpt(); };
            installCard.Controls.Add(openChatGptButton);

            openClaudeButton = new ToolLogoButton();
            openClaudeButton.Glyph = ToolGlyphKind.ClaudeCode;
            openClaudeButton.Text = "打开 Claude Code";
            openClaudeButton.SetBounds(610, 78, 260, 42);
            openClaudeButton.Click += delegate { LaunchClaudeCode(); };
            installCard.Controls.Add(openClaudeButton);

            onboardButton = new AccentButton();
            onboardButton.Text = "一键安装并配置  →";
            onboardButton.SetBounds(54, 846, 278, 52);
            onboardButton.Click += delegate
            {
                StartOperation(SetupOperation.Onboard);
            };
            setupPanel.Controls.Add(onboardButton);

            configureButton = new OutlineButton();
            configureButton.Text = "只重新配置  →";
            configureButton.SetBounds(344, 846, 224, 52);
            configureButton.Click += delegate
            {
                StartOperation(SetupOperation.ConfigureOnly);
            };
            setupPanel.Controls.Add(configureButton);

            configureHelp = AppTheme.Label(
                "“一键安装并配置”会自动完成检测、安装、备份和配置。\n也可以只重新写入 Key、URL 和 Model Name。",
                10.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            configureHelp.SetBounds(586, 850, 380, 48);
            setupPanel.Controls.Add(configureHelp);

            setupError = new TipBanner();
            setupError.FillColor = AppTheme.ErrorSoft;
            setupError.TextColor = AppTheme.Error;
            setupError.SetBounds(586, 846, 380, 52);
            setupError.Visible = false;
            setupPanel.Controls.Add(setupError);

            SetConnectionMode(ConnectionKind.ErisedAI);
        }

        private void BuildProgressScreen()
        {
            progressPanel = CreateScreenPanel();
            Controls.Add(progressPanel);

            Label eyebrow = AppTheme.Label(
                "AUTOMATIC SETUP",
                11f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(54, 24, 600, 24);
            progressPanel.Controls.Add(eyebrow);

            progressTitle = AppTheme.Label(
                "正在为你准备，请稍候",
                30f,
                FontStyle.Bold,
                AppTheme.Ink);
            progressTitle.SetBounds(54, 52, 760, 50);
            progressPanel.Controls.Add(progressTitle);

            progressDetail = AppTheme.Label(
                "下载和配置会使用网络，请不要关闭窗口。",
                12.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            progressDetail.SetBounds(54, 116, 800, 32);
            progressPanel.Controls.Add(progressDetail);

            progressPercent = AppTheme.Label(
                "0%",
                12f,
                FontStyle.Bold,
                AppTheme.Accent);
            progressPercent.TextAlign = ContentAlignment.MiddleRight;
            progressPercent.SetBounds(846, 144, 120, 28);
            progressPanel.Controls.Add(progressPercent);

            progressBar = new ProgressBarThin();
            progressBar.SetBounds(54, 176, 912, 12);
            progressPanel.Controls.Add(progressBar);

            CardPanel card = new CardPanel();
            card.SetBounds(54, 212, 912, 420);
            progressPanel.Controls.Add(card);

            keyRow = NewProgressRow("检查 API Key 与连接方式", "等待开始", 22);
            card.Controls.Add(keyRow);
            chatGptRow = NewProgressRow("安装或更新 ChatGPT 桌面版", "等待开始", 96);
            card.Controls.Add(chatGptRow);
            claudeRow = NewProgressRow("下载并安装 Claude Code", "等待开始", 170);
            card.Controls.Add(claudeRow);
            configRow = NewProgressRow("写入 Key、URL 和模型配置", "等待开始", 244);
            card.Controls.Add(configRow);
            shortcutRow = NewProgressRow("创建桌面启动入口", "等待开始", 318);
            card.Controls.Add(shortcutRow);

            LinkLabel logLink = CreateLink("查看安装日志", 54, 648, 210);
            logLink.Click += delegate
            {
                using (LogWindow window = new LogWindow(logs))
                {
                    window.ShowDialog(this);
                }
            };
            progressPanel.Controls.Add(logLink);

            progressError = new TipBanner();
            progressError.FillColor = AppTheme.ErrorSoft;
            progressError.TextColor = AppTheme.Error;
            progressError.SetBounds(54, 686, 912, 42);
            progressError.Visible = false;
            progressPanel.Controls.Add(progressError);

            retryButton = new AccentButton();
            retryButton.Text = "重新尝试  →";
            retryButton.SetBounds(54, 746, 260, 54);
            retryButton.Visible = false;
            retryButton.Click += delegate { StartOperation(currentOperation); };
            progressPanel.Controls.Add(retryButton);

            progressBackButton = new OutlineButton();
            progressBackButton.Text = "返回检查";
            progressBackButton.SetBounds(330, 750, 190, 50);
            progressBackButton.Visible = false;
            progressBackButton.Click += delegate { ShowSetup(false); };
            progressPanel.Controls.Add(progressBackButton);
        }

        private void BuildSuccessScreen()
        {
            successPanel = CreateScreenPanel();
            Controls.Add(successPanel);

            SuccessMark mark = new SuccessMark();
            mark.SetBounds(54, 28, 112, 112);
            successPanel.Controls.Add(mark);

            Label eyebrow = AppTheme.Label(
                "SETUP COMPLETE",
                11f,
                FontStyle.Bold,
                AppTheme.Success);
            eyebrow.SetBounds(188, 32, 600, 24);
            successPanel.Controls.Add(eyebrow);

            successTitleLabel = AppTheme.Label(
                "安装和配置已完成",
                30f,
                FontStyle.Bold,
                AppTheme.Ink);
            successTitleLabel.SetBounds(188, 58, 780, 50);
            successPanel.Controls.Add(successTitleLabel);

            successSubtitleLabel = AppTheme.Label(
                "ChatGPT 的 Codex 模式与 Claude Code 已完成配置，可从桌面或启动器直接打开。",
                12.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            successSubtitleLabel.SetBounds(188, 110, 800, 30);
            successPanel.Controls.Add(successSubtitleLabel);

            successConnectionLabel = AppTheme.Label(
                "当前连接：正在读取…",
                11.8f,
                FontStyle.Bold,
                AppTheme.Success);
            successConnectionLabel.SetBounds(188, 144, 780, 28);
            successPanel.Controls.Add(successConnectionLabel);

            CardPanel toolsCard = new CardPanel();
            toolsCard.SetBounds(54, 196, 912, 220);
            successPanel.Controls.Add(toolsCard);

            AddToolSummary(toolsCard, 26, "Codex App", "ChatGPT 桌面版", true);
            AddToolSummary(toolsCard, 470, "Claude Code", "Anthropic Claude Code", false);

            CardPanel updateCard = new CardPanel();
            updateCard.SetBounds(54, 436, 912, 154);
            successPanel.Controls.Add(updateCard);

            Label updateTitle = AppTheme.Label(
                "自动接入与手动维护",
                13f,
                FontStyle.Bold,
                AppTheme.Ink);
            updateTitle.BackColor = AppTheme.Surface;
            updateTitle.SetBounds(24, 16, 420, 28);
            updateCard.Controls.Add(updateTitle);

            Label updateBody = AppTheme.Label(
                "“一键安装并配置”会自动完成连接检查、软件准备、旧配置备份和写入；“一键安装或更新软件”不读取 Key；“只重新配置”不会重新下载软件。三个入口都可以随时重复执行。",
                11.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            updateBody.BackColor = AppTheme.Surface;
            updateBody.SetBounds(24, 50, 860, 84);
            updateCard.Controls.Add(updateBody);

            AccentButton updateButton = new AccentButton();
            updateButton.Text = "返回首页  →";
            updateButton.SetBounds(54, 616, 300, 56);
            updateButton.Click += delegate { ShowSetup(); };
            successPanel.Controls.Add(updateButton);

            OutlineButton guide = new OutlineButton();
            guide.Text = "查看使用教程";
            guide.SetBounds(374, 620, 220, 48);
            guide.Click += delegate { ShowGuide(); };
            successPanel.Controls.Add(guide);

            OutlineButton close = new OutlineButton();
            close.Text = "关闭";
            close.SetBounds(614, 620, 124, 48);
            close.Click += delegate { Close(); };
            successPanel.Controls.Add(close);

            successTip = AppTheme.Label(
                "如 ChatGPT 已打开，请从托盘完全退出后重新打开，并选择 Codex。",
                11.2f,
                FontStyle.Regular,
                AppTheme.Muted);
            successTip.SetBounds(54, 694, 912, 36);
            successPanel.Controls.Add(successTip);
        }

        private Panel CreateScreenPanel()
        {
            SurfacePanel panel = new SurfacePanel();
            panel.BackColor = AppTheme.Canvas;
            panel.Paint += delegate(object sender, PaintEventArgs eventArgs)
            {
                AppTheme.DrawCanvasBackdrop(
                    eventArgs.Graphics,
                    ((Control)sender).ClientRectangle);
            };
            panel.SetBounds(
                SidebarWidth,
                HeaderHeight,
                WindowWidth - SidebarWidth,
                WindowHeight - HeaderHeight);
            panel.Visible = false;
            return panel;
        }

        private void ApplyDisplayScale()
        {
            UiScale.Apply(this, WindowWidth, WindowHeight);
            StartPosition = FormStartPosition.CenterScreen;
        }

        private void SetConnectionMode(ConnectionKind kind)
        {
            if (erisedMode == null ||
                deepSeekMode == null ||
                relayMode == null)
            {
                return;
            }
            if (erisedMode.Checked != (kind == ConnectionKind.ErisedAI))
            {
                erisedMode.Checked = kind == ConnectionKind.ErisedAI;
            }
            if (deepSeekMode.Checked != (kind == ConnectionKind.DeepSeekOfficial))
            {
                deepSeekMode.Checked = kind == ConnectionKind.DeepSeekOfficial;
            }
            if (relayMode.Checked != (kind == ConnectionKind.CustomRelay))
            {
                relayMode.Checked = kind == ConnectionKind.CustomRelay;
            }

            bool customRelay = kind == ConnectionKind.CustomRelay;
            if (kind == ConnectionKind.ErisedAI)
            {
                string selectedModel =
                    relayModelInput != null &&
                    !String.IsNullOrWhiteSpace(relayModelInput.TextValue)
                        ? relayModelInput.TextValue.Trim()
                        : ErisedRelayApi.DefaultModel;
                keyFieldLabel.Text = "Rivo API Key";
                keyInput.PlaceholderText =
                    "登录后自动创建 Key，也可以粘贴已有 Key";
                deepSeekGetKey.Text = "去 Rivo 登录  →";
                deepSeekRecharge.Text = "查看自动配置说明";
                providerHint.Text =
                    "接口固定为 https://api.rivoapi.ai/v1；登录后自动创建 Key。";
                configHint.Text =
                    "自动配置：启动器、Codex 与 Claude Code 使用模型 " +
                    selectedModel + "。";
                configureButton.Text = "只重新配置 Rivo  →";
            }
            else if (kind == ConnectionKind.DeepSeekOfficial)
            {
                keyFieldLabel.Text = "DeepSeek API Key";
                keyInput.PlaceholderText =
                    "粘贴 sk- 开头的 DeepSeek API Key";
                deepSeekGetKey.Text = "去 DeepSeek 获取 Key  →";
                deepSeekRecharge.Text = "50 元充值说明";
                providerHint.Text =
                    "官方模式会验证 DeepSeek 余额，并自动配置 Codex 和 Claude Code。";
                configHint.Text =
                    "DeepSeek 官方模式使用 deepseek-flash，不需要填写 URL 或 Model Name。";
                configureButton.Text = "只重新配置 DeepSeek  →";
            }
            else
            {
                keyFieldLabel.Text = "其他中转站 Key";
                keyInput.PlaceholderText =
                    "粘贴中转站生成的 API Key";
                providerHint.Text =
                    "高级模式会把你填写的 URL、Key 和模型写入所选客户端。";
                configHint.Text =
                    "中转站需兼容 Codex Responses API 和 Claude Anthropic API。";
                configureButton.Text = "只重新配置高级中转站  →";
            }
            deepSeekGetKey.Visible = !customRelay;
            deepSeekRecharge.Visible = !customRelay;
            deepSeekDot.Visible = !customRelay;
            relayUrlLabel.Visible = customRelay;
            relayModelLabel.Visible = customRelay;
            relayUrlInput.Visible = customRelay;
            relayModelInput.Visible = customRelay;
            RefreshKeyState(kind);
        }

        private bool HasUsableStoredKey(ConnectionKind kind)
        {
            if (!secretStore.HasStoredKey())
            {
                return false;
            }
            if (savedConnectionKind != kind)
            {
                return false;
            }
            return kind != ConnectionKind.ErisedAI ||
                savedConnectionVersion >= ErisedConnection.ProfileVersion;
        }

        private ConnectionKind GetSelectedConnectionKind()
        {
            if (deepSeekMode != null && deepSeekMode.Checked)
            {
                return ConnectionKind.DeepSeekOfficial;
            }
            if (relayMode != null && relayMode.Checked)
            {
                return ConnectionKind.CustomRelay;
            }
            return ConnectionKind.ErisedAI;
        }

        private void OpenConnectionKeyPage()
        {
            OpenUrl(
                deepSeekMode.Checked
                    ? "https://platform.deepseek.com/api_keys"
                    : ErisedConnection.KeysUrl,
                deepSeekMode.Checked ? "DeepSeek" : "Rivo");
        }

        private static void OpenUrl(string url, string title)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                MessageBox.Show(
                    "无法打开浏览器。请手动访问：" +
                    Environment.NewLine +
                    url,
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private void RefreshKeyState(ConnectionKind kind)
        {
            if (keySafe == null)
            {
                return;
            }
            if (HasUsableStoredKey(kind))
            {
                keyInput.KeyText = String.Empty;
                keySafe.Text = "已保存 · Windows 加密";
                keySafe.ForeColor = AppTheme.Success;
            }
            else if (secretStore.HasStoredKey())
            {
                keySafe.Text = "请重新输入当前服务 Key";
                keySafe.ForeColor = AppTheme.Warning;
            }
            else
            {
                keySafe.Text = "Windows 加密保存";
                keySafe.ForeColor = AppTheme.Success;
            }
        }

        private ProgressTaskRow NewProgressRow(string title, string detail, int y)
        {
            ProgressTaskRow row = new ProgressTaskRow();
            row.Title = title;
            row.Detail = detail;
            row.SetBounds(22, y, 868, 70);
            return row;
        }

        private LinkLabel CreateLink(string text, int x, int y, int width)
        {
            LinkLabel link = new LinkLabel();
            link.Text = text;
            link.Font = AppTheme.Font(10f, FontStyle.Bold);
            link.LinkColor = AppTheme.AccentDark;
            link.ActiveLinkColor = AppTheme.Accent;
            link.VisitedLinkColor = AppTheme.AccentDark;
            link.LinkBehavior = LinkBehavior.HoverUnderline;
            link.BackColor = Color.Transparent;
            link.SetBounds(x, y, width, 28);
            return link;
        }

        private void AddToolSummary(
            Control parent,
            int x,
            string title,
            string description,
            bool chatGpt)
        {
            ToolGlyph icon = new ToolGlyph();
            icon.Glyph = chatGpt ? ToolGlyphKind.ChatGpt : ToolGlyphKind.ClaudeCode;
            icon.SetBounds(x, 28, 64, 64);
            parent.Controls.Add(icon);

            Label titleLabel = AppTheme.Label(title, 14f, FontStyle.Bold, AppTheme.Ink);
            titleLabel.BackColor = AppTheme.Surface;
            titleLabel.SetBounds(x + 80, 28, 330, 32);
            parent.Controls.Add(titleLabel);

            Label desc = AppTheme.Label(description, 11.5f, FontStyle.Regular, AppTheme.Muted);
            desc.BackColor = AppTheme.Surface;
            desc.SetBounds(x + 80, 60, 330, 28);
            parent.Controls.Add(desc);

            Label version = AppTheme.Label(
                "正在读取版本…",
                11f,
                FontStyle.Bold,
                AppTheme.Success);
            version.Name = chatGpt ? "ChatGptVersion" : "ClaudeVersion";
            version.BackColor = AppTheme.SuccessSoft;
            version.TextAlign = ContentAlignment.MiddleCenter;
            version.SetBounds(x, 116, 410, 40);
            parent.Controls.Add(version);

            Panel divider = new Panel();
            divider.BackColor = AppTheme.Border;
            divider.SetBounds(x + 430, 24, 1, 168);
            divider.Visible = chatGpt;
            parent.Controls.Add(divider);
        }

        private void ShowSetup(bool reloadProfile = true)
        {
            setupPanel.Visible = true;
            progressPanel.Visible = false;
            successPanel.Visible = false;
            stepRail.CurrentStep = 0;
            spinnerTimer.Stop();
            SetInstalling(false);
            configureHelp.Visible = true;
            if (reloadProfile)
            {
                ConnectionProfile profile = ConnectionProfileStore.Load();
                savedConnectionKind = profile.ConnectionKind;
                savedConnectionVersion = profile.ConnectionVersion;
                relayUrlInput.TextValue = profile.RelayBaseUrl ?? String.Empty;
                relayModelInput.TextValue = profile.RelayModel ?? String.Empty;
                SetConnectionMode(profile.ConnectionKind);
            }
            else
            {
                SetConnectionMode(GetSelectedConnectionKind());
            }
            ChatGptAppInfo chatGpt = ChatGptApp.Detect();
            string claudePath = ToolLocator.FindClaude();
            string claudeVersion = ToolLocator.ReadVersion(claudePath);
            string chatGptVersion = chatGpt.IsInstalled
                ? "ChatGPT " + chatGpt.Version
                : null;
            chatGptAvailable = !String.IsNullOrWhiteSpace(chatGptVersion);
            claudeAvailable = !String.IsNullOrWhiteSpace(claudeVersion);
            bool chatGptRunning = IsProcessRunning("ChatGPT", "OpenAI.Codex");
            bool claudeRunning = IsProcessRunning("claude");
            bool chatGptConfigured = IsCodexConfigured();
            bool claudeConfigured = IsClaudeConfigured();
            chatGptOption.Description = String.IsNullOrWhiteSpace(chatGptVersion)
                ? "codex_desktop · 未安装"
                : chatGptRunning
                    ? "codex_desktop · 正在运行，请先退出"
                    : "codex_desktop · 已安装 · " +
                        (chatGptConfigured ? "已配置" : "未配置");
            claudeOption.Description = String.IsNullOrWhiteSpace(claudeVersion)
                ? "claude_code · 未安装"
                : claudeRunning
                    ? "claude_code · 正在运行，请先退出"
                    : "claude_code · 已安装 · " +
                        (claudeConfigured ? "已配置" : "未配置");
            chatGptOption.DescriptionColor =
                chatGptRunning
                    ? AppTheme.Warning
                    : (chatGptConfigured ? AppTheme.Success : AppTheme.Muted);
            claudeOption.DescriptionColor =
                claudeRunning
                    ? AppTheme.Warning
                    : (claudeConfigured ? AppTheme.Success : AppTheme.Muted);
            openChatGptButton.Enabled = chatGptAvailable;
            openClaudeButton.Enabled = claudeAvailable;
            RefreshKeyState(GetSelectedConnectionKind());
            setupError.Visible = false;
        }

        private void ShowProgress(SetupOperation operation)
        {
            setupPanel.Visible = false;
            progressPanel.Visible = true;
            successPanel.Visible = false;
            stepRail.CurrentStep =
                operation == SetupOperation.InstallOrUpdate ? 1 : 2;
            progressError.Visible = false;
            retryButton.Visible = false;
            progressBackButton.Visible = false;
            progressBar.Value = 0;
            progressPercent.Text = "0%";
            progressTitle.Text =
                operation == SetupOperation.InstallOrUpdate
                    ? "正在安装或更新软件"
                    : operation == SetupOperation.Onboard
                        ? "正在自动完成接入"
                        : "正在重新配置连接";
            progressDetail.Text =
                operation == SetupOperation.InstallOrUpdate
                    ? "正在安装或更新软件，不会改动当前连接配置。"
                    : operation == SetupOperation.Onboard
                        ? "正在依次检查 Key、准备软件、备份旧配置并写入连接信息。"
                        : "正在重新写入连接配置，不会重新下载软件。";
            lastPercent = 0;
            ResetRow(
                keyRow,
                operation == SetupOperation.InstallOrUpdate
                    ? "安装/更新不需要 Key"
                    : operation == SetupOperation.Onboard
                        ? "等待验证连接信息"
                        : "等待验证");
            ResetRow(
                chatGptRow,
                operation == SetupOperation.ConfigureOnly
                    ? "配置时无需下载"
                    : (chatGptOption.Checked
                        ? (operation == SetupOperation.Onboard
                            ? "等待检查并准备"
                            : "等待安装")
                        : "已跳过"));
            ResetRow(
                claudeRow,
                operation == SetupOperation.ConfigureOnly
                    ? "配置时无需下载"
                    : (claudeOption.Checked
                        ? (operation == SetupOperation.Onboard
                            ? "等待检查并准备"
                            : "等待下载")
                        : "已跳过"));
            ResetRow(
                configRow,
                operation == SetupOperation.InstallOrUpdate
                    ? "本次不执行配置"
                    : operation == SetupOperation.Onboard
                        ? "软件准备完成后自动执行"
                        : "等待写入配置");
            ResetRow(
                shortcutRow,
                operation == SetupOperation.Onboard
                    ? "接入完成后自动创建"
                    : "等待配置");
            spinnerTimer.Start();
        }

        private void ShowSuccess(InstalledTools tools)
        {
            spinnerTimer.Stop();
            stepRail.CurrentStep =
                tools.Operation == SetupOperation.InstallOrUpdate ? 1 : 2;
            setupPanel.Visible = false;
            progressPanel.Visible = false;
            successPanel.Visible = true;
            chatGptAvailable = !String.IsNullOrWhiteSpace(tools.ChatGptVersion);
            claudeAvailable = !String.IsNullOrWhiteSpace(tools.ClaudeVersion);
            bool installedOnly =
                tools.Operation == SetupOperation.InstallOrUpdate;
            bool onboarding =
                tools.Operation == SetupOperation.Onboard;
            successTitleLabel.Text = installedOnly
                ? "软件安装或更新已完成"
                : onboarding
                    ? "安装和配置已全部完成"
                    : "连接配置已完成";
            successSubtitleLabel.Text = installedOnly
                ? "安装和配置彼此独立，当前连接配置没有被修改。"
                : onboarding
                    ? "软件检查、旧配置备份和连接写入已由启动器自动完成。"
                    : "ChatGPT 的 Codex 模式与 Claude Code 已写入最新连接信息。";
            SetVersionBadge(
                FindControl(successPanel, "ChatGptVersion") as Label,
                tools.ChatGptVersion,
                chatGptOption.Checked);
            SetVersionBadge(
                FindControl(successPanel, "ClaudeVersion") as Label,
                tools.ClaudeVersion,
                claudeOption.Checked);
            successConnectionLabel.Text =
                installedOnly
                    ? "当前配置：保持原样"
                    : "当前连接：" +
                        (String.IsNullOrWhiteSpace(tools.ConnectionLabel)
                            ? "本机配置"
                            : tools.ConnectionLabel);

            SetInstalling(false);
            keyInput.KeyText = String.Empty;
            if (tools.Warnings.Count > 0)
            {
                successTip.Text =
                    (tools.Warnings.Count == 1
                        ? "注意："
                        : "注意（" + tools.Warnings.Count + " 项）：") +
                    tools.Warnings[0] +
                    (tools.Warnings.Count > 1
                        ? " 其余提示已写入安装日志。"
                        : "");
                successTip.ForeColor = AppTheme.AccentDark;
            }
            else
            {
                successTip.Text = installedOnly
                    ? "软件可随时更新，配置也可随时单独重新执行。"
                    : onboarding
                        ? "如 ChatGPT 已打开，请从托盘完全退出后重新打开，并选择 Codex。"
                        : "如 ChatGPT 已打开，请从托盘完全退出后重新打开，并选择 Codex。";
                successTip.ForeColor = AppTheme.Muted;
            }
        }

        internal void ShowProgressPreviewForDiagnostics()
        {
            ShowProgress(SetupOperation.ConfigureOnly);
            SetInstalling(true);
            keyRow.State = StepState.Completed;
            keyRow.Detail = "Key 验证通过，已安全保存在本机";
            chatGptRow.State = StepState.Completed;
            chatGptRow.Detail = "ChatGPT 桌面版已安装";
            claudeRow.State = StepState.Running;
            claudeRow.Detail = "正在下载 Claude Code 最新版本";
            configRow.State = StepState.Pending;
            configRow.Detail = "等待安装";
            shortcutRow.State = StepState.Pending;
            shortcutRow.Detail = "等待配置";
            progressBar.Value = 46;
            progressPercent.Text = "46%";
            progressDetail.Text = "正在下载 Claude Code 最新版本";
            spinnerTimer.Start();
        }

        internal void ShowSuccessPreviewForDiagnostics()
        {
            InstalledTools tools = new InstalledTools();
            tools.Operation = SetupOperation.ConfigureOnly;
            tools.ChatGptLocation =
                @"C:\Program Files\WindowsApps\OpenAI.Codex";
            tools.ClaudePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local",
                "bin",
                "claude.exe");
            tools.ChatGptVersion = "ChatGPT 26.1111.2228.0";
            tools.ClaudeVersion = "2.1.325 (Claude Code)";
            tools.ConnectionLabel =
                "Rivo 中转站 · Codex " +
                ErisedConnection.CodexModel +
                " · Claude " +
                ErisedConnection.ClaudeModel;
            ShowSuccess(tools);
        }

        private void SetVersionBadge(Label label, string version, bool expected)
        {
            if (label == null)
            {
                return;
            }
            if (!expected)
            {
                label.Text = "本次未安装";
                label.ForeColor = AppTheme.Muted;
                label.BackColor = Color.FromArgb(30, 33, 41);
                return;
            }
            label.Text = String.IsNullOrWhiteSpace(version)
                ? "已安装，版本号将在下次启动时显示"
                : version;
        }

        private void StartOperation(SetupOperation operation)
        {
            if (worker != null && worker.IsAlive)
            {
                return;
            }
            if (!chatGptOption.Checked && !claudeOption.Checked)
            {
                ShowSetupError("请至少选择一个要操作的软件。");
                return;
            }

            currentOperation = operation;
            bool configureOnly = operation == SetupOperation.ConfigureOnly;
            bool requiresConfiguration = operation != SetupOperation.InstallOrUpdate;
            bool onboarding = operation == SetupOperation.Onboard;
            ConnectionKind connectionKind = GetSelectedConnectionKind();
            bool useCustomRelay =
                connectionKind == ConnectionKind.CustomRelay;
            string relayUrl = null;
            string relayModel = null;
            string key = null;

            if (requiresConfiguration)
            {
                if (configureOnly &&
                    chatGptOption.Checked &&
                    !ChatGptApp.Detect().IsInstalled)
                {
                    ShowSetupError(
                        "尚未安装 ChatGPT 桌面版，请先执行“一键安装或更新软件”。");
                    return;
                }
                if (chatGptOption.Checked &&
                    ChatGptApp.Detect().IsInstalled &&
                    IsProcessRunning("ChatGPT", "OpenAI.Codex"))
                {
                    ShowSetupError(
                        onboarding
                            ? "ChatGPT 正在运行。请从托盘完全退出后再执行一键安装并配置。"
                            : "ChatGPT 正在运行。请从托盘完全退出后再重新配置。");
                    return;
                }
                if (configureOnly &&
                    claudeOption.Checked &&
                    String.IsNullOrWhiteSpace(ToolLocator.FindClaude()))
                {
                    ShowSetupError(
                        "尚未安装 Claude Code，请先执行“一键安装或更新软件”。");
                    return;
                }
                if (claudeOption.Checked &&
                    !String.IsNullOrWhiteSpace(ToolLocator.FindClaude()) &&
                    IsProcessRunning("claude"))
                {
                    ShowSetupError(
                        "Claude Code 正在运行。请关闭后重新执行一键接入。");
                    return;
                }
                if (connectionKind == ConnectionKind.ErisedAI)
                {
                    string origin = String.IsNullOrWhiteSpace(
                        relayUrlInput.TextValue)
                        ? ErisedRelayApi.DefaultOrigin
                        : relayUrlInput.TextValue;
                    relayUrl = ErisedRelayApi.NormalizeOrigin(origin);
                    relayModel = String.IsNullOrWhiteSpace(
                        relayModelInput.TextValue)
                        ? ErisedRelayApi.DefaultModel
                        : relayModelInput.TextValue.Trim();
                    relayUrlInput.TextValue = relayUrl;
                    relayModelInput.TextValue = relayModel;
                }
                else if (useCustomRelay)
                {
                    string urlError;
                    relayUrl = RelayConfigValidator.NormalizeBaseUrl(
                        relayUrlInput.TextValue,
                        out urlError);
                    if (!String.IsNullOrWhiteSpace(urlError))
                    {
                        ShowSetupError(urlError);
                        relayUrlInput.FocusInput();
                        return;
                    }
                    string modelError;
                    relayModel = RelayConfigValidator.NormalizeModel(
                        relayModelInput.TextValue,
                        out modelError);
                    if (!String.IsNullOrWhiteSpace(modelError))
                    {
                        ShowSetupError(modelError);
                        relayModelInput.FocusInput();
                        return;
                    }
                    relayUrlInput.TextValue = relayUrl;
                    relayModelInput.TextValue = relayModel;
                }

                key = keyInput.KeyText.Trim();
                if (String.IsNullOrEmpty(key) &&
                    secretStore.HasStoredKey() &&
                    connectionKind != savedConnectionKind)
                {
                    ShowSetupError(
                        "切换连接方式后，请重新粘贴对应的 API Key。");
                    keyInput.Focus();
                    return;
                }
                if (String.IsNullOrEmpty(key) && HasUsableStoredKey(connectionKind))
                {
                    try
                    {
                        key = secretStore.Load();
                    }
                    catch (Exception exception)
                    {
                        ShowSetupError(exception.Message);
                        return;
                    }
                }
                if (useCustomRelay && !SecretStore.IsPlausibleRelayKey(key))
                {
                    ShowSetupError("请粘贴完整的中转站 API Key。");
                    keyInput.Focus();
                    return;
                }
                if (connectionKind == ConnectionKind.DeepSeekOfficial &&
                    !SecretStore.IsPlausibleKey(key))
                {
                    ShowSetupError(
                        "请粘贴完整的 DeepSeek API Key，Key 应以 sk- 开头。");
                    keyInput.Focus();
                    return;
                }
                if (connectionKind == ConnectionKind.ErisedAI &&
                    !SecretStore.IsPlausibleRelayKey(key))
                {
                    ShowSetupError("请粘贴完整的 Rivo API Key。");
                    keyInput.Focus();
                    return;
                }
            }

            LauncherCredentials launcherCredentials =
                new LauncherCredentialStore().Load();
            InstallRequest request = new InstallRequest();
            request.Operation = operation;
            request.ApiKey = key;
            request.LauncherApiKey = launcherCredentials == null
                ? null
                : launcherCredentials.ApiKey;
            request.LauncherRelayBaseUrl = launcherCredentials == null
                ? null
                : launcherCredentials.RelayBaseUrl;
            request.LauncherRelayModel = launcherCredentials == null
                ? null
                : launcherCredentials.RelayModel;
            request.InstallChatGpt = chatGptOption.Checked;
            request.InstallClaudeCode = claudeOption.Checked;
            request.InstallOpenCode = openCodeOption.Checked;
            request.InstallT3 = t3Option.Checked;
            request.ConnectionKind = connectionKind;
            request.UseCustomRelay = useCustomRelay;
            request.RelayBaseUrl = relayUrl;
            request.RelayModel = relayModel;
            key = null;

            logs.Clear();
            ResetPersistentLog();
            installStarted = DateTime.Now.TimeOfDay;
            ShowProgress(operation);
            SetInstalling(true);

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
                            BeginInvoke(new Action<InstallUpdate>(ApplyUpdate), update);
                        });
                    InstalledTools tools = service.Run(request);
                    if (IsDisposed || !IsHandleCreated)
                    {
                        return;
                    }
                    BeginInvoke(new Action<InstalledTools>(ShowSuccess), tools);
                }
                catch (Exception exception)
                {
                    if (IsDisposed || !IsHandleCreated)
                    {
                        return;
                    }
                    string message = exception is UserFacingException
                        ? exception.Message
                        : "操作没有完成，请检查网络后重试。";
                    BeginInvoke(new Action<string>(ShowInstallFailure), message);
                }
            });
            worker.IsBackground = true;
            worker.Name = onboarding
                ? "FastAgent Onboarding"
                : (configureOnly
                    ? "FastAgent Configuration"
                    : "FastAgent Update");
            worker.Start();
        }

        private void ApplyUpdate(InstallUpdate update)
        {
            if (!String.IsNullOrWhiteSpace(update.LogLine))
            {
                TimeSpan elapsed = DateTime.Now.TimeOfDay - installStarted;
                string line =
                    "[" + elapsed.ToString(@"mm\:ss") + "] " +
                    update.LogLine;
                logs.Add(line);
                AppendPersistentLog(line);
            }

            ProgressTaskRow row = FindRow(update.StepId);
            if (row != null)
            {
                row.State = update.State;
                row.Detail = update.Detail ?? row.Detail;
            }

            if (update.OverallPercent >= 0)
            {
                progressBar.Value = update.OverallPercent;
                progressPercent.Text = update.OverallPercent + "%";
                if (update.OverallPercent > lastPercent)
                {
                    lastPercent = update.OverallPercent;
                }
            }
            if (row != null && update.State == StepState.Running && !String.IsNullOrWhiteSpace(update.Detail))
            {
                progressDetail.Text = update.Detail;
            }
        }

        private void ShowInstallFailure(string message)
        {
            spinnerTimer.Stop();
            SetInstalling(false);
            progressError.Text = message;
            progressError.Visible = true;
            retryButton.Visible = true;
            progressBackButton.Visible = true;
            progressDetail.Text = "安装暂停了。可以直接重试，或返回检查 Key 和网络。";
        }

        private static string PersistentLogPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent",
                    "last-install.log");
            }
        }

        private static void ResetPersistentLog()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PersistentLogPath));
                File.WriteAllText(
                    PersistentLogPath,
                    ErisedConnection.ProductName + " 安装日志 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                    Environment.NewLine);
            }
            catch
            {
            }
        }

        private static void AppendPersistentLog(string line)
        {
            try
            {
                File.AppendAllText(
                    PersistentLogPath,
                    line + Environment.NewLine);
            }
            catch
            {
            }
        }

        private ProgressTaskRow FindRow(string stepId)
        {
            if (stepId == "key") return keyRow;
            if (stepId == "chatgpt") return chatGptRow;
            if (stepId == "claude") return claudeRow;
            if (stepId == "config") return configRow;
            if (stepId == "shortcuts") return shortcutRow;
            return null;
        }

        private static void ResetRow(ProgressTaskRow row, string detail)
        {
            row.State = StepState.Pending;
            row.Detail = detail;
        }

        private void SetInstalling(bool installing)
        {
            installUpdateButton.Enabled = !installing;
            onboardButton.Enabled = !installing;
            configureButton.Enabled = !installing;
            openChatGptButton.Enabled =
                !installing && chatGptAvailable;
            openClaudeButton.Enabled =
                !installing && claudeAvailable;
            chatGptOption.Enabled = !installing;
            claudeOption.Enabled = !installing;
            openCodeOption.Enabled = !installing;
            t3Option.Enabled = !installing;
            erisedMode.Enabled = !installing;
            deepSeekMode.Enabled = !installing;
            relayMode.Enabled = !installing;
            keyInput.Enabled = !installing;
            relayUrlInput.Enabled = !installing;
            relayModelInput.Enabled = !installing;
            uninstallLink.Enabled = !installing;
        }

        private void ShowSetupError(string message)
        {
            configureHelp.Visible = false;
            setupError.FillColor = AppTheme.ErrorSoft;
            setupError.TextColor = AppTheme.Error;
            setupError.Text = message;
            setupError.Visible = true;
        }

        private void ShowGuide()
        {
            using (GuideForm guide = new GuideForm())
            {
                guide.ShowDialog(this);
            }
        }

        private void LaunchChatGpt()
        {
            try
            {
                ChatGptApp.Launch();
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    exception.Message,
                    "打开 ChatGPT",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private void LaunchClaudeCode()
        {
            string path = ToolLocator.FindClaude();
            if (String.IsNullOrWhiteSpace(path))
            {
                MessageBox.Show(
                    "尚未找到 Claude Code，请先安装或更新软件。",
                    "打开 Claude Code",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Environment.GetFolderPath(
                        Environment.SpecialFolder.UserProfile)
                });
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    "无法启动 Claude Code：" + exception.Message,
                    "打开 Claude Code",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private void ShowFaq()
        {
            using (FaqForm faq = new FaqForm())
            {
                faq.ShowDialog(this);
            }
        }

        private void ShowUninstall()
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

        private static Control FindControl(Control parent, string name)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control child = parent.Controls[i];
                if (child.Name == name)
                {
                    return child;
                }
                Control nested = FindControl(child, name);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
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

        private static bool IsCodexConfigured()
        {
            try
            {
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".codex");
                }
                string configPath = Path.Combine(codexHome, "config.toml");
                if (!File.Exists(configPath))
                {
                    return false;
                }
                string text = File.ReadAllText(configPath);
                return text.IndexOf(
                        "[model_providers.deepseek",
                        StringComparison.Ordinal) >= 0 ||
                    text.IndexOf(
                        "[model_providers.fastagent_relay",
                        StringComparison.Ordinal) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsClaudeConfigured()
        {
            try
            {
                string configRoot = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (String.IsNullOrWhiteSpace(configRoot))
                {
                    configRoot = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".claude");
                }
                string settingsPath = Path.Combine(configRoot, "settings.json");
                if (!File.Exists(settingsPath))
                {
                    return false;
                }
                return File.ReadAllText(settingsPath).IndexOf(
                    "ANTHROPIC_BASE_URL",
                    StringComparison.Ordinal) >= 0;
            }
            catch
            {
                return false;
            }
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

        private void EnableRoundedCorners()
        {
            try
            {
                int preference = 2;
                DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int));
            }
            catch
            {
            }
        }

        private void ApplyTaskbarIcon()
        {
            try
            {
                smallWindowIcon = EmbeddedAssets.LoadAppIcon(32);
                largeWindowIcon = EmbeddedAssets.LoadAppIcon(64);
                Icon = largeWindowIcon;
                SendMessageIcon(
                    Handle,
                    0x0080,
                    IntPtr.Zero,
                    smallWindowIcon.Handle);
                SendMessageIcon(
                    Handle,
                    0x0080,
                    new IntPtr(1),
                    largeWindowIcon.Handle);
            }
            catch
            {
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (worker != null && worker.IsAlive)
            {
                MessageBox.Show(
                    "安装正在进行，请等待完成后再关闭窗口。",
                    ErisedConnection.ProductName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                eventArgs.Cancel = true;
                return;
            }
            base.OnFormClosing(eventArgs);
        }
    }
}
