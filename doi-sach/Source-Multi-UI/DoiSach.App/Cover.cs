using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DoiSach.App
{
    internal sealed class Cover : Panel
    {
        bool highlighted;

        public Cover()
        {
            DoubleBuffered = ResizeRedraw = true;
            BackColor = Theme.Surface;
        }

        public void Highlight(bool value)
        {
            highlighted = value;
            BackColor = value ? Theme.Tint : Theme.Surface;
            Invalidate();
        }

        static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = r*2;
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);
            path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }

        static void DrawLogoMark(Graphics g, float size)
        {
            float s = size / 36f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(s, s);
            using (var fill = new LinearGradientBrush(new Rectangle(0, 0, 36, 36), Theme.Periwinkle, Theme.Accent, 45f))
            using (var tile = Round(0, 0, 35, 35, 9))
            using (var backLayer = Round(7, 7, 19, 13, 2.5f))
            using (var midLayer = Round(10, 10.5f, 19, 13, 2.5f))
            using (var frontCard = Round(7, 14, 21, 14, 3))
            using (var b1 = new SolidBrush(Color.FromArgb(85, Color.White)))
            using (var b2 = new SolidBrush(Color.FromArgb(150, Color.White)))
            using (var dot = new SolidBrush(Theme.VioletLight))
            using (var check = new Pen(Theme.Accent, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.FillPath(fill, tile);
                g.FillPath(b1, backLayer);
                g.FillPath(b2, midLayer);
                g.FillPath(Brushes.White, frontCard);
                g.DrawLines(check, new[] { new PointF(12, 21), new PointF(15.5f, 24.5f), new PointF(23, 17.5f) });
                g.FillEllipse(dot, 25, 6, 6, 6);
            }
            g.ResetTransform();
        }

        public static Bitmap Logo()
        {
            var logo = new Bitmap(42, 36);
            using (var g = Graphics.FromImage(logo)) DrawLogoMark(g, 36f);
            return logo;
        }

        public static Icon AppIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            using (var png = new MemoryStream())
            using (var ico = new MemoryStream())
            using (var bw = new BinaryWriter(ico))
            {
                DrawLogoMark(g, 32f);
                bmp.Save(png, ImageFormat.Png);
                byte[] bytes = png.ToArray();
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write((byte)32);
                bw.Write((byte)32);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(bytes.Length);
                bw.Write(22);
                bw.Write(bytes);
                bw.Flush();
                ico.Position = 0;
                return new Icon(ico);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 50 || Height < 50) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = Round(1,1,Width-3,Height-3,17))
            using (var pen = new Pen(highlighted ? Theme.Accent : Theme.Border, highlighted ? 3f : 1.5f))
            using (var bg = new SolidBrush(BackColor))
            {
                g.Clear(Theme.Paper);
                g.FillPath(bg,edge);
                pen.DashPattern = new float[]{5,4};
                g.DrawPath(pen,edge);
            }
            g.TranslateTransform(Width/2,Height/2-84);
            using(var tint = new SolidBrush(Theme.Tint))
            using(var blue = new SolidBrush(Theme.Accent))
            using(var periwinkle = new SolidBrush(Theme.Periwinkle))
            using(var violet = new SolidBrush(Theme.Violet))
            using(var violetLight = new SolidBrush(Theme.VioletLight))
            using(var edge = new Pen(Theme.Accent,2))
            using(var slide = Round(-73,-45,146,94,10))
            using(var tag = Round(-94,-12,49,49,9))
            using(var font = new Font("Segoe UI",31,FontStyle.Bold,GraphicsUnit.Pixel))
            {
                g.FillEllipse(tint,-126,-70,252,140);
                var state = g.Save();
                g.RotateTransform(-10);
                g.TranslateTransform(-10,-7);
                g.FillPath(periwinkle,slide);
                g.Restore(state);
                g.FillPath(Brushes.White,slide);
                g.DrawPath(edge,slide);
                g.FillPie(blue,-37,-20,45,45,0,270);
                g.FillPie(violetLight,-33,-24,45,45,270,90);
                g.FillRectangle(blue,24,-16,34,6);
                for(int i=0;i<3;i++) g.FillRectangle(periwinkle,24,-2+i*10,34-i*5,4);
                g.FillPath(violet,tag);
                g.DrawString("P",font,Brushes.White,-83,-10);
                foreach(var p in new[]{ new Point(94,-38), new Point(-116,-23),new Point(106,20) })
                {
                    int r=p.X==94?12:7;
                    g.FillPolygon(p.Y>0?violetLight:blue,new[]{new Point(p.X,p.Y-r),new Point(p.X+3,p.Y-3),
                        new Point(p.X+r,p.Y),new Point(p.X+3,p.Y+3),new Point(p.X,p.Y+r),new Point(p.X-3,p.Y+3),
                        new Point(p.X-r,p.Y),new Point(p.X-3,p.Y-3)});
                }
            }
        }
    }
}
