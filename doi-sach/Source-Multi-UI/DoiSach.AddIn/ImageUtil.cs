using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DoiSach.AddIn
{
    static class ImageUtil
    {
        /// <summary>Any picture PowerPoint stores (png/jpg/emf/wmf/gif/bmp…) → PNG with the longest side ≤ 1568 px. Null when it can't be read.</summary>
        public static byte[] ToPngMax(byte[] data)
        {
            try
            {
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms))
                {
                    double k = Math.Min(1.0, 1568.0 / Math.Max(img.Width, img.Height));
                    int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
                    using (var bmp = new Bitmap(w, h))
                    {
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, 0, 0, w, h);
                        }
                        using (var o = new MemoryStream()) { bmp.Save(o, ImageFormat.Png); return o.ToArray(); }
                    }
                }
            }
            catch { return null; }
        }
    }
}
