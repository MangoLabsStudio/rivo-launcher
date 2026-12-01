using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class LauncherAccessForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr window,
            int message,
            int wParam,
            int lParam);

        private readonly LauncherCredentialStore credentialStore;
        private readonly Action<string> ipcHandler;
        private CardPanel pasteCard;
        private PlainInput originInput;
        private KeyInput keyInput;
        private AccentButton continueButton;
        private OutlineButton pasteToggle;
        private ProgressTaskRow loginActivity;
        private TipBanner error;
        private System.Windows.Forms.Timer activityTimer;
        private bool showingPaste;
        private bool finishing;
        private int loginGeneration;
        private int lastOpenedLoginGeneration = -1;

        public LauncherAccessForm()
        {
            credentialStore = new LauncherCredentialStore();
            ipcHandler = HandleIncomingUrl;
            Text = "登录 Rivo";
            ClientSize = new Size(760, 660);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            ShowInTaskbar = true;
            ShowIcon = true;
            Icon = EmbeddedAssets.LoadAppIcon(64);
            DoubleBuffered = true;
            BuildInterface();
            activityTimer = new System.Windows.Forms.Timer();
            activityTimer.Interval = 90;
            activityTimer.Tick += delegate { loginActivity.Tick(); };
            activityTimer.Start();
            UiScale.Apply(this, 760, 660);
            LauncherIpc.Subscribe(ipcHandler);
            Shown += delegate { OpenSystemLogin(); };
        }

        public LauncherCredentials Credentials { get; private set; }

        private void BuildInterface()
        {
            BrandMark mark = new BrandMark();
            mark.SetBounds(36, 30, 64, 64);
            Controls.Add(mark);

            Label eyebrow = AppTheme.Label(
                "RIVO · 第一步",
                10.5f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(120, 30, 500, 24);
            Controls.Add(eyebrow);

            Label title = AppTheme.Label(
                "登录 Rivo",
                27f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(120, 54, 580, 48);
            Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "打开助手后先在系统浏览器登录 rivoapi.ai。Google 和邮箱都在浏览器里完成。登录后会自动创建密钥并接入官方应用。",
                11.2f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(36, 112, 688, 48);
            Controls.Add(subtitle);

            CardPanel waiting = new CardPanel();
            waiting.SetBounds(36, 170, 688, 168);
            Controls.Add(waiting);

            Label waitingTitle = AppTheme.Label(
                "正在系统浏览器里打开登录页",
                14.2f,
                FontStyle.Bold,
                AppTheme.Ink);
            waitingTitle.BackColor = AppTheme.Surface;
            waitingTitle.SetBounds(24, 22, 640, 28);
            waiting.Controls.Add(waitingTitle);

            Label waitingBody = AppTheme.Label(
                "用你平时的浏览器登录。登录完成后浏览器会把钥匙交回启动器，不用粘贴。",
                11.4f,
                FontStyle.Regular,
                AppTheme.Muted);
            waitingBody.BackColor = AppTheme.Surface;
            waitingBody.SetBounds(24, 56, 640, 44);
            waiting.Controls.Add(waitingBody);

            loginActivity = new ProgressTaskRow();
            loginActivity.Name = "LoginActivity";
            loginActivity.SetBounds(24, 100, 640, 54);
            loginActivity.Title = "等待浏览器登录";
            loginActivity.Detail = "正在打开系统浏览器登录 Rivo。登录完成后会自动创建密钥并配置。";
            loginActivity.State = StepState.Running;
            waiting.Controls.Add(loginActivity);

            pasteCard = new CardPanel();
            pasteCard.SetBounds(36, 350, 688, 168);
            pasteCard.Visible = false;
            Controls.Add(pasteCard);

            Label originLabel = AppTheme.Label(
                "中转站 URL",
                12f,
                FontStyle.Bold,
                AppTheme.Ink);
            originLabel.BackColor = AppTheme.Surface;
            originLabel.SetBounds(24, 16, 620, 24);
            pasteCard.Controls.Add(originLabel);

            originInput = new PlainInput();
            originInput.PlaceholderText = ErisedRelayApi.DefaultOrigin;
            originInput.TextValue = ErisedRelayApi.DefaultOrigin;
            originInput.SetBounds(24, 42, 640, 48);
            pasteCard.Controls.Add(originInput);

            Label keyLabel = AppTheme.Label(
                "Key",
                12f,
                FontStyle.Bold,
                AppTheme.Ink);
            keyLabel.BackColor = AppTheme.Surface;
            keyLabel.SetBounds(24, 96, 620, 22);
            pasteCard.Controls.Add(keyLabel);

            keyInput = new KeyInput();
            keyInput.PlaceholderText = "已有 Key 可以粘贴，登录后不用填";
            keyInput.SetBounds(24, 118, 640, 40);
            pasteCard.Controls.Add(keyInput);

            error = new TipBanner();
            error.FillColor = AppTheme.ErrorSoft;
            error.TextColor = AppTheme.Error;
            error.SetBounds(36, 528, 688, 48);
            error.Visible = false;
            Controls.Add(error);

            OutlineButton deleteButton = new OutlineButton();
            deleteButton.Name = "DeleteLauncherButton";
            deleteButton.Text = "一键删除启动器";
            deleteButton.SetBounds(36, 592, 168, 46);
            deleteButton.Click += delegate { OpenUninstaller(); };
            Controls.Add(deleteButton);

            pasteToggle = new OutlineButton();
            pasteToggle.Text = "已有 Key，手动粘贴";
            pasteToggle.SetBounds(214, 592, 168, 46);
            pasteToggle.Click += delegate { TogglePaste(); };
            Controls.Add(pasteToggle);

            OutlineButton reopen = new OutlineButton();
            reopen.Text = "重新打开系统浏览器";
            reopen.SetBounds(392, 592, 176, 46);
            reopen.Click += delegate { BeginSiteLogin(); };
            Controls.Add(reopen);

            continueButton = new AccentButton();
            continueButton.Text = "下一步：接入官方应用  →";
            continueButton.SetBounds(578, 592, 146, 46);
            continueButton.Visible = false;
            continueButton.Click += delegate { ValidatePastedKey(); };
            Controls.Add(continueButton);
            AcceptButton = continueButton;

            WindowButton closeButton = new WindowButton();
            closeButton.IsClose = true;
            closeButton.SetBounds(ClientSize.Width - 52, 12, 38, 30);
            closeButton.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(closeButton);

            MouseDown += DragWindow;
            foreach (Control control in Controls)
            {
                if (control is Label || control is TipBanner)
                {
                    control.MouseDown += DragWindow;
                }
            }
        }

        private void BeginSiteLogin()
        {
            loginGeneration++;
            lastOpenedLoginGeneration = -1;
            SetStatus(
                "正在打开系统浏览器登录 Rivo。登录完成后会自动创建密钥并配置。",
                null);
            OpenSystemLogin();
        }

        private void OpenSystemLogin()
        {
            if (lastOpenedLoginGeneration == loginGeneration)
            {
                return;
            }
            lastOpenedLoginGeneration = loginGeneration;
            if (SiteLoginBrowser.Open())
            {
                SetStatus(
                    "已打开系统浏览器。Google 和邮箱都在浏览器里完成。登录后会自动回到启动器。",
                    null);
            }
            else
            {
                SetStatus(
                    "无法打开系统浏览器，请检查默认浏览器后重试。",
                    "无法打开系统浏览器，请检查默认浏览器后重试。");
            }
        }

        private void TogglePaste()
        {
            showingPaste = !showingPaste;
            pasteCard.Visible = showingPaste;
            continueButton.Visible = showingPaste;
            pasteToggle.Text = showingPaste ? "收起手动粘贴" : "已有 Key，手动粘贴";
            if (showingPaste)
            {
                loginActivity.State = StepState.Pending;
                loginActivity.Title = "使用已有 Key";
                loginActivity.Detail = "填写中转站 URL 和 Key，然后点击“下一步”。";
                keyInput.Focus();
            }
            else
            {
                loginActivity.State = StepState.Running;
                loginActivity.Title = "等待浏览器登录";
                loginActivity.Detail = "登录完成后会自动回到启动器并继续。";
            }
            loginActivity.Invalidate();
        }

        private void HandleIncomingUrl(string url)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(HandleIncomingUrl), url);
                return;
            }
            if (String.IsNullOrWhiteSpace(url))
            {
                return;
            }
            if (url.StartsWith("activate:", StringComparison.OrdinalIgnoreCase))
            {
                if (WindowState == FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Normal;
                }
                Activate();
                BringToFront();
                return;
            }

            string key;
            string origin;
            if (!LauncherAuthURL.TryParse(url, out key, out origin))
            {
                if (LauncherProtocol.LooksLikeAuth(url))
                {
                    SetStatus("站点回跳的 Key 不完整。", "站点回跳的 Key 不完整。");
                }
                return;
            }
            FinishMintedKey(key, origin);
        }

        private void ValidatePastedKey()
        {
            string origin;
            try
            {
                origin = ErisedRelayApi.NormalizeOrigin(originInput.TextValue);
            }
            catch (Exception exception)
            {
                SetStatus(exception.Message, exception.Message);
                return;
            }
            FinishMintedKey(keyInput.KeyText, origin);
        }

        private void FinishMintedKey(string rawKey, string origin)
        {
            if (finishing)
            {
                return;
            }
            string secret = ErisedRelayApi.AsSecret(rawKey);
            string resolvedOrigin = String.IsNullOrWhiteSpace(origin)
                ? ErisedRelayApi.DefaultOrigin
                : origin;
            finishing = true;
            continueButton.Enabled = false;
            SetStatus("密钥已就绪，正在验证并接入官方应用…", null);
            int generation = loginGeneration;
            Thread worker = new Thread(delegate()
            {
                try
                {
                    List<string> ids = ErisedRelayApi.Validate(secret, resolvedOrigin);
                    string gpt = ErisedRelayApi.PreferredGPTModel(ids);
                    string claude = ErisedRelayApi.PreferredClaudeModel(ids);
                    LauncherCredentials credentials = new LauncherCredentials
                    {
                        ApiKey = secret,
                        RelayBaseUrl = ErisedRelayApi.NormalizeOrigin(resolvedOrigin),
                        RelayModel = gpt,
                        ClaudeModel = claude
                    };
                    credentialStore.Save(credentials);
                    if (IsDisposed || !IsHandleCreated)
                    {
                        return;
                    }
                    BeginInvoke(new Action(delegate
                    {
                        if (generation != loginGeneration)
                        {
                            finishing = false;
                            continueButton.Enabled = true;
                            return;
                        }
                        Credentials = credentials;
                        DialogResult = DialogResult.OK;
                        Close();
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
                        finishing = false;
                        continueButton.Enabled = true;
                        SetStatus(exception.Message, exception.Message);
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Name = "Rivo Launcher Login";
            worker.Start();
        }

        private void SetStatus(string status, string errorText)
        {
            loginActivity.Title = String.IsNullOrWhiteSpace(errorText)
                ? "等待浏览器登录"
                : "登录未完成";
            loginActivity.Detail = status;
            loginActivity.State = String.IsNullOrWhiteSpace(errorText)
                ? StepState.Running
                : StepState.Failed;
            loginActivity.Invalidate();
            if (String.IsNullOrWhiteSpace(errorText))
            {
                error.Visible = false;
            }
            else
            {
                error.Text = errorText;
                error.Visible = true;
            }
        }

        private void OpenUninstaller()
        {
            using (UninstallForm uninstall = new UninstallForm())
            {
                uninstall.ShowDialog(this);
                if (uninstall.UninstallStarted)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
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

        protected override void OnFormClosed(FormClosedEventArgs eventArgs)
        {
            if (activityTimer != null)
            {
                activityTimer.Stop();
            }
            LauncherIpc.Unsubscribe(ipcHandler);
            base.OnFormClosed(eventArgs);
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
