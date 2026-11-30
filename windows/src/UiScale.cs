using System;
using System.Drawing;
using System.Windows.Forms;

namespace FastAgent
{
    internal static class UiScale
    {
        public static void Apply(Form form, int designWidth, int designHeight)
        {
            float scale = AppTheme.DisplayScaleFactor;
            if (form == null || scale <= 1.001f)
            {
                return;
            }

            form.ClientSize = new Size(
                (int)Math.Round(designWidth * scale),
                (int)Math.Round(designHeight * scale));
            ScaleChildBounds(form, scale);
        }

        private static void ScaleChildBounds(Control parent, float scale)
        {
            foreach (Control child in parent.Controls)
            {
                Rectangle bounds = child.Bounds;
                child.SetBounds(
                    (int)Math.Round(bounds.X * scale),
                    (int)Math.Round(bounds.Y * scale),
                    Math.Max(1, (int)Math.Round(bounds.Width * scale)),
                    Math.Max(1, (int)Math.Round(bounds.Height * scale)));
                ScaleChildBounds(child, scale);
            }
        }
    }
}
