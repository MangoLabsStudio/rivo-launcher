using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace FastAgent
{
    internal sealed class LogWindow : Form
    {
        public LogWindow(IList<string> lines)
        {
            Text = "安装日志";
            ClientSize = new Size(780, 520);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(640, 420);
            BackColor = AppTheme.Canvas;
            Font = AppTheme.Font(9f);
            BuildInterface(lines);
            UiScale.Apply(this, 780, 520);
        }

        private void BuildInterface(IList<string> lines)
        {
            Label title = AppTheme.Label("安装日志", 15f, FontStyle.Bold, AppTheme.Ink);
            title.SetBounds(24, 18, 300, 34);
            Controls.Add(title);

            Label note = AppTheme.Label(
                "日志已自动隐藏 API Key。遇到问题时可以把这里的内容发给技术支持。",
                8.3f,
                FontStyle.Regular,
                AppTheme.Muted);
            note.SetBounds(24, 51, 620, 24);
            Controls.Add(note);

            TextBox text = new TextBox();
            text.Multiline = true;
            text.ReadOnly = true;
            text.ScrollBars = ScrollBars.Both;
            text.WordWrap = false;
            text.BackColor = AppTheme.CodeBackground;
            text.ForeColor = AppTheme.CodeText;
            text.BorderStyle = BorderStyle.None;
            text.Font = AppTheme.Mono(8.7f, FontStyle.Regular);
            text.SetBounds(24, 84, 732, 368);
            text.Text = JoinLines(lines);
            Controls.Add(text);

            OutlineButton copy = new OutlineButton();
            copy.Text = "复制日志";
            copy.SetBounds(606, 466, 148, 40);
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(text.Text);
                    copy.Text = "已复制";
                }
                catch
                {
                }
            };
            Controls.Add(copy);

            Label hidden = AppTheme.Label(
                "密钥不会出现在日志中",
                8f,
                FontStyle.Bold,
                AppTheme.Success);
            hidden.SetBounds(24, 476, 300, 22);
            Controls.Add(hidden);
        }

        private static string JoinLines(IList<string> lines)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                builder.AppendLine(lines[i]);
            }
            return builder.ToString();
        }
    }
}

