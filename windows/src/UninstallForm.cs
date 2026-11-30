using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class UninstallForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr window,
            int message,
            int wParam,
            int lParam);

        private Label eyebrow;
        private Label title;
        private Label detail;
        private TipBanner warning;
        private TipBanner error;
        private AccentButton uninstallButton;
        private OutlineButton cancelButton;
        private System.Windows.Forms.Timer closeTimer;

        public UninstallForm()
        {
            Text = "卸载 Rivo Launcher";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(700, 620);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BuildInterface();
            UiScale.Apply(this, 700, 620);
            Shown += delegate
            {
                uninstallButton.Focus();
            };
        }

        public bool UninstallStarted { get; private set; }

        private void BuildInterface()
        {
            BrandMark mark = new BrandMark();
            mark.SetBounds(38, 32, 66, 66);
            Controls.Add(mark);

            eyebrow = AppTheme.Label(
                "RIVO LAUNCHER · 安全卸载",
                10.8f,
                FontStyle.Bold,
                AppTheme.Warning);
            eyebrow.SetBounds(124, 34, 430, 24);
            Controls.Add(eyebrow);

            title = AppTheme.Label(
                "彻底卸载启动器？",
                25f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(124, 58, 500, 46);
            Controls.Add(title);

            detail = AppTheme.Label(
                "会清除启动器全部本地数据，但不会修改 Codex 和 Claude Code 配置。",
                12f,
                FontStyle.Regular,
                AppTheme.Muted);
            detail.SetBounds(38, 124, 620, 28);
            Controls.Add(detail);

            CardPanel keepCard = new CardPanel();
            keepCard.Radius = 16;
            keepCard.SetBounds(38, 168, 624, 140);
            Controls.Add(keepCard);

            Label keepTitle = AppTheme.Label(
                "这些不会改变",
                13.5f,
                FontStyle.Bold,
                AppTheme.Success);
            keepTitle.BackColor = AppTheme.Surface;
            keepTitle.SetBounds(24, 20, 570, 28);
            keepCard.Controls.Add(keepTitle);

            Label keepBody = AppTheme.Label(
                "ChatGPT 桌面版、Claude Code 及其桌面快捷方式会保留；\n" +
                "config.toml、settings.json 和其他配置文件不会被修改。",
                11.6f,
                FontStyle.Regular,
                AppTheme.Ink);
            keepBody.BackColor = AppTheme.Surface;
            keepBody.SetBounds(24, 58, 570, 66);
            keepCard.Controls.Add(keepBody);

            CardPanel removeCard = new CardPanel();
            removeCard.Radius = 16;
            removeCard.SetBounds(38, 326, 624, 128);
            Controls.Add(removeCard);

            Label removeTitle = AppTheme.Label(
                "会彻底删除",
                13.5f,
                FontStyle.Bold,
                AppTheme.Error);
            removeTitle.BackColor = AppTheme.Surface;
            removeTitle.SetBounds(24, 18, 570, 28);
            removeCard.Controls.Add(removeTitle);

            Label removeText = AppTheme.Label(
                "启动器程序、本地 API Key、连接设置、缓存、日志、\n" +
                "启动器快捷方式以及 Windows 卸载信息。",
                11.4f,
                FontStyle.Regular,
                AppTheme.Ink);
            removeText.BackColor = AppTheme.Surface;
            removeText.SetBounds(24, 54, 570, 58);
            removeCard.Controls.Add(removeText);

            warning = new TipBanner();
            warning.FillColor = AppTheme.WarningSoft;
            warning.TextColor = AppTheme.Warning;
            warning.Text =
                "如果两个客户端当前通过启动器读取 Key，卸载后需重新安装启动器恢复读取组件。";
            warning.SetBounds(38, 472, 624, 54);
            Controls.Add(warning);

            error = new TipBanner();
            error.FillColor = AppTheme.ErrorSoft;
            error.TextColor = AppTheme.Error;
            error.SetBounds(38, 472, 624, 54);
            error.Visible = false;
            Controls.Add(error);

            cancelButton = new OutlineButton();
            cancelButton.Text = "取消";
            cancelButton.SetBounds(260, 548, 150, 46);
            cancelButton.Click += delegate { Close(); };
            Controls.Add(cancelButton);

            uninstallButton = new AccentButton();
            uninstallButton.Text = "彻底卸载  →";
            uninstallButton.SetBounds(424, 542, 238, 52);
            uninstallButton.Click += delegate { StartUninstall(); };
            Controls.Add(uninstallButton);

            WindowButton closeButton = new WindowButton();
            closeButton.IsClose = true;
            closeButton.SetBounds(ClientSize.Width - 52, 12, 38, 30);
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);

            closeTimer = new System.Windows.Forms.Timer();
            closeTimer.Interval = 1400;
            closeTimer.Tick += delegate
            {
                closeTimer.Stop();
                DialogResult = DialogResult.OK;
                Close();
            };

            MouseDown += DragWindow;
            foreach (Control control in Controls)
            {
                if (control is Label || control is TipBanner)
                {
                    control.MouseDown += DragWindow;
                }
            }
        }

        private void StartUninstall()
        {
            uninstallButton.Enabled = false;
            cancelButton.Enabled = false;
            warning.Visible = false;
            error.Visible = false;
            eyebrow.Text = "ERISED AI LAUNCHER · 正在彻底卸载";
            title.Text = "正在清理全部启动器数据…";
            detail.Text = "Codex 和 Claude Code 的配置文件不会被修改。";

            try
            {
                UninstallService.Schedule(Process.GetCurrentProcess().Id);
                UninstallStarted = true;
                eyebrow.ForeColor = AppTheme.Success;
                title.Text = "清理已开始";
                detail.Text = "窗口关闭后，启动器和本地数据将不再出现在电脑上。";
                uninstallButton.Text = "即将关闭";
                uninstallButton.Enabled = true;
                closeTimer.Start();
            }
            catch (Exception exception)
            {
                eyebrow.Text = "ERISED AI LAUNCHER · 卸载未完成";
                title.Text = "暂时无法卸载";
                detail.Text = "请关闭其他启动器窗口后再试一次。";
                error.Text = exception.Message;
                error.Visible = true;
                uninstallButton.Enabled = true;
                cancelButton.Enabled = true;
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
