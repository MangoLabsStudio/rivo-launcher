using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class GuideForm : Form
    {
        public const string TopUpUrl = "https://rivoapi.ai/overview";
        public const string ApiKeysUrl = ErisedConnection.KeysUrl;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, int wParam, int lParam);

        public GuideForm()
        {
            Text = "Rivo Launcher · 登录指南";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(660, 610);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BuildInterface();
            UiScale.Apply(this, 660, 610);
        }

        private void BuildInterface()
        {
            Label eyebrow = AppTheme.Label(
                "RIVO 新手接入指南",
                8f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(36, 26, 400, 22);
            Controls.Add(eyebrow);

            Label title = AppTheme.Label(
                "登录 Rivo 后自动创建密钥",
                20f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(36, 50, 560, 46);
            Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "打开启动器后会先在系统浏览器登录 rivoapi.ai。登录后自动创建密钥并接入官方应用。",
                9.2f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(36, 98, 580, 28);
            Controls.Add(subtitle);

            TipBanner tip = new TipBanner();
            tip.Text = "模型由启动器自动选择；安装和配置本身不调用模型";
            tip.SetBounds(36, 140, 588, 46);
            Controls.Add(tip);

            AddStepCard(36, 204, "1", "打开启动器", "启动器会用系统浏览器打开 rivoapi.ai 登录页。");
            AddStepCard(36, 284, "2", "在浏览器里登录 Rivo", "Google 和邮箱都在系统浏览器里完成。新账号默认有体验余额。");
            AddStepCard(36, 364, "3", "回到启动器", "站点会自动创建密钥并交回启动器，随后一次接入官方 ChatGPT 和 Claude Code。");

            OutlineButton topUp = new OutlineButton();
            topUp.Text = "打开控制台";
            topUp.SetBounds(36, 472, 178, 44);
            topUp.Click += delegate { OpenUrl(TopUpUrl); };
            Controls.Add(topUp);

            AccentButton keys = new AccentButton();
            keys.Text = "去创建 API Key →";
            keys.SetBounds(226, 472, 214, 48);
            keys.Click += delegate { OpenUrl(ApiKeysUrl); };
            Controls.Add(keys);

            OutlineButton close = new OutlineButton();
            close.Text = "返回安装";
            close.SetBounds(478, 472, 146, 44);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Label safety = AppTheme.Label(
                "Key 使用 Windows 加密保存，只写入本机启动器、Codex 和 Claude Code 配置。",
                8.2f,
                FontStyle.Regular,
                AppTheme.Muted);
            safety.SetBounds(36, 542, 580, 22);
            Controls.Add(safety);

            WindowButton closeButton = new WindowButton();
            closeButton.IsClose = true;
            closeButton.SetBounds(ClientSize.Width - 50, 12, 38, 30);
            closeButton.Click += delegate { Close(); };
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

        private void AddStepCard(int x, int y, string number, string heading, string description)
        {
            CardPanel card = new CardPanel();
            card.Radius = 14;
            card.SetBounds(x, y, 588, 66);
            Controls.Add(card);

            Label numberLabel = AppTheme.Label(
                number,
                9.2f,
                FontStyle.Bold,
                Color.White);
            numberLabel.TextAlign = ContentAlignment.MiddleCenter;
            numberLabel.BackColor = AppTheme.Accent;
            numberLabel.SetBounds(16, 17, 32, 32);
            card.Controls.Add(numberLabel);

            Label title = AppTheme.Label(heading, 9.4f, FontStyle.Bold, AppTheme.Ink);
            title.BackColor = AppTheme.Surface;
            title.SetBounds(64, 10, 490, 24);
            card.Controls.Add(title);

            Label text = AppTheme.Label(description, 8.4f, FontStyle.Regular, AppTheme.Muted);
            text.BackColor = AppTheme.Surface;
            text.SetBounds(64, 32, 500, 22);
            card.Controls.Add(text);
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

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                MessageBox.Show(
                    "无法打开浏览器。请手动访问：" + Environment.NewLine + url,
                    ErisedConnection.ProductName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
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
    }
}

