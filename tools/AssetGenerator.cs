using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

internal static class AssetGenerator
{
    private const int FolderArrowRightGlyph = 0xE65A;
    private static FontFamily _filledFamily;

    private static int Main(string[] args)
    {
        string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
        string fontsDir = Path.Combine(root, "assets", "fonts");
        string outDir = Path.Combine(root, "assets");
        Directory.CreateDirectory(outDir);

        PrivateFontCollection fonts = new PrivateFontCollection();
        fonts.AddFontFile(Path.Combine(fontsDir, "FluentSystemIcons-Filled.ttf"));
        _filledFamily = fonts.Families[0];

        using (Bitmap logo = RenderLogo(256))
        {
            logo.Save(Path.Combine(outDir, "logo.png"), ImageFormat.Png);
            using (Bitmap logo48 = RenderLogo(48))
            {
                logo48.Save(Path.Combine(outDir, "logo-48.png"), ImageFormat.Png);
            }
        }

        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        List<byte[]> images = new List<byte[]>();
        for (int i = 0; i < sizes.Length; i++)
        {
            using (Bitmap bmp = RenderLogo(sizes[i]))
            {
                images.Add(EncodeDib(bmp));
            }
        }
        WriteIcon(Path.Combine(outDir, "app.ico"), sizes, images);
        Console.WriteLine("Generated logo.png, logo-48.png and app.ico");
        return 0;
    }

    private static Bitmap RenderLogo(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            float s = size / 256f;
            float margin = 10f * s;
            RectangleF tile = new RectangleF(margin, margin, size - 2 * margin, size - 2 * margin);
            float radius = 58f * s;
            using (GraphicsPath tilePath = RoundedRect(tile, radius))
            {
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new PointF(tile.Left, tile.Top), new PointF(tile.Right, tile.Bottom),
                    Color.FromArgb(37, 99, 235), Color.FromArgb(6, 182, 212)))
                {
                    ColorBlend blend = new ColorBlend(3);
                    blend.Colors = new Color[] { Color.FromArgb(29, 78, 216), Color.FromArgb(37, 99, 235), Color.FromArgb(14, 165, 233) };
                    blend.Positions = new float[] { 0f, 0.55f, 1f };
                    fill.InterpolationColors = blend;
                    g.FillPath(fill, tilePath);
                }

                // Soft radial glow in the upper-left area, clipped to the rounded tile.
                GraphicsState state = g.Save();
                g.SetClip(tilePath);
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(tile.Left - tile.Width * 0.20f, tile.Top - tile.Height * 0.50f,
                        tile.Width * 1.35f, tile.Height * 1.25f);
                    using (PathGradientBrush glow = new PathGradientBrush(glowPath))
                    {
                        glow.CenterPoint = new PointF(tile.Left + tile.Width * 0.32f, tile.Top + tile.Height * 0.16f);
                        glow.CenterColor = Color.FromArgb(78, 255, 255, 255);
                        glow.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                        g.FillPath(glow, glowPath);
                    }
                }
                g.Restore(state);

                if (size >= 24)
                {
                    using (Pen border = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, 2.2f * s)))
                    {
                        RectangleF inner = RectangleF.Inflate(tile, -1.2f * s, -1.2f * s);
                        using (GraphicsPath innerPath = RoundedRect(inner, radius - 1.2f * s))
                        {
                            g.DrawPath(border, innerPath);
                        }
                    }
                }
            }

            float emSize = 176f * s;
            using (GraphicsPath glyph = new GraphicsPath())
            {
                using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    format.FormatFlags |= StringFormatFlags.NoClip;
                    glyph.AddString(((char)FolderArrowRightGlyph).ToString(), _filledFamily, (int)FontStyle.Regular, emSize,
                        new PointF(0, 0), format);
                }

                RectangleF bounds = glyph.GetBounds();
                float targetHeight = size * 0.56f;
                float scale = targetHeight / bounds.Height;
                if (bounds.Width * scale > size * 0.68f)
                {
                    scale = (size * 0.68f) / bounds.Width;
                }
                float scaledWidth = bounds.Width * scale;
                float scaledHeight = bounds.Height * scale;
                float offsetX = (size - scaledWidth) / 2f - bounds.X * scale;
                float offsetY = (size - scaledHeight) / 2f - bounds.Y * scale;

                using (Matrix matrix = new Matrix())
                {
                    matrix.Translate(offsetX, offsetY);
                    matrix.Scale(scale, scale);
                    glyph.Transform(matrix);
                }

                using (GraphicsPath shadow = (GraphicsPath)glyph.Clone())
                {
                    using (Matrix shadowMatrix = new Matrix())
                    {
                        shadowMatrix.Translate(0, Math.Max(1f, 4.5f * s));
                        shadow.Transform(shadowMatrix);
                    }
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(55, 8, 20, 50)))
                    {
                        g.FillPath(shadowBrush, shadow);
                    }
                }

                using (SolidBrush white = new SolidBrush(Color.White))
                {
                    g.FillPath(white, glyph);
                }
            }
        }
        return bmp;
    }

    private static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        float diameter = radius * 2f;
        if (diameter > rect.Width) diameter = rect.Width;
        if (diameter > rect.Height) diameter = rect.Height;
        RectangleF arc = new RectangleF(rect.Location, new SizeF(diameter, diameter));
        path.AddArc(arc, 180f, 90f);
        arc.X = rect.Right - diameter;
        path.AddArc(arc, 270f, 90f);
        arc.Y = rect.Bottom - diameter;
        path.AddArc(arc, 0f, 90f);
        arc.X = rect.Left;
        path.AddArc(arc, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    private static byte[] EncodeDib(Bitmap source)
    {
        int width = source.Width;
        int height = source.Height;
        int xorStride = width * 4;
        int andStride = ((width + 31) / 32) * 4;
        int xorSize = xorStride * height;
        int andSize = andStride * height;
        int headerSize = 40;

        using (MemoryStream ms = new MemoryStream(headerSize + xorSize + andSize))
        using (BinaryWriter writer = new BinaryWriter(ms))
        {
            writer.Write(headerSize);
            writer.Write(width);
            writer.Write(height * 2);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(0);
            writer.Write(xorSize + andSize);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);

            BitmapData data = source.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[xorStride];
                for (int y = height - 1; y >= 0; y--)
                {
                    IntPtr ptr = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                    Marshal.Copy(ptr, row, 0, xorStride);
                    writer.Write(row);
                }
            }
            finally
            {
                source.UnlockBits(data);
            }

            byte[] zeroMask = new byte[andStride];
            for (int y = 0; y < height; y++) writer.Write(zeroMask);
            writer.Flush();
            return ms.ToArray();
        }
    }

    private static void WriteIcon(string path, int[] sizes, List<byte[]> images)
    {
        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter writer = new BinaryWriter(fs))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }
            for (int i = 0; i < images.Count; i++) writer.Write(images[i]);
        }
    }
}
