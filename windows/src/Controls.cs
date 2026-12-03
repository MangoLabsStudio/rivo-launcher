using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FastAgent
{
    internal class SurfacePanel : Panel
    {
        public SurfacePanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs eventArgs)
        {
            Color parentColor = Parent == null ? AppTheme.Canvas : Parent.BackColor;
            eventArgs.Graphics.Clear(parentColor);
        }
    }

    internal sealed class CardPanel : SurfacePanel
    {
        public CardPanel()
        {
            Radius = 18;
            FillColor = AppTheme.Surface;
            StrokeColor = AppTheme.Border;
            BackColor = AppTheme.Surface;
            Margin = new Padding(0);
        }

        public int Radius;
        public Color FillColor;
        public Color StrokeColor;

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            Rectangle shadow = new Rectangle(3, 5, Width - 8, Height - 8);
            using (GraphicsPath shadowPath = AppTheme.RoundedRectangle(shadow, Radius))
            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
            {
                eventArgs.Graphics.FillPath(shadowBrush, shadowPath);
            }

            Rectangle bounds = new Rectangle(1, 1, Width - 5, Height - 7);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, Radius))
            using (SolidBrush fill = new SolidBrush(FillColor))
            using (Pen border = new Pen(StrokeColor))
            {
                eventArgs.Graphics.FillPath(fill, path);
                eventArgs.Graphics.DrawPath(border, path);
            }
            base.OnPaint(eventArgs);
        }
    }

    internal sealed class AccentButton : Button
    {
        private bool hovered;
        private bool pressed;

        public AccentButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = AppTheme.Font(14f, FontStyle.Bold);
            ForeColor = AppTheme.PrimaryText;
            BackColor = AppTheme.Primary;
            Height = 50;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnMouseDown(MouseEventArgs eventArgs)
        {
            pressed = true;
            Invalidate();
            base.OnMouseDown(eventArgs);
        }

        protected override void OnMouseUp(MouseEventArgs eventArgs)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(eventArgs);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space ||
                keyData == Keys.Enter ||
                base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs eventArgs)
        {
            if (eventArgs.KeyCode == Keys.Space ||
                eventArgs.KeyCode == Keys.Enter)
            {
                OnClick(EventArgs.Empty);
                eventArgs.Handled = true;
            }
            base.OnKeyDown(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Canvas : Parent.BackColor);

            Color fill = Enabled ? AppTheme.Primary : Color.FromArgb(49, 53, 63);
            if (hovered && Enabled)
            {
                fill = AppTheme.PrimaryHover;
            }
            if (pressed && Enabled)
            {
                fill = AppTheme.PrimaryPressed;
            }

            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 13))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                eventArgs.Graphics.FillPath(brush, path);
            }

            if (Focused && ShowFocusCues)
            {
                Rectangle focus = new Rectangle(5, 5, Width - 10, Height - 10);
                using (GraphicsPath focusPath = AppTheme.RoundedRectangle(focus, 10))
                using (Pen pen = new Pen(Color.FromArgb(150, 18, 20, 26), 1.5f))
                {
                    pen.DashStyle = DashStyle.Dot;
                    eventArgs.Graphics.DrawPath(pen, focusPath);
                }
            }

            TextRenderer.DrawText(
                eventArgs.Graphics,
                Text,
                Font,
                ClientRectangle,
                Enabled ? ForeColor : AppTheme.Muted,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding);
        }
    }

    internal sealed class OutlineButton : Button
    {
        private bool hovered;

        public OutlineButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = AppTheme.Font(12.8f, FontStyle.Bold);
            ForeColor = AppTheme.Ink;
            BackColor = AppTheme.Surface;
            Height = 42;
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            Color fill = hovered && Enabled ? AppTheme.AccentSoft : AppTheme.Surface;
            Color border = (hovered || Focused) && Enabled
                ? AppTheme.Accent
                : AppTheme.Border;
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 11))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border))
            {
                eventArgs.Graphics.FillPath(brush, path);
                eventArgs.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Text,
                Font,
                ClientRectangle,
                Enabled ? ForeColor : AppTheme.Muted,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine |
                TextFormatFlags.NoPadding);
        }
    }

    internal sealed class ToolLogoButton : Control
    {
        private bool hovered;
        private bool pressed;

        public ToolLogoButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Font = AppTheme.Font(11.2f, FontStyle.Bold);
            ForeColor = AppTheme.Ink;
            Cursor = Cursors.Hand;
            Height = 42;
            TabStop = true;
        }

        public ToolGlyphKind Glyph;

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnMouseDown(MouseEventArgs eventArgs)
        {
            pressed = true;
            Invalidate();
            base.OnMouseDown(eventArgs);
        }

        protected override void OnMouseUp(MouseEventArgs eventArgs)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            Color fill = !Enabled
                ? Color.FromArgb(27, 30, 37)
                : pressed
                    ? AppTheme.AccentSoft
                    : (hovered ? Color.FromArgb(31, 35, 44) : AppTheme.Surface);
            Color border = hovered && Enabled ? AppTheme.Accent : AppTheme.Border;
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 8))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border))
            {
                eventArgs.Graphics.FillPath(brush, path);
                eventArgs.Graphics.DrawPath(pen, path);
            }

            Rectangle logoBounds = new Rectangle(9, (Height - 28) / 2, 28, 28);
            Color logoFill = ToolGlyphPalette.Fill(Glyph);
            using (GraphicsPath logoPath = AppTheme.RoundedRectangle(logoBounds, 7))
            using (SolidBrush logoBrush = new SolidBrush(logoFill))
            {
                eventArgs.Graphics.FillPath(logoBrush, logoPath);
            }
            if (!ToolGlyphPalette.DrawLogo(eventArgs.Graphics, Glyph, logoBounds))
            {
                ToolGlyphPalette.DrawMark(eventArgs.Graphics, Glyph, logoBounds);
            }

            TextRenderer.DrawText(
                eventArgs.Graphics,
                Text,
                Font,
                new Rectangle(45, 0, Width - 52, Height),
                Enabled ? ForeColor : AppTheme.Muted,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
        }
    }

    internal sealed class WindowButton : Control
    {
        public bool IsClose;
        private bool hovered;

        public WindowButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Size = new Size(38, 30);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            Color fill = hovered
                ? (IsClose ? Color.FromArgb(180, 35, 24) : Color.FromArgb(36, 39, 48))
                : AppTheme.Canvas;
            using (SolidBrush brush = new SolidBrush(fill))
            {
                eventArgs.Graphics.FillEllipse(brush, 2, 1, Width - 4, Height - 2);
            }

            using (Pen pen = new Pen(hovered && IsClose ? Color.White : AppTheme.Muted, 1.4f))
            {
                int centerX = Width / 2;
                int centerY = Height / 2;
                if (IsClose)
                {
                    eventArgs.Graphics.DrawLine(pen, centerX - 5, centerY - 5, centerX + 5, centerY + 5);
                    eventArgs.Graphics.DrawLine(pen, centerX + 5, centerY - 5, centerX - 5, centerY + 5);
                }
                else
                {
                    eventArgs.Graphics.DrawLine(pen, centerX - 6, centerY + 1, centerX + 6, centerY + 1);
                }
            }
        }
    }

    internal sealed class KeyInput : UserControl
    {
        private readonly TextBox input;
        private readonly Label placeholder;
        private readonly EyeButton eyeButton;
        private bool focused;

        public KeyInput()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 50;
            BackColor = AppTheme.Surface;

            input = new TextBox();
            input.BorderStyle = BorderStyle.None;
            input.Font = AppTheme.Font(13.5f);
            input.ForeColor = AppTheme.Ink;
            input.BackColor = AppTheme.Surface;
            input.PasswordChar = '●';
            input.TextChanged += delegate
            {
                UpdatePlaceholder();
            };
            input.GotFocus += delegate
            {
                focused = true;
                Invalidate();
            };
            input.LostFocus += delegate
            {
                focused = false;
                Invalidate();
            };
            Controls.Add(input);

            placeholder = new Label();
            placeholder.AutoSize = false;
            placeholder.Text = "已有 Key 可以粘贴，登录后不用填";
            placeholder.Font = AppTheme.Font(12.5f);
            placeholder.ForeColor = Color.FromArgb(133, 141, 161);
            placeholder.BackColor = AppTheme.Surface;
            placeholder.Cursor = Cursors.IBeam;
            placeholder.Click += delegate { input.Focus(); };
            Controls.Add(placeholder);

            eyeButton = new EyeButton();
            eyeButton.Click += delegate
            {
                input.PasswordChar = input.PasswordChar == '\0' ? '●' : '\0';
                eyeButton.VisibleKey = input.PasswordChar == '\0';
                input.Focus();
            };
            Controls.Add(eyeButton);

            Resize += delegate { LayoutChildren(); };
            LayoutChildren();
        }

        public string KeyText
        {
            get { return input.Text; }
            set
            {
                input.Text = value ?? String.Empty;
                UpdatePlaceholder();
            }
        }

        public string PlaceholderText
        {
            get { return placeholder.Text; }
            set
            {
                placeholder.Text = value ?? String.Empty;
                UpdatePlaceholder();
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Color border = focused ? AppTheme.Accent : AppTheme.Border;
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 11))
            using (SolidBrush fill = new SolidBrush(AppTheme.Surface))
            using (Pen pen = new Pen(border, focused ? 1.6f : 1f))
            {
                eventArgs.Graphics.FillPath(fill, path);
                eventArgs.Graphics.DrawPath(pen, path);
            }
        }

        private void LayoutChildren()
        {
            input.SetBounds(16, 13, Math.Max(40, Width - 72), 24);
            placeholder.SetBounds(19, 12, Math.Max(40, Width - 76), 26);
            eyeButton.SetBounds(Width - 48, 7, 38, 36);
            placeholder.BringToFront();
        }

        private void UpdatePlaceholder()
        {
            placeholder.Visible = String.IsNullOrEmpty(input.Text);
        }
    }

    internal sealed class PlainInput : UserControl
    {
        private readonly TextBox input;
        private readonly Label placeholder;
        private bool focused;

        public PlainInput()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 50;
            BackColor = AppTheme.Surface;

            input = new TextBox();
            input.BorderStyle = BorderStyle.None;
            input.Font = AppTheme.Font(13.5f);
            input.ForeColor = AppTheme.Ink;
            input.BackColor = AppTheme.Surface;
            input.TextChanged += delegate { UpdatePlaceholder(); };
            input.GotFocus += delegate
            {
                focused = true;
                Invalidate();
            };
            input.LostFocus += delegate
            {
                focused = false;
                Invalidate();
            };
            Controls.Add(input);

            placeholder = new Label();
            placeholder.AutoSize = false;
            placeholder.Font = AppTheme.Font(12.5f);
            placeholder.ForeColor = Color.FromArgb(133, 141, 161);
            placeholder.BackColor = AppTheme.Surface;
            placeholder.Cursor = Cursors.IBeam;
            placeholder.Click += delegate { input.Focus(); };
            Controls.Add(placeholder);

            Resize += delegate { LayoutChildren(); };
            LayoutChildren();
        }

        public string TextValue
        {
            get { return input.Text; }
            set
            {
                input.Text = value ?? String.Empty;
                UpdatePlaceholder();
            }
        }

        public string PlaceholderText
        {
            get { return placeholder.Text; }
            set
            {
                placeholder.Text = value ?? String.Empty;
                UpdatePlaceholder();
            }
        }

        public void FocusInput()
        {
            input.Focus();
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Color border = focused ? AppTheme.Accent : AppTheme.Border;
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 11))
            using (SolidBrush fill = new SolidBrush(AppTheme.Surface))
            using (Pen pen = new Pen(border, focused ? 1.6f : 1f))
            {
                eventArgs.Graphics.FillPath(fill, path);
                eventArgs.Graphics.DrawPath(pen, path);
            }
        }

        private void LayoutChildren()
        {
            input.SetBounds(16, 14, Math.Max(40, Width - 32), 24);
            placeholder.SetBounds(19, 13, Math.Max(40, Width - 38), 26);
            placeholder.BringToFront();
        }

        private void UpdatePlaceholder()
        {
            placeholder.Visible = String.IsNullOrEmpty(input.Text);
        }
    }

    internal sealed class EyeButton : Control
    {
        public bool VisibleKey;
        private bool hovered;

        public EyeButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(AppTheme.Surface);
            if (hovered)
            {
                using (SolidBrush hover = new SolidBrush(AppTheme.AccentSoft))
                {
                    eventArgs.Graphics.FillEllipse(hover, 3, 3, Width - 6, Height - 6);
                }
            }

            Color color = hovered ? AppTheme.AccentDark : AppTheme.Muted;
            using (Pen pen = new Pen(color, 1.45f))
            {
                int x = 9;
                int y = Height / 2;
                eventArgs.Graphics.DrawArc(pen, x, y - 6, Width - 18, 12, 200, 140);
                eventArgs.Graphics.DrawArc(pen, x, y - 6, Width - 18, 12, 20, 140);
                eventArgs.Graphics.DrawEllipse(pen, Width / 2 - 3, y - 3, 6, 6);
                if (VisibleKey)
                {
                    eventArgs.Graphics.DrawLine(pen, 10, Height - 8, Width - 10, 8);
                }
            }
        }
    }

    internal sealed class OptionCard : Control
    {
        private bool hovered;
        private float textScale = 1f;
        private Font titleFont;
        private Font descriptionFont;

        public OptionCard()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 86;
            Cursor = Cursors.Hand;
            TabStop = true;
            Title = "";
            Description = "";
            titleFont = AppTheme.OptionTitleFont;
            descriptionFont = AppTheme.OptionDescriptionFont;
            Checked = true;
        }

        public string Title;
        public string Description;
        public ToolGlyphKind Glyph;
        public Color DescriptionColor = AppTheme.Muted;
        public float TextScale
        {
            get { return textScale; }
            set
            {
                float next = Math.Max(1f, Math.Min(2f, value));
                if (Math.Abs(next - textScale) < 0.01f)
                {
                    return;
                }
                textScale = next;
                if (textScale <= 1.01f)
                {
                    titleFont = AppTheme.OptionTitleFont;
                    descriptionFont = AppTheme.OptionDescriptionFont;
                }
                else
                {
                    titleFont = AppTheme.Font(10f * textScale, FontStyle.Bold);
                    descriptionFont = AppTheme.Font(8.6f * textScale, FontStyle.Regular);
                }
                Invalidate();
            }
        }
        private bool isChecked;
        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value)
                {
                    return;
                }
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null)
                {
                    CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public event EventHandler CheckedChanged;

        protected override void OnClick(EventArgs eventArgs)
        {
            Checked = !Checked;
            Focus();
            base.OnClick(eventArgs);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs eventArgs)
        {
            if (eventArgs.KeyCode == Keys.Space || eventArgs.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                eventArgs.Handled = true;
            }
            base.OnKeyDown(eventArgs);
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(eventArgs);
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            Color fill = Checked
                ? AppTheme.AccentSoft
                : (hovered ? Color.FromArgb(30, 33, 41) : AppTheme.Surface);
            Color border = Checked ? AppTheme.Accent : AppTheme.Border;
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 13))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, Checked ? 1.5f : 1f))
            {
                eventArgs.Graphics.FillPath(brush, path);
                eventArgs.Graphics.DrawPath(pen, path);
            }

            Rectangle glyphBounds = new Rectangle(18, (Height - 48) / 2, 48, 48);
            Color glyphFirst = ToolGlyphPalette.Fill(Glyph);
            Color glyphSecond = ToolGlyphPalette.FillDark(Glyph);
            using (GraphicsPath glyphPath = AppTheme.RoundedRectangle(glyphBounds, 9))
            using (LinearGradientBrush glyphBrush = new LinearGradientBrush(
                glyphBounds,
                glyphFirst,
                glyphSecond,
                LinearGradientMode.ForwardDiagonal))
            {
                eventArgs.Graphics.FillPath(glyphBrush, glyphPath);
            }
            DrawOptionGlyph(eventArgs.Graphics, glyphBounds);

            Rectangle circle = new Rectangle(Width - 34, Height / 2 - 10, 20, 20);
            if (Checked)
            {
                using (SolidBrush accent = new SolidBrush(AppTheme.Accent))
                {
                    eventArgs.Graphics.FillEllipse(accent, circle);
                }
                using (Pen check = new Pen(Color.White, 2f))
                {
                    check.StartCap = LineCap.Round;
                    check.EndCap = LineCap.Round;
                    eventArgs.Graphics.DrawLines(
                        check,
                        new[]
                        {
                            new Point(circle.Left + 5, circle.Top + 10),
                            new Point(circle.Left + 8, circle.Top + 13),
                            new Point(circle.Left + 15, circle.Top + 6)
                        });
                }
            }
            else
            {
                using (Pen outline = new Pen(Color.FromArgb(93, 99, 116), 1.4f))
                {
                    eventArgs.Graphics.DrawEllipse(outline, circle);
                }
            }

            Rectangle titleBounds = new Rectangle(82, 9, Width - 132, 32);
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Title,
                titleFont,
                titleBounds,
                AppTheme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Rectangle descriptionBounds = new Rectangle(82, 45, Width - 130, 32);
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Description,
                descriptionFont,
                descriptionBounds,
                DescriptionColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (titleFont != AppTheme.OptionTitleFont)
                {
                    titleFont.Dispose();
                }
                if (descriptionFont != AppTheme.OptionDescriptionFont)
                {
                    descriptionFont.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        private void DrawOptionGlyph(Graphics graphics, Rectangle bounds)
        {
            if (ToolGlyphPalette.DrawLogo(graphics, Glyph, bounds))
            {
                return;
            }
            if (ToolGlyphPalette.DrawMark(graphics, Glyph, bounds))
            {
                return;
            }

            if (Glyph == ToolGlyphKind.ChatGpt)
            {
                using (Pen pen = new Pen(Color.FromArgb(12, 13, 18), 2f))
                {
                    graphics.DrawEllipse(
                        pen,
                        bounds.Left + 11,
                        bounds.Top + 11,
                        bounds.Width - 22,
                        bounds.Height - 22);
                }
                return;
            }

            using (Pen pen = new Pen(Color.White, 1.7f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float centerX = bounds.Left + bounds.Width / 2f;
                float centerY = bounds.Top + bounds.Height / 2f;
                for (int i = 0; i < 8; i++)
                {
                    double angle = Math.PI * 2 * i / 8;
                    graphics.DrawLine(
                        pen,
                        centerX + (float)Math.Cos(angle) * 3,
                        centerY + (float)Math.Sin(angle) * 3,
                        centerX + (float)Math.Cos(angle) * 9,
                        centerY + (float)Math.Sin(angle) * 9);
                }
            }
        }
    }

    internal sealed class BrandMark : Control
    {
        public BrandMark()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            Size = new Size(48, 48);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            Rectangle shadowBounds = new Rectangle(3, 4, Width - 7, Height - 7);
            using (GraphicsPath shadowPath = AppTheme.RoundedRectangle(shadowBounds, 13))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(45, 4, 18, 13)))
            {
                eventArgs.Graphics.FillPath(shadow, shadowPath);
            }

            Rectangle bounds = new Rectangle(1, 1, Width - 4, Height - 5);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 13))
            using (SolidBrush brush = new SolidBrush(Color.White))
            using (Pen border = new Pen(Color.FromArgb(70, 255, 255, 255)))
            {
                eventArgs.Graphics.FillPath(brush, path);
                eventArgs.Graphics.DrawPath(border, path);
            }

            Bitmap logo = EmbeddedAssets.ErisedaiMark;
            if (logo != null)
            {
                Rectangle imageBounds = new Rectangle(4, 4, Width - 10, Height - 11);
                using (GraphicsPath clip = AppTheme.RoundedRectangle(imageBounds, 10))
                {
                    GraphicsState state = eventArgs.Graphics.Save();
                    eventArgs.Graphics.SetClip(clip);
                    eventArgs.Graphics.DrawImage(
                        logo,
                        imageBounds,
                        new Rectangle(0, 0, logo.Width, logo.Height),
                        GraphicsUnit.Pixel);
                    eventArgs.Graphics.Restore(state);
                }
            }
        }
    }

    internal enum ToolGlyphKind
    {
        ChatGpt,
        ClaudeCode,
        OpenCode,
        T3
    }

    internal static class ToolGlyphPalette
    {
        public static Color Fill(ToolGlyphKind glyph)
        {
            if (glyph == ToolGlyphKind.ChatGpt)
            {
                return Color.FromArgb(247, 249, 252);
            }
            if (glyph == ToolGlyphKind.OpenCode)
            {
                return Color.FromArgb(18, 24, 38);
            }
            if (glyph == ToolGlyphKind.T3)
            {
                return Color.FromArgb(26, 29, 39);
            }
            return Color.FromArgb(55, 38, 32);
        }

        public static Color FillDark(ToolGlyphKind glyph)
        {
            if (glyph == ToolGlyphKind.ChatGpt)
            {
                return Color.FromArgb(218, 225, 234);
            }
            if (glyph == ToolGlyphKind.OpenCode)
            {
                return Color.FromArgb(10, 14, 24);
            }
            if (glyph == ToolGlyphKind.T3)
            {
                return Color.FromArgb(16, 18, 26);
            }
            return Color.FromArgb(31, 24, 21);
        }

        public static bool DrawLogo(Graphics graphics, ToolGlyphKind glyph, Rectangle bounds)
        {
            Bitmap logo = null;
            int inset = 8;
            if (glyph == ToolGlyphKind.ChatGpt)
            {
                logo = EmbeddedAssets.ChatGptLogo;
                inset = Math.Max(5, bounds.Width / 6);
            }
            else if (glyph == ToolGlyphKind.ClaudeCode)
            {
                logo = EmbeddedAssets.ClaudeLogo;
                inset = Math.Max(6, bounds.Width / 6);
            }
            if (logo == null)
            {
                return false;
            }
            graphics.DrawImage(
                logo,
                new Rectangle(
                    bounds.Left + inset,
                    bounds.Top + inset,
                    bounds.Width - inset * 2,
                    bounds.Height - inset * 2),
                new Rectangle(0, 0, logo.Width, logo.Height),
                GraphicsUnit.Pixel);
            return true;
        }

        public static bool DrawMark(Graphics graphics, ToolGlyphKind glyph, Rectangle bounds)
        {
            if (glyph != ToolGlyphKind.OpenCode && glyph != ToolGlyphKind.T3)
            {
                return false;
            }
            string mark = glyph == ToolGlyphKind.OpenCode ? "OC" : "T3";
            using (Font font = new Font(
                "Segoe UI",
                Math.Max(8f, bounds.Width * 0.28f),
                FontStyle.Bold,
                GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                TextRenderer.DrawText(
                    graphics,
                    mark,
                    font,
                    bounds,
                    Color.White,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);
            }
            return true;
        }
    }

    internal sealed class ToolGlyph : Control
    {
        public ToolGlyphKind Glyph;

        public ToolGlyph()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Size = new Size(36, 36);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Rectangle bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            Color first = ToolGlyphPalette.Fill(Glyph);
            Color second = ToolGlyphPalette.FillDark(Glyph);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, Math.Max(8, Width / 4)))
            using (LinearGradientBrush brush = new LinearGradientBrush(
                bounds,
                first,
                second,
                LinearGradientMode.ForwardDiagonal))
            {
                eventArgs.Graphics.FillPath(brush, path);
            }

            if (ToolGlyphPalette.DrawLogo(eventArgs.Graphics, Glyph, bounds))
            {
                return;
            }

            if (ToolGlyphPalette.DrawMark(eventArgs.Graphics, Glyph, bounds))
            {
                return;
            }

            using (Pen pen = new Pen(Color.White, Math.Max(1.6f, Width * 0.055f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float centerX = Width / 2f;
                float centerY = Height / 2f;
                float outer = Width * 0.25f;
                float inner = Width * 0.08f;
                for (int i = 0; i < 8; i++)
                {
                    double angle = Math.PI * 2 * i / 8;
                    eventArgs.Graphics.DrawLine(
                        pen,
                        centerX + (float)Math.Cos(angle) * inner,
                        centerY + (float)Math.Sin(angle) * inner,
                        centerX + (float)Math.Cos(angle) * outer,
                        centerY + (float)Math.Sin(angle) * outer);
                }
            }
        }
    }

    internal sealed class StepRail : Control
    {
        private int currentStep;

        public StepRail()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        public int CurrentStep
        {
            get { return currentStep; }
            set
            {
                currentStep = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            string[] titles = { "选择软件", "安装或更新", "重新配置" };
            string[] subtitles = { "两种操作彼此独立", "不需要 API Key", "随时可单独执行" };
            int top = 16;
            int gap = 124;

            for (int i = 0; i < titles.Length; i++)
            {
                int centerY = top + i * gap + 22;
                if (i < titles.Length - 1)
                {
                    Color lineColor = i < currentStep
                        ? Color.FromArgb(78, 97, 119)
                        : Color.FromArgb(42, 46, 56);
                    using (Pen line = new Pen(lineColor, 1.5f))
                    {
                        eventArgs.Graphics.DrawLine(line, 38, centerY + 24, 38, centerY + gap - 24);
                    }
                }

                Color circleFill;
                Color circleText;
                if (i < currentStep)
                {
                    circleFill = Color.FromArgb(77, 104, 126);
                    circleText = Color.White;
                }
                else if (i == currentStep)
                {
                    circleFill = AppTheme.Accent;
                    circleText = Color.White;
                }
                else
                {
                    circleFill = Color.FromArgb(31, 35, 44);
                    circleText = AppTheme.SidebarMuted;
                }

                using (SolidBrush circle = new SolidBrush(circleFill))
                {
                    eventArgs.Graphics.FillEllipse(circle, 16, centerY, 44, 44);
                }
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    (i + 1).ToString(),
                    AppTheme.MediumBoldFont,
                    new Rectangle(16, centerY, 44, 44),
                    circleText,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);

                Color titleColor = i <= currentStep ? AppTheme.Ink : AppTheme.SidebarMuted;
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    titles[i],
                    AppTheme.MediumBoldFont,
                    new Rectangle(78, centerY - 6, Width - 90, 34),
                    titleColor,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    subtitles[i],
                    AppTheme.SmallFont,
                    new Rectangle(78, centerY + 30, Width - 90, 30),
                    AppTheme.SidebarMuted,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);
            }
        }
    }

    internal sealed class ProgressTaskRow : Control
    {
        private StepState state;
        private int spin;

        public ProgressTaskRow()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 66;
            State = StepState.Pending;
            Title = "";
            Detail = "";
        }

        public string Title;
        public string Detail;
        public StepState State
        {
            get { return state; }
            set
            {
                state = value;
                Invalidate();
            }
        }

        public void Tick()
        {
            if (state == StepState.Running)
            {
                spin = (spin + 30) % 360;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            int centerY = Height / 2;

            if (state == StepState.Completed)
            {
                using (SolidBrush brush = new SolidBrush(AppTheme.Success))
                {
                    eventArgs.Graphics.FillEllipse(brush, 4, centerY - 15, 30, 30);
                }
                using (Pen check = new Pen(Color.White, 2f))
                {
                    check.StartCap = LineCap.Round;
                    check.EndCap = LineCap.Round;
                    eventArgs.Graphics.DrawLines(
                        check,
                        new[]
                        {
                            new Point(12, centerY),
                            new Point(17, centerY + 6),
                            new Point(27, centerY - 7)
                        });
                }
            }
            else if (state == StepState.Running)
            {
                using (SolidBrush brush = new SolidBrush(AppTheme.AccentSoft))
                {
                    eventArgs.Graphics.FillEllipse(brush, 4, centerY - 15, 30, 30);
                }
                using (Pen arc = new Pen(AppTheme.Accent, 2.4f))
                {
                    arc.StartCap = LineCap.Round;
                    eventArgs.Graphics.DrawArc(arc, 9, centerY - 10, 20, 20, spin, 250);
                }
            }
            else if (state == StepState.Warning)
            {
                using (SolidBrush brush = new SolidBrush(AppTheme.WarningSoft))
                {
                    eventArgs.Graphics.FillEllipse(brush, 4, centerY - 15, 30, 30);
                }
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    "!",
                    AppTheme.LargeBoldFont,
                    new Rectangle(4, centerY - 15, 30, 30),
                    AppTheme.Warning,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);
            }
            else if (state == StepState.Failed)
            {
                using (SolidBrush brush = new SolidBrush(AppTheme.ErrorSoft))
                {
                    eventArgs.Graphics.FillEllipse(brush, 4, centerY - 15, 30, 30);
                }
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    "!",
                    AppTheme.LargeBoldFont,
                    new Rectangle(4, centerY - 15, 30, 30),
                    AppTheme.Error,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding);
            }
            else
            {
                using (Pen outline = new Pen(Color.FromArgb(93, 99, 116), 1.4f))
                {
                    eventArgs.Graphics.DrawEllipse(outline, 6, centerY - 13, 26, 26);
                }
                if (state == StepState.Skipped)
                {
                    using (Pen dash = new Pen(AppTheme.Muted, 1.6f))
                    {
                        eventArgs.Graphics.DrawLine(dash, 13, centerY, 25, centerY);
                    }
                }
            }

            Color titleColor = state == StepState.Failed ? AppTheme.Error : AppTheme.Ink;
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Title,
                AppTheme.MediumBoldFont,
                new Rectangle(50, 10, Width - 60, 28),
                titleColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding);
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Detail,
                AppTheme.SmallBoldFont,
                new Rectangle(50, 38, Width - 60, 22),
                state == StepState.Failed ? AppTheme.Error : AppTheme.Muted,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
        }
    }

    internal sealed class ProgressBarThin : Control
    {
        private int value;

        public ProgressBarThin()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 8;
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
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            Rectangle track = new Rectangle(0, 1, Width, 6);
            using (GraphicsPath trackPath = AppTheme.RoundedRectangle(track, 3))
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(42, 46, 56)))
            {
                eventArgs.Graphics.FillPath(trackBrush, trackPath);
            }
            int fillWidth = (int)Math.Round(Width * (value / 100.0));
            if (fillWidth <= 0)
            {
                return;
            }
            Rectangle fill = new Rectangle(0, 1, fillWidth, 6);
            using (GraphicsPath fillPath = AppTheme.RoundedRectangle(fill, 3))
            using (LinearGradientBrush brush = new LinearGradientBrush(
                fill,
                AppTheme.Accent,
                AppTheme.Accent,
                LinearGradientMode.Horizontal))
            {
                eventArgs.Graphics.FillPath(brush, fillPath);
            }
        }
    }

    internal sealed class SuccessMark : Control
    {
        public SuccessMark()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Size = new Size(86, 86);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Surface : Parent.BackColor);
            using (SolidBrush soft = new SolidBrush(AppTheme.SuccessSoft))
            {
                eventArgs.Graphics.FillEllipse(soft, 0, 0, Width - 1, Height - 1);
            }
            using (SolidBrush green = new SolidBrush(AppTheme.Success))
            {
                eventArgs.Graphics.FillEllipse(green, 14, 14, Width - 29, Height - 29);
            }
            using (Pen check = new Pen(Color.White, 4f))
            {
                check.StartCap = LineCap.Round;
                check.EndCap = LineCap.Round;
                eventArgs.Graphics.DrawLines(
                    check,
                    new[]
                    {
                        new Point(29, 43),
                        new Point(39, 53),
                        new Point(58, 32)
                    });
            }
        }
    }

    internal sealed class TipBanner : Control
    {
        public TipBanner()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            Height = 46;
            Text = "";
        }

        public Color FillColor = AppTheme.WarningSoft;
        public Color TextColor = AppTheme.Warning;

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            AppTheme.Prepare(eventArgs.Graphics);
            eventArgs.Graphics.Clear(Parent == null ? AppTheme.Canvas : Parent.BackColor);
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = AppTheme.RoundedRectangle(bounds, 10))
            using (SolidBrush fill = new SolidBrush(FillColor))
            {
                eventArgs.Graphics.FillPath(fill, path);
            }
            using (SolidBrush dot = new SolidBrush(TextColor))
            {
                eventArgs.Graphics.FillEllipse(dot, 15, Height / 2 - 4, 8, 8);
            }
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Text,
                AppTheme.CaptionFont,
                new Rectangle(32, 0, Width - 44, Height),
                TextColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
        }
    }
}
