using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class FaqForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, int wParam, int lParam);

        public FaqForm()
        {
            Text = "常见问题";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(820, 680);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = AppTheme.Canvas;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BuildInterface();
            UiScale.Apply(this, 820, 680);
        }

        private void BuildInterface()
        {
            Label eyebrow = AppTheme.Label(
                "RIVO LAUNCHER · 新手帮助",
                8f,
                FontStyle.Bold,
                AppTheme.Accent);
            eyebrow.SetBounds(30, 22, 320, 20);
            Controls.Add(eyebrow);

            Label title = AppTheme.Label(
                "常见问题与解决方法",
                20f,
                FontStyle.Bold,
                AppTheme.Ink);
            title.SetBounds(30, 46, 520, 40);
            Controls.Add(title);

            Label subtitle = AppTheme.Label(
                "先看这里。大多数安装和使用问题都有直接处理步骤。",
                8.8f,
                FontStyle.Regular,
                AppTheme.Muted);
            subtitle.SetBounds(30, 88, 600, 24);
            Controls.Add(subtitle);

            Panel content = new Panel();
            content.BackColor = AppTheme.Canvas;
            content.AutoScroll = true;
            content.SetBounds(28, 124, 764, 458);
            Controls.Add(content);

            int y = 0;
            y = AddFaq(
                content,
                y,
                "为什么要先登录 Rivo？",
                "打开启动器后会先在系统浏览器登录 rivoapi.ai。登录完成后站点自动创建（或复用）名为 Rivo Launcher 的密钥，并交回启动器。不用自己去控制台复制 Key。");
            y = AddFaq(
                content,
                y,
                "Rivo Launcher 本身可以聊天吗？",
                "不提供聊天界面。Rivo Launcher 只负责安装、配置和更新客户端。实际任务在 ChatGPT 的 Codex 模式或 Claude Code 中使用。");
            y = AddFaq(
                content,
                y,
                "安装时为什么没有调用模型？",
                "下载工具和写入配置本身不会调用模型。只有 Codex CLI 深度清理、ChatGPT 的 Codex 模式或 Claude Code 真正提交任务时，才会按 Rivo 控制台的价格计费。");
            y = AddFaq(
                content,
                y,
                "Key 无效或余额不足怎么办？",
                "先在 rivoapi.ai 确认登录有效、账户有体验余额或充值余额。启动器只验证 Key 和模型访问权限，不会修改或转移资金。");
            y = AddFaq(
                content,
                y,
                "怎样使用其他中转站？",
                "默认登录 Rivo。已有 Key 仍可在登录页展开手动粘贴。该中转站需要同时兼容 Codex Responses API 和 Claude Anthropic API。");
            y = AddFaq(
                content,
                y,
                "Claude Code 下载很慢，是否卡住了？",
                "新版会显示已下载大小、百分比和速度，并支持断点续传。只要数字仍在增加就不是卡死；网络中断后点击重试会继续下载。");
            y = AddFaq(
                content,
                y,
                "Claude Code 提示 SSL/TLS handshake failed 怎么办？",
                "新版会优先通过 Windows 应用安装器安装 Claude Code，并自动切换到兼容的网络下载方式。如果仍然提示握手失败，请校准 Windows 日期和时间，暂时关闭代理、VPN 或网络加速器后重试，并确认网络允许访问 downloads.claude.ai。");
            y = AddFaq(
                content,
                y,
                "以前配置过其他中转 API，为什么还能调用旧地址？",
                "旧环境变量或旧认证 Token 可能优先级更高。Rivo Launcher 会备份原配置并移除冲突的旧认证项；如果用户环境变量仍在抢占，启动器会显示警告。");
            y = AddFaq(
                content,
                y,
                "ChatGPT 的普通聊天也会使用 Rivo 吗？",
                "不会。Rivo Launcher 只配置 ChatGPT 桌面版里的 Codex 模式。普通 ChatGPT 聊天仍由 OpenAI 账号和套餐控制，不在本工具的配置范围内。");
            y = AddFaq(
                content,
                y,
                "安装/更新和重新配置有什么区别？",
                "“一键安装并配置”是自动模式，会依次检查连接、安装或更新软件、备份旧配置并写入连接信息。“一键安装或更新软件”只下载或升级软件，不需要 Key；“只重新配置”只写 Key、URL 和 Model Name。三个入口都能随时重复执行。");
            y = AddFaq(
                content,
                y,
                "怎样彻底卸载启动器？会改 ChatGPT 配置吗？",
                "点击左下角“卸载启动器”，或从 Windows“设置 → 应用 → 已安装的应用”卸载。会清除启动器程序、本地 Key、设置、缓存、日志和启动器快捷方式，使启动器恢复到未安装状态；ChatGPT、Claude Code 及其桌面快捷方式和配置文件都会保留。如果客户端当前通过启动器读取 Key，卸载后需重新安装启动器恢复读取组件。");
            y = AddFaq(
                content,
                y,
                "为什么不需要学习 Tailscale 或 cc-switch？",
                "这些是配置和网络层的工具，普通用户无需理解。Rivo Launcher 把必要的下载、认证、路径和配置过程放在后台完成。");
            y = AddFaq(
                content,
                y,
                "遇到其他错误时应该提供什么？",
                "打开“安装日志”，复制最近一次失败信息即可。日志已经隐藏 API Key，可以安全发给技术支持。");

            OutlineButton openLogs = new OutlineButton();
            openLogs.Text = "打开日志文件夹";
            openLogs.SetBounds(30, 600, 174, 44);
            openLogs.Click += delegate { OpenLogFolder(); };
            Controls.Add(openLogs);

            AccentButton close = new AccentButton();
            close.Text = "返回 Rivo Launcher";
            close.SetBounds(596, 596, 194, 48);
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Label safety = AppTheme.Label(
                "日志不包含 API Key",
                8.2f,
                FontStyle.Bold,
                AppTheme.Success);
            safety.SetBounds(220, 610, 240, 24);
            Controls.Add(safety);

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

        private int AddFaq(Control parent, int y, string question, string answer)
        {
            CardPanel card = new CardPanel();
            card.Radius = 14;
            card.SetBounds(0, y, 740, 112);
            parent.Controls.Add(card);

            Label q = AppTheme.Label(question, 9.6f, FontStyle.Bold, AppTheme.Ink);
            q.BackColor = AppTheme.Surface;
            q.SetBounds(20, 13, 690, 25);
            card.Controls.Add(q);

            Label a = AppTheme.Label(answer, 8.3f, FontStyle.Regular, AppTheme.Muted);
            a.BackColor = AppTheme.Surface;
            a.SetBounds(20, 40, 690, 58);
            card.Controls.Add(a);
            return y + 122;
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

        private static void OpenLogFolder()
        {
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent");
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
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
