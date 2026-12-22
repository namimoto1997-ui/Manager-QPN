using System;
using System.Drawing;
using System.Windows.Forms;

namespace DoiSach.AddIn
{
    /// <summary>Size a dialog to the screen it opens on, scaled for Windows display zoom (DPI).</summary>
    static class FormFit
    {
        public static void Apply(Form f, double wFrac, double hFrac, int minW, int minH)
        {
            f.FormBorderStyle = FormBorderStyle.Sizable;
            f.MaximizeBox = true;
            f.Load += (s, e) =>
            {
                try
                {
                    float dpi;
                    using (var g = f.CreateGraphics()) dpi = g.DpiX / 96f;
                    var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                    int w = (int)Math.Min(wa.Width, Math.Max(minW * dpi, wa.Width * wFrac));
                    int h = (int)Math.Min(wa.Height, Math.Max(minH * dpi, wa.Height * hFrac));
                    f.MinimumSize = new Size((int)Math.Min(wa.Width, 640 * dpi), (int)Math.Min(wa.Height, 480 * dpi));
                    f.Size = new Size(w, h);
                    f.Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2);
                }
                catch { }
            };
        }
    }
}
