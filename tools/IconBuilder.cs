using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconBuilder
{
    static GraphicsPath Box(float x, float y, float w, float h, float r)
    {
        GraphicsPath path = new GraphicsPath();
        path.AddArc(x, y, r, r, 180, 90);
        path.AddArc(x + w - r, y, r, r, 270, 90);
        path.AddArc(x + w - r, y + h - r, r, r, 0, 90);
        path.AddArc(x, y + h - r, r, r, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void Main()
    {
        using (var file = new BinaryWriter(File.Create("src\\LightPaste\\Assets\\App.ico")))
        {
            var sizes = new[]
            {
                16,
                24,
                32,
                48,
                64,
                128,
                256
            };
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            foreach (var s in sizes)
            {
                using (var bmp = new Bitmap(512, 512))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(8, 8);
                    g.FillPath(new LinearGradientBrush(new Point(12, 0), new Point(52, 64), Color.FromArgb(125, 130, 255), Color.FromArgb(64, 72, 214)), Box(1, 1, 62, 62, 32));
                    g.DrawPath(new Pen(Color.FromArgb(172, 255, 255, 255), 4), Box(14, 21, 26, 28, 10));
                    g.FillPath(Brushes.White, Box(24, 13, 27, 29, 11));
                    Pen pen = new Pen(Color.FromArgb(86, 96, 227), 3.4f);
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] { new PointF(32, 33), new PointF(43, 22), new PointF(34, 22) });
                    g.DrawLine(pen, 43, 22, 43, 31);
                    using (var b = new Bitmap(bmp, s, s))
                    using (var stream = new MemoryStream())
                    {
                        b.Save(stream, ImageFormat.Png);
                        var bytes = stream.ToArray();
                        file.Write((byte)s);
                        file.Write((byte)s);
                        file.Write((short)0);
                        file.Write((short)1);
                        file.Write((short)32);
                        file.Write(bytes.Length);
                        file.Write(offset);
                        var save = file.BaseStream.Position;
                        file.BaseStream.Position = offset;
                        file.Write(bytes);
                        offset += bytes.Length;
                        file.BaseStream.Position = save;
                    }
                }
            }
        }
    }
}
