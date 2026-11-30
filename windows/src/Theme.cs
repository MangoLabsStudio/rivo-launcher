using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastAgent
{
    internal static class AppTheme
    {
        public static readonly Color Canvas = Color.FromArgb(16, 17, 20);
        public static readonly Color Surface = Color.FromArgb(24, 26, 32);
        public static readonly Color Sidebar = Color.FromArgb(8, 9, 14);
        public static readonly Color SidebarMuted = Color.FromArgb(133, 141, 161);
        public static readonly Color Ink = Color.FromArgb(247, 247, 244);
        public static readonly Color Muted = Color.FromArgb(197, 202, 216);
        public static readonly Color Border = Color.FromArgb(42, 46, 56);
        public static readonly Color Accent = Color.FromArgb(142, 166, 185);
        public static readonly Color AccentDark = Color.FromArgb(185, 202, 214);
        public static readonly Color AccentSoft = Color.FromArgb(35, 42, 52);
        public static readonly Color Success = Color.FromArgb(155, 199, 189);
        public static readonly Color SuccessSoft = Color.FromArgb(23, 48, 44);
        public static readonly Color Warning = Color.FromArgb(241, 207, 120);
        public static readonly Color WarningSoft = Color.FromArgb(48, 40, 22);
        public static readonly Color Error = Color.FromArgb(253, 162, 155);
        public static readonly Color ErrorSoft = Color.FromArgb(57, 27, 27);
        public static readonly Color CodeBackground = Color.FromArgb(12, 13, 18);
        public static readonly Color CodeText = Color.FromArgb(229, 231, 235);
        public static readonly Color Primary = Color.FromArgb(232, 235, 239);
        public static readonly Color PrimaryHover = Color.FromArgb(255, 255, 255);
        public static readonly Color PrimaryPressed = Color.FromArgb(210, 215, 222);
        public static readonly Color PrimaryText = Color.FromArgb(18, 20, 26);

        public const string UiFont = "Microsoft YaHei UI";
        public const string MonoFont = "Cascadia Mono";
        public static readonly float DisplayScaleFactor = ResolveDisplayScale();
        public static readonly Font CaptionFont = Font(10.5f, FontStyle.Bold);
        public static readonly Font SmallFont = Font(11f, FontStyle.Regular);
        public static readonly Font SmallBoldFont = Font(11f, FontStyle.Bold);
        public static readonly Font MediumFont = Font(13f, FontStyle.Regular);
        public static readonly Font MediumBoldFont = Font(13f, FontStyle.Bold);
        public static readonly Font OptionTitleFont = Font(14f, FontStyle.Bold);
        public static readonly Font OptionDescriptionFont = Font(11.8f, FontStyle.Regular);
        public static readonly Font LargeBoldFont = Font(15f, FontStyle.Bold);

        public static Font Font(float size, FontStyle style)
        {
            float pixels = size * 96f / 72f * DisplayScaleFactor;
            try
            {
                return new Font(UiFont, pixels, style, GraphicsUnit.Pixel);
            }
            catch
            {
                return new Font("Segoe UI", pixels, style, GraphicsUnit.Pixel);
            }
        }

        public static Font Font(float size)
        {
            return Font(size, FontStyle.Regular);
        }

        public static Font Mono(float size, FontStyle style)
        {
            return new Font(
                MonoFont,
                size * 96f / 72f * DisplayScaleFactor,
                style,
                GraphicsUnit.Pixel);
        }

        public static void Prepare(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(1, radius * 2);
            Rectangle arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawText(
            Graphics graphics,
            string text,
            Font font,
            Color color,
            Rectangle bounds,
            TextFormatFlags flags)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, flags);
        }

        public static void DrawSidebarBackdrop(Graphics graphics, Rectangle bounds)
        {
            graphics.Clear(Sidebar);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }
            using (LinearGradientBrush gradient = new LinearGradientBrush(
                bounds,
                Color.FromArgb(17, 19, 25),
                Color.FromArgb(7, 8, 13),
                LinearGradientMode.Vertical))
            {
                graphics.FillRectangle(gradient, bounds);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(26, 142, 166, 185)))
            {
                graphics.FillEllipse(
                    glow,
                    bounds.Width - 120,
                    -95,
                    210,
                    210);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(16, 88, 140, 134)))
            {
                graphics.FillEllipse(
                    glow,
                    -120,
                    bounds.Height - 180,
                    260,
                    260);
            }
        }

        public static void DrawCanvasBackdrop(Graphics graphics, Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }
            using (LinearGradientBrush gradient = new LinearGradientBrush(
                bounds,
                Color.FromArgb(18, 20, 26),
                Color.FromArgb(11, 12, 17),
                LinearGradientMode.Vertical))
            {
                graphics.FillRectangle(gradient, bounds);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(16, 142, 166, 185)))
            {
                graphics.FillEllipse(
                    glow,
                    bounds.Width - 330,
                    -170,
                    470,
                    470);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(10, 88, 140, 134)))
            {
                graphics.FillEllipse(
                    glow,
                    -190,
                    bounds.Height - 260,
                    410,
                    410);
            }
        }

        public static Label Label(string text, float size, FontStyle style, Color color)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.Text = text;
            label.Font = Font(size, style);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            return label;
        }

        public static Color Mix(Color first, Color second, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)(first.R + (second.R - first.R) * amount),
                (int)(first.G + (second.G - first.G) * amount),
                (int)(first.B + (second.B - first.B) * amount));
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private static float ResolveDisplayScale()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                float dpiScale = Math.Max(1f, dpi / 96f);
                return Math.Min(1.45f, 1f + (dpiScale - 1f) * 0.6f);
            }
            catch
            {
                return 1f;
            }
        }
    }
}

