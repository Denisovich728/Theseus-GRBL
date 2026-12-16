// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace System.Drawing
{
    public enum RotateFlipType
    {
        RotateNoneFlipNone = 0,
        Rotate90FlipNone = 1,
        Rotate180FlipNone = 2,
        Rotate270FlipNone = 3,
        RotateNoneFlipX = 4,
        Rotate90FlipX = 5,
        Rotate180FlipX = 6,
        Rotate270FlipX = 7,
        RotateNoneFlipY = Rotate180FlipX,
        Rotate90FlipY = Rotate270FlipX,
        Rotate180FlipY = RotateNoneFlipX,
        Rotate270FlipY = Rotate90FlipX,
        RotateNoneFlipXY = Rotate180FlipNone,
        Rotate90FlipXY = Rotate270FlipNone,
        Rotate180FlipXY = RotateNoneFlipNone,
        Rotate270FlipXY = Rotate90FlipNone
    }

    public enum GraphicsUnit
    {
        World = 0,
        Display = 1,
        Pixel = 2,
        Point = 3,
        Inch = 4,
        Document = 5,
        Millimeter = 6
    }

    [Flags]
    public enum FontStyle
    {
        Regular = 0,
        Bold = 1,
        Italic = 2,
        Underline = 4,
        Strikeout = 8
    }

    public enum StringAlignment
    {
        Near = 0,
        Center = 1,
        Far = 2
    }

    public class StringFormat : IDisposable
    {
        public StringAlignment Alignment { get; set; }
        public StringAlignment LineAlignment { get; set; }
        public void Dispose() { }
    }

    public class FontFamily : IDisposable
    {
        public string Name { get; }
        public FontFamily(string name) => Name = name;
        public static FontFamily GenericSansSerif { get; } = new FontFamily("Sans");
        public static FontFamily GenericSerif { get; } = new FontFamily("Serif");
        public static FontFamily GenericMonospace { get; } = new FontFamily("Monospace");
        public void Dispose() { }
    }

    public static class SystemFonts
    {
        public static Font DefaultFont { get; } = new Font("Sans", 9f);
        public static Font MessageBoxFont { get; } = new Font("Sans", 9f);
    }

    public class Font : IDisposable
    {
        public string Name { get; }
        public float Size { get; }
        public FontStyle Style { get; }
        public GraphicsUnit Unit { get; }

        public Font(string familyName, float emSize, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
        {
            Name = familyName;
            Size = emSize;
            Style = style;
            Unit = unit;
        }

        public Font(FontFamily family, float emSize, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
            : this(family?.Name ?? "Sans", emSize, style, unit) { }

        public void Dispose() { }
    }

    public abstract class Brush : IDisposable
    {
        public abstract Color BrushColor { get; }
        public virtual void Dispose() { }
    }

    public class SolidBrush : Brush
    {
        public Color Color { get; set; }
        public override Color BrushColor => Color;
        public SolidBrush(Color color) => Color = color;
    }

    public static class Brushes
    {
        public static Brush Black => new SolidBrush(Color.Black);
        public static Brush White => new SolidBrush(Color.White);
        public static Brush Red => new SolidBrush(Color.Red);
        public static Brush Green => new SolidBrush(Color.Green);
        public static Brush Blue => new SolidBrush(Color.Blue);
        public static Brush Gray => new SolidBrush(Color.Gray);
        public static Brush Transparent => new SolidBrush(Color.Transparent);
    }

    public class Pen : IDisposable
    {
        public Color Color { get; set; }
        public float Width { get; set; }
        public DashStyle DashStyle { get; set; }
        public float[] DashPattern { get; set; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }

        public Pen(Color color, float width = 1f)
        {
            Color = color;
            Width = width;
        }

        public Pen(Brush brush, float width = 1f)
        {
            Color = brush?.BrushColor ?? Color.Black;
            Width = width;
        }

        public void ScaleTransform(float sx, float sy)
        {
            Width *= Math.Max(sx, sy);
        }

        public void Dispose() { }
    }

    public static class Pens
    {
        public static Pen Black => new Pen(Color.Black);
        public static Pen White => new Pen(Color.White);
        public static Pen Red => new Pen(Color.Red);
        public static Pen Green => new Pen(Color.Green);
        public static Pen Blue => new Pen(Color.Blue);
        public static Pen Gray => new Pen(Color.Gray);
        public static Pen DarkGray => new Pen(Color.DarkGray);
        public static Pen LightGray => new Pen(Color.LightGray);
        public static Pen Yellow => new Pen(Color.Yellow);
        public static Pen Orange => new Pen(Color.Orange);
        public static Pen Cyan => new Pen(Color.Cyan);
        public static Pen Magenta => new Pen(Color.Magenta);
        public static Pen Lime => new Pen(Color.Lime);
        public static Pen DarkRed => new Pen(Color.DarkRed);
        public static Pen DarkBlue => new Pen(Color.DarkBlue);
        public static Pen DarkGreen => new Pen(Color.DarkGreen);
    }

    public abstract class Image : IDisposable, ICloneable
    {
        internal SKBitmap SkBitmap { get; set; }

        public int Width => SkBitmap?.Width ?? 0;
        public int Height => SkBitmap?.Height ?? 0;
        public Size Size => new Size(Width, Height);
        public float HorizontalResolution { get; set; } = 96f;
        public float VerticalResolution { get; set; } = 96f;
        public PixelFormat PixelFormat => PixelFormat.Format32bppArgb;
        public ImageFormat RawFormat { get; set; } = ImageFormat.Png;

        public static Image FromFile(string filename) => new Bitmap(filename);
        public static Image FromStream(Stream stream) => new Bitmap(stream);

        public void Save(string filename, ImageFormat format = null)
        {
            if (SkBitmap == null) return;
            var skFmt = format == ImageFormat.Jpeg ? SKEncodedImageFormat.Jpeg
                      : format == ImageFormat.Bmp ? SKEncodedImageFormat.Bmp
                      : SKEncodedImageFormat.Png;
            using var image = SKImage.FromBitmap(SkBitmap);
            using var data = image.Encode(skFmt, 95);
            using var fs = File.OpenWrite(filename);
            data.SaveTo(fs);
        }

        public void Save(Stream stream, ImageFormat format)
        {
            if (SkBitmap == null) return;
            var skFmt = format == ImageFormat.Jpeg ? SKEncodedImageFormat.Jpeg
                      : format == ImageFormat.Bmp ? SKEncodedImageFormat.Bmp
                      : SKEncodedImageFormat.Png;
            using var image = SKImage.FromBitmap(SkBitmap);
            using var data = image.Encode(skFmt, 95);
            data.SaveTo(stream);
        }

        public void RotateFlip(RotateFlipType rotateFlipType)
        {
            if (SkBitmap == null || rotateFlipType == RotateFlipType.RotateNoneFlipNone) return;

            int rot = ((int)rotateFlipType) & 3; // 0, 1 (90), 2 (180), 3 (270)
            bool flipX = (((int)rotateFlipType) & 4) != 0;

            int newW = (rot == 1 || rot == 3) ? SkBitmap.Height : SkBitmap.Width;
            int newH = (rot == 1 || rot == 3) ? SkBitmap.Width : SkBitmap.Height;

            var dst = new SKBitmap(new SKImageInfo(newW, newH, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            using (var canvas = new SKCanvas(dst))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(newW / 2f, newH / 2f);
                if (flipX) canvas.Scale(-1, 1);
                if (rot != 0) canvas.RotateDegrees(rot * 90f);
                canvas.Translate(-SkBitmap.Width / 2f, -SkBitmap.Height / 2f);
                canvas.DrawBitmap(SkBitmap, 0, 0);
            }

            SkBitmap.Dispose();
            SkBitmap = dst;
        }

        public abstract object Clone();

        public virtual void Dispose()
        {
            SkBitmap?.Dispose();
            SkBitmap = null;
        }
    }

    public class Bitmap : Image
    {
        public Bitmap(SKBitmap skBitmap)
        {
            if (skBitmap.ColorType != SKColorType.Bgra8888)
            {
                var converted = new SKBitmap(new SKImageInfo(skBitmap.Width, skBitmap.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
                using (var c = new SKCanvas(converted))
                {
                    c.Clear(SKColors.Transparent);
                    c.DrawBitmap(skBitmap, 0, 0);
                }
                skBitmap.Dispose();
                SkBitmap = converted;
            }
            else
            {
                SkBitmap = skBitmap;
            }
        }

        public Bitmap(int width, int height, PixelFormat format = PixelFormat.Format32bppArgb)
        {
            SkBitmap = new SKBitmap(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Unpremul));
            SkBitmap.Erase(SKColors.Transparent);
        }

        public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr scan0)
        {
            var info = new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Unpremul);
            SkBitmap = new SKBitmap();
            SkBitmap.InstallPixels(info, scan0, stride);
        }

        public Bitmap(string filename)
        {
            using var fs = File.OpenRead(filename);
            LoadFromStream(fs);
        }

        public Bitmap(Stream stream)
        {
            LoadFromStream(stream);
        }

        public Bitmap(Image original)
            : this(original.Width, original.Height)
        {
            if (original.SkBitmap != null)
            {
                using var canvas = new SKCanvas(SkBitmap);
                canvas.DrawBitmap(original.SkBitmap, 0, 0);
            }
            HorizontalResolution = original.HorizontalResolution;
            VerticalResolution = original.VerticalResolution;
        }

        public Bitmap(Image original, int width, int height)
            : this(width, height)
        {
            if (original.SkBitmap != null)
            {
                using var canvas = new SKCanvas(SkBitmap);
                using var paint = new SKPaint { IsAntialias = true };
                canvas.DrawBitmap(original.SkBitmap, new SKRect(0, 0, width, height), paint);
            }
        }

        public Bitmap(Image original, Size newSize) : this(original, newSize.Width, newSize.Height) { }

        private void LoadFromStream(Stream stream)
        {
            using var decoded = SKBitmap.Decode(stream);
            if (decoded == null)
                throw new ArgumentException("Unable to decode image stream.");

            SkBitmap = new SKBitmap(new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            using var canvas = new SKCanvas(SkBitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(decoded, 0, 0);
        }

        public SKBitmap GetUnderlyingSKBitmap() => SkBitmap;

        public void SetResolution(float xDpi, float yDpi)
        {
            HorizontalResolution = xDpi;
            VerticalResolution = yDpi;
        }

        public Color GetPixel(int x, int y)
        {
            var c = SkBitmap.GetPixel(x, y);
            return Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue);
        }

        public void SetPixel(int x, int y, Color color)
        {
            SkBitmap.SetPixel(x, y, new SKColor(color.R, color.G, color.B, color.A));
        }

        public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format)
        {
            IntPtr basePtr = SkBitmap.GetPixels();
            int stride = SkBitmap.RowBytes;
            IntPtr offsetPtr = IntPtr.Add(basePtr, rect.Y * stride + rect.X * 4);
            return new BitmapData
            {
                Width = rect.Width,
                Height = rect.Height,
                Stride = stride,
                PixelFormat = PixelFormat.Format32bppArgb,
                Scan0 = offsetPtr
            };
        }

        public void UnlockBits(BitmapData bitmapData)
        {
            SkBitmap?.NotifyPixelsChanged();
        }

        public Bitmap Clone(Rectangle rect, PixelFormat format)
        {
            var dst = new Bitmap(rect.Width, rect.Height, format);
            using var canvas = new SKCanvas(dst.SkBitmap);
            canvas.DrawBitmap(
                SkBitmap,
                new SKRect(rect.X, rect.Y, rect.Right, rect.Bottom),
                new SKRect(0, 0, rect.Width, rect.Height));
            dst.SetResolution(HorizontalResolution, VerticalResolution);
            return dst;
        }

        public override object Clone() => new Bitmap(this);
    }

    public class Graphics : IDisposable
    {
        private readonly SKCanvas _canvas;
        private readonly bool _ownsCanvas;

        public GraphicsUnit PageUnit { get; set; } = GraphicsUnit.Pixel;
        public InterpolationMode InterpolationMode { get; set; } = InterpolationMode.HighQualityBicubic;
        public SmoothingMode SmoothingMode { get; set; } = SmoothingMode.AntiAlias;
        public CompositingQuality CompositingQuality { get; set; } = CompositingQuality.HighQuality;
        public PixelOffsetMode PixelOffsetMode { get; set; } = PixelOffsetMode.HighQuality;
        public CompositingMode CompositingMode { get; set; } = CompositingMode.SourceOver;

        internal Graphics(SKCanvas canvas, bool ownsCanvas)
        {
            _canvas = canvas;
            _ownsCanvas = ownsCanvas;
        }

        public static Graphics FromImage(Image image)
        {
            return new Graphics(new SKCanvas(image.SkBitmap), true);
        }

        public void Clear(Color color)
        {
            _canvas.Clear(ToSKColor(color));
        }

        public void TranslateTransform(float dx, float dy) => _canvas.Translate(dx, dy);
        public void TranslateTransform(float dx, float dy, MatrixOrder order) => _canvas.Translate(dx, dy);
        public void RotateTransform(float angle) => _canvas.RotateDegrees(angle);
        public void RotateTransform(float angle, MatrixOrder order) => _canvas.RotateDegrees(angle);
        public void ScaleTransform(float sx, float sy) => _canvas.Scale(sx, sy);
        public void ScaleTransform(float sx, float sy, MatrixOrder order) => _canvas.Scale(sx, sy);
        public void ResetTransform() => _canvas.ResetMatrix();
        public GraphicsState Save() => new GraphicsState(_canvas.Save());
        public void Restore(GraphicsState state) => _canvas.RestoreToCount(state.Count);
        public RectangleF ClipBounds
        {
            get
            {
                var r = _canvas.LocalClipBounds;
                return new RectangleF(r.Left, r.Top, r.Width, r.Height);
            }
        }

        public void DrawImage(Image image, int x, int y)
        {
            if (image?.SkBitmap == null) return;
            using var paint = CreatePaint();
            _canvas.DrawBitmap(image.SkBitmap, x, y, paint);
        }

        public void DrawImage(Image image, float x, float y)
        {
            if (image?.SkBitmap == null) return;
            using var paint = CreatePaint();
            _canvas.DrawBitmap(image.SkBitmap, x, y, paint);
        }

        public void DrawImage(Image image, Rectangle destRect)
        {
            if (image?.SkBitmap == null) return;
            using var paint = CreatePaint();
            _canvas.DrawBitmap(image.SkBitmap, new SKRect(destRect.X, destRect.Y, destRect.Right, destRect.Bottom), paint);
        }

        public void DrawImage(Image image, int x, int y, int width, int height)
            => DrawImage(image, new Rectangle(x, y, width, height));

        public void DrawImage(Image image, Rectangle destRect, int srcX, int srcY, int srcWidth, int srcHeight, GraphicsUnit srcUnit, ImageAttributes imageAttrs = null)
        {
            if (image?.SkBitmap == null) return;
            using var paint = CreatePaint();
            if (imageAttrs?.ColorMatrix != null)
            {
                paint.ColorFilter = SKColorFilter.CreateColorMatrix(imageAttrs.ColorMatrix.ToSkiaMatrix());
            }
            else if (imageAttrs?.Threshold.HasValue == true)
            {
                int cut = (int)Math.Clamp(imageAttrs.Threshold.Value * 255f, 0f, 255f);
                var tbl = new byte[256];
                for (int i = 0; i < 256; i++)
                    tbl[i] = i >= cut ? (byte)255 : (byte)0;
                paint.ColorFilter = SKColorFilter.CreateTable(null, tbl, tbl, tbl);
            }
            var src = new SKRect(srcX, srcY, srcX + srcWidth, srcY + srcHeight);
            var dst = new SKRect(destRect.X, destRect.Y, destRect.Right, destRect.Bottom);
            _canvas.DrawBitmap(image.SkBitmap, src, dst, paint);
        }

        public void DrawImage(Image image, Rectangle destRect, Rectangle srcRect, GraphicsUnit srcUnit)
        {
            DrawImage(image, destRect, srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, srcUnit, null);
        }

        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
        {
            using var paint = ToStrokePaint(pen);
            _canvas.DrawLine(x1, y1, x2, y2, paint);
        }

        public void DrawLine(Pen pen, PointF p1, PointF p2) => DrawLine(pen, p1.X, p1.Y, p2.X, p2.Y);

        public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            using var paint = ToStrokePaint(pen);
            using var path = new SKPath();
            path.MoveTo(x1, y1);
            path.CubicTo(x2, y2, x3, y3, x4, y4);
            _canvas.DrawPath(path, paint);
        }

        public void DrawBezier(Pen pen, PointF pt1, PointF pt2, PointF pt3, PointF pt4)
            => DrawBezier(pen, pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

        public void DrawRectangle(Pen pen, float x, float y, float width, float height)
        {
            using var paint = ToStrokePaint(pen);
            _canvas.DrawRect(x, y, width, height, paint);
        }

        public void FillRectangle(Brush brush, float x, float y, float width, float height)
        {
            using var paint = ToFillPaint(brush);
            _canvas.DrawRect(x, y, width, height, paint);
        }

        public void FillRectangle(Brush brush, RectangleF rect)
            => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

        public void FillRectangle(Brush brush, Rectangle rect)
            => FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);

        public void DrawEllipse(Pen pen, float x, float y, float width, float height)
        {
            using var paint = ToStrokePaint(pen);
            _canvas.DrawOval(x + width / 2f, y + height / 2f, width / 2f, height / 2f, paint);
        }

        public void FillEllipse(Brush brush, float x, float y, float width, float height)
        {
            using var paint = ToFillPaint(brush);
            _canvas.DrawOval(x + width / 2f, y + height / 2f, width / 2f, height / 2f, paint);
        }

        public void DrawArc(Pen pen, float x, float y, float width, float height, float startAngle, float sweepAngle)
        {
            using var paint = ToStrokePaint(pen);
            using var path = new SKPath();
            path.AddArc(new SKRect(x, y, x + width, y + height), startAngle, sweepAngle);
            _canvas.DrawPath(path, paint);
        }

        public void DrawPath(Pen pen, GraphicsPath path)
        {
            if (pen == null || path == null) return;
            using var paint = ToStrokePaint(pen);
            _canvas.DrawPath(path.ToSKPath(), paint);
        }

        public void FillPath(Brush brush, GraphicsPath path)
        {
            if (brush == null || path == null) return;
            using var paint = ToFillPaint(brush);
            var skPath = path.ToSKPath();
            skPath.FillType = path.FillMode == FillMode.Alternate ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
            _canvas.DrawPath(skPath, paint);
        }

        public void DrawString(string s, Font font, Brush brush, float x, float y, StringFormat format = null)
        {
            if (string.IsNullOrEmpty(s) || brush == null) return;
            using var paint = new SKPaint
            {
                Color = ToSKColor(brush.BrushColor),
                IsAntialias = true,
                TextSize = font?.Size ?? 12f
            };
            _canvas.DrawText(s, x, y + (font?.Size ?? 12f), paint);
        }

        public void DrawString(string s, Font font, Brush brush, RectangleF layoutRectangle, StringFormat format = null)
            => DrawString(s, font, brush, layoutRectangle.X, layoutRectangle.Y, format);

        public SizeF MeasureString(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return SizeF.Empty;
            using var paint = new SKPaint { TextSize = font?.Size ?? 12f };
            float w = paint.MeasureText(text);
            return new SizeF(w, (font?.Size ?? 12f) * 1.2f);
        }

        private SKPaint CreatePaint()
        {
            return new SKPaint
            {
                IsAntialias = SmoothingMode != SmoothingMode.None,
                FilterQuality = InterpolationMode == InterpolationMode.NearestNeighbor
                    ? SKFilterQuality.None
                    : SKFilterQuality.High
            };
        }

        private SKPaint ToStrokePaint(Pen pen)
        {
            var paint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = ToSKColor(pen.Color),
                StrokeWidth = pen.Width,
                IsAntialias = SmoothingMode != SmoothingMode.None
            };
            if (pen.DashStyle == DashStyle.Dash)
                paint.PathEffect = SKPathEffect.CreateDash(new[] { 4f * pen.Width, 2f * pen.Width }, 0);
            else if (pen.DashStyle == DashStyle.Dot)
                paint.PathEffect = SKPathEffect.CreateDash(new[] { pen.Width, 2f * pen.Width }, 0);
            else if (pen.DashPattern != null && pen.DashPattern.Length >= 2)
            {
                var scaled = new float[pen.DashPattern.Length];
                for (int i = 0; i < scaled.Length; i++) scaled[i] = pen.DashPattern[i] * Math.Max(1f, pen.Width);
                paint.PathEffect = SKPathEffect.CreateDash(scaled, 0);
            }
            return paint;
        }

        private SKPaint ToFillPaint(Brush brush)
        {
            return new SKPaint
            {
                Style = SKPaintStyle.Fill,
                Color = ToSKColor(brush.BrushColor),
                IsAntialias = SmoothingMode != SmoothingMode.None
            };
        }

        internal static SKColor ToSKColor(Color c) => new SKColor(c.R, c.G, c.B, c.A);

        public void Dispose()
        {
            if (_ownsCanvas) _canvas?.Dispose();
        }
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat
    {
        Format24bppRgb = 137224,
        Format32bppRgb = 139273,
        Format32bppArgb = 2498570,
        Format32bppPArgb = 925707,
        Format8bppIndexed = 198659,
        Format1bppIndexed = 196865
    }

    public enum ImageLockMode
    {
        ReadOnly = 1,
        WriteOnly = 2,
        ReadWrite = 3,
        UserInputBuffer = 4
    }

    public class BitmapData
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int Stride { get; set; }
        public PixelFormat PixelFormat { get; set; }
        public IntPtr Scan0 { get; set; }
    }

    public class ImageFormat
    {
        public Guid Guid { get; }
        public ImageFormat(Guid guid) => Guid = guid;
        public static ImageFormat Png { get; } = new ImageFormat(new Guid("b96b3caf-0728-11d3-9d7b-0000f81ef32e"));
        public static ImageFormat Jpeg { get; } = new ImageFormat(new Guid("b96b3cae-0728-11d3-9d7b-0000f81ef32e"));
        public static ImageFormat Bmp { get; } = new ImageFormat(new Guid("b96b3cab-0728-11d3-9d7b-0000f81ef32e"));
        public static ImageFormat Gif { get; } = new ImageFormat(new Guid("b96b3cb0-0728-11d3-9d7b-0000f81ef32e"));
    }

    public class ColorMatrix
    {
        private readonly float[][] _m;

        public ColorMatrix()
        {
            _m = new float[5][];
            for (int i = 0; i < 5; i++)
            {
                _m[i] = new float[5];
                _m[i][i] = 1f;
            }
        }

        public ColorMatrix(float[][] newColorMatrix)
        {
            _m = newColorMatrix;
        }

        public float this[int row, int column]
        {
            get => _m[row][column];
            set => _m[row][column] = value;
        }

        public float Matrix00 { get => _m[0][0]; set => _m[0][0] = value; }
        public float Matrix11 { get => _m[1][1]; set => _m[1][1] = value; }
        public float Matrix22 { get => _m[2][2]; set => _m[2][2] = value; }
        public float Matrix33 { get => _m[3][3]; set => _m[3][3] = value; }
        public float Matrix40 { get => _m[4][0]; set => _m[4][0] = value; }
        public float Matrix41 { get => _m[4][1]; set => _m[4][1] = value; }
        public float Matrix42 { get => _m[4][2]; set => _m[4][2] = value; }
        public float Matrix43 { get => _m[4][3]; set => _m[4][3] = value; }

        /// <summary>
        /// Converts GDI+ row-vector 5x5 ColorMatrix to Skia 4x5 row-major color matrix.
        /// </summary>
        internal float[] ToSkiaMatrix()
        {
            return new float[]
            {
                _m[0][0], _m[1][0], _m[2][0], _m[3][0], _m[4][0],
                _m[0][1], _m[1][1], _m[2][1], _m[3][1], _m[4][1],
                _m[0][2], _m[1][2], _m[2][2], _m[3][2], _m[4][2],
                _m[0][3], _m[1][3], _m[2][3], _m[3][3], _m[4][3]
            };
        }
    }

    public class ImageAttributes : IDisposable
    {
        internal ColorMatrix ColorMatrix { get; private set; }
        internal float? Threshold { get; private set; }
        public void SetColorMatrix(ColorMatrix newColorMatrix) => ColorMatrix = newColorMatrix;
        public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag mode, ColorAdjustType type) => ColorMatrix = newColorMatrix;
        public void SetThreshold(float threshold) => Threshold = threshold;
        public void SetWrapMode(System.Drawing.Drawing2D.WrapMode mode) { }
        public void Dispose() { }
    }

    public enum ColorMatrixFlag { Default = 0, SkipGrays = 1, AltGrays = 2 }
    public enum ColorAdjustType { Default = 0, Bitmap = 1, Brush = 2, Pen = 3, Text = 4 }

    public sealed class ImageCodecInfo
    {
        public Guid FormatID { get; set; }
        public string CodecName { get; set; }
        public string FilenameExtension { get; set; }
        public string MimeType { get; set; }

        public static ImageCodecInfo[] GetImageDecoders()
        {
            return new[]
            {
                new ImageCodecInfo { FormatID = ImageFormat.Png.Guid, CodecName = "PNG", FilenameExtension = "*.PNG", MimeType = "image/png" },
                new ImageCodecInfo { FormatID = ImageFormat.Jpeg.Guid, CodecName = "JPEG", FilenameExtension = "*.JPG;*.JPEG;*.JPE", MimeType = "image/jpeg" },
                new ImageCodecInfo { FormatID = ImageFormat.Bmp.Guid, CodecName = "BMP", FilenameExtension = "*.BMP", MimeType = "image/bmp" },
                new ImageCodecInfo { FormatID = ImageFormat.Gif.Guid, CodecName = "GIF", FilenameExtension = "*.GIF", MimeType = "image/gif" }
            };
        }
    }
}

namespace System.Drawing.Drawing2D
{
    public enum InterpolationMode
    {
        Default = 0,
        Low = 1,
        High = 2,
        Bilinear = 3,
        Bicubic = 4,
        NearestNeighbor = 5,
        HighQualityBilinear = 6,
        HighQualityBicubic = 7
    }

    public enum SmoothingMode
    {
        Default = 0,
        HighSpeed = 1,
        HighQuality = 2,
        None = 3,
        AntiAlias = 4
    }

    public enum CompositingQuality { Default = 0, HighSpeed = 1, HighQuality = 2, GammaCorrected = 3, AssumeLinear = 4 }
    public enum CompositingMode { SourceOver = 0, SourceCopy = 1 }
    public enum PixelOffsetMode { Default = 0, HighSpeed = 1, HighQuality = 2, None = 3, Half = 4 }
    public enum WrapMode { Tile = 0, TileFlipX = 1, TileFlipY = 2, TileFlipXY = 3, Clamp = 4 }
    public enum DashStyle { Solid = 0, Dash = 1, Dot = 2, DashDot = 3, DashDotDot = 4, Custom = 5 }
    public enum LineCap { Flat = 0, Square = 1, Round = 2, Triangle = 3 }
    public enum FillMode { Alternate = 0, Winding = 1 }
    public enum MatrixOrder { Prepend = 0, Append = 1 }

    public sealed class GraphicsState
    {
        internal int Count { get; }
        internal GraphicsState(int count) => Count = count;
    }

    public class Matrix : IDisposable
    {
        public float[] Elements { get; private set; } = { 1, 0, 0, 1, 0, 0 };
        public void Translate(float dx, float dy) { Elements[4] += dx; Elements[5] += dy; }
        public void Scale(float sx, float sy) { Elements[0] *= sx; Elements[3] *= sy; }
        public void Dispose() { }
    }

    /// <summary>
    /// Skia-backed GraphicsPath supporting AddLine, AddBezier, StartFigure, CloseFigure,
    /// Flatten (for PotraceClipper!), and PathPoints.
    /// </summary>
    public class GraphicsPath : IDisposable
    {
        private readonly SKPath _path = new SKPath();
        private bool _hasCurrentPoint = false;
        private PointF _lastPoint;
        private List<PointF> _flattenedPoints;

        public FillMode FillMode { get; set; } = FillMode.Alternate;

        public GraphicsPath() { }
        public GraphicsPath(FillMode fillMode) => FillMode = fillMode;

        public void StartFigure()
        {
            _hasCurrentPoint = false;
            _flattenedPoints = null;
        }

        public void CloseFigure()
        {
            _path.Close();
            _hasCurrentPoint = false;
            _flattenedPoints = null;
        }

        public void AddLine(PointF pt1, PointF pt2) => AddLine(pt1.X, pt1.Y, pt2.X, pt2.Y);

        public void AddLine(float x1, float y1, float x2, float y2)
        {
            if (!_hasCurrentPoint || Math.Abs(_lastPoint.X - x1) > 1e-4f || Math.Abs(_lastPoint.Y - y1) > 1e-4f)
                _path.MoveTo(x1, y1);
            _path.LineTo(x2, y2);
            _lastPoint = new PointF(x2, y2);
            _hasCurrentPoint = true;
            _flattenedPoints = null;
        }

        public void AddBezier(PointF pt1, PointF pt2, PointF pt3, PointF pt4)
            => AddBezier(pt1.X, pt1.Y, pt2.X, pt2.Y, pt3.X, pt3.Y, pt4.X, pt4.Y);

        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            if (!_hasCurrentPoint || Math.Abs(_lastPoint.X - x1) > 1e-4f || Math.Abs(_lastPoint.Y - y1) > 1e-4f)
                _path.MoveTo(x1, y1);
            _path.CubicTo(x2, y2, x3, y3, x4, y4);
            _lastPoint = new PointF(x4, y4);
            _hasCurrentPoint = true;
            _flattenedPoints = null;
        }

        public void AddPath(GraphicsPath addingPath, bool connect)
        {
            if (addingPath == null) return;
            _path.AddPath(addingPath._path, connect ? SKPathAddMode.Extend : SKPathAddMode.Append);
            _flattenedPoints = null;
        }

        public void Flatten(Matrix matrix = null, float flatness = 0.25f)
        {
            var pts = new List<PointF>();
            using var iter = _path.CreateRawIterator();
            var rawPts = new SKPoint[4];
            SKPathVerb verb;
            SKPoint cur = default;
            while ((verb = iter.Next(rawPts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        cur = rawPts[0];
                        pts.Add(new PointF(cur.X, cur.Y));
                        break;
                    case SKPathVerb.Line:
                        cur = rawPts[1];
                        pts.Add(new PointF(cur.X, cur.Y));
                        break;
                    case SKPathVerb.Quad:
                        FlattenQuad(rawPts[0], rawPts[1], rawPts[2], flatness, pts);
                        cur = rawPts[2];
                        break;
                    case SKPathVerb.Cubic:
                        FlattenCubic(rawPts[0], rawPts[1], rawPts[2], rawPts[3], flatness, pts);
                        cur = rawPts[3];
                        break;
                }
            }
            _flattenedPoints = pts;
        }

        private static void FlattenQuad(SKPoint p0, SKPoint p1, SKPoint p2, float tol, List<PointF> outPts)
        {
            int steps = Math.Max(2, (int)Math.Ceiling((Dist(p0, p1) + Dist(p1, p2)) / Math.Max(0.1f, tol * 4f)));
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1 - t;
                float x = u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X;
                float y = u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y;
                outPts.Add(new PointF(x, y));
            }
        }

        private static void FlattenCubic(SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3, float tol, List<PointF> outPts)
        {
            int steps = Math.Max(3, (int)Math.Ceiling((Dist(p0, p1) + Dist(p1, p2) + Dist(p2, p3)) / Math.Max(0.1f, tol * 4f)));
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1 - t;
                float x = u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X;
                float y = u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y;
                outPts.Add(new PointF(x, y));
            }
        }

        private static float Dist(SKPoint a, SKPoint b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public PointF[] PathPoints
        {
            get
            {
                if (_flattenedPoints == null) Flatten();
                return _flattenedPoints.ToArray();
            }
        }

        public int PointCount => PathPoints.Length;

        internal SKPath ToSKPath() => _path;

        public void Dispose() => _path?.Dispose();
    }
}
