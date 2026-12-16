// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using System;
using System.Collections.Generic;

namespace LaserGRBL.Avalonia.Controls
{
    /// <summary>
    /// Hardware-accelerated SkiaSharp 2D toolpath preview for LaserGRBL.
    /// Renders G0/G1/G2/G3 paths, laser power alpha shading, bounding box,
    /// Cartesian grid/axes, and live machine/work crosshair.
    /// </summary>
    public sealed class GrblPreviewControl : Control
    {
        public struct PreviewSegment
        {
            public float X1, Y1, X2, Y2;
            public bool LaserOn;
            public byte Alpha;
            public bool IsFirst;
        }

        private readonly object _sync = new object();
        private List<PreviewSegment> _segments = new List<PreviewSegment>();
        private float _minX = 0, _maxX = 100, _minY = 0, _maxY = 100;
        private bool _hasBounds = false;

        // Viewport camera (world mm -> screen px)
        private float _zoom = 3.0f;       // pixels per mm
        private float _panX = 40f;        // screen X of world (0,0)
        private float _panY = 40f;        // screen Y offset from bottom for world (0,0)
        private bool _isPanning = false;
        private Point _lastMouse;

        public bool ShowLaserOffMoves { get; set; } = true;
        public bool ShowBoundingBox { get; set; } = true;
        public bool ShowBedBounds { get; set; } = true;
        public float BedMinX { get; set; } = 0f;
        public float BedMinY { get; set; } = 0f;
        public float BedWidth { get; set; } = 400f;
        public float BedHeight { get; set; } = 400f;
        public GPoint LiveWorkPosition { get; set; } = GPoint.Zero;
        public bool ShowLivePosition { get; set; } = false;

        public event Action<float, float> PointerWorldMoved;
        public event Action<float, float> DoubleClickedWorld;

        public GrblPreviewControl()
        {
            ClipToBounds = true;
        }

        public void LoadFile(GrblFile file)
        {
            var segs = new List<PreviewSegment>();
            bool hasBounds = false;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            if (file != null && file.Count > 0)
            {
                var spb = new GrblCommand.StatePositionBuilder();
                var sRange = file.Range.SpindleRange;
                bool first = true;

                foreach (GrblCommand cmd in file)
                {
                    try
                    {
                        cmd.BuildHelper();
                        spb.AnalyzeCommand(cmd, false);

                        if (spb.TrueMovement())
                        {
                            float x1 = (float)spb.X.Previous;
                            float y1 = (float)spb.Y.Previous;
                            float x2 = (float)spb.X.Number;
                            float y2 = (float)spb.Y.Number;
                            bool burning = spb.LaserBurning;
                            byte alpha = (byte)Math.Clamp(spb.GetCurrentAlpha(sRange), 30, 255);

                            if (spb.G0G1 && cmd.IsLinearMovement)
                            {
                                segs.Add(new PreviewSegment
                                {
                                    X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                                    LaserOn = burning, Alpha = alpha, IsFirst = first
                                });
                                UpdateBounds(x1, y1, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                                UpdateBounds(x2, y2, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                            }
                            else if (spb.G2G3 && cmd.IsArcMovement)
                            {
                                var ah = spb.GetArcHelper(cmd);
                                if (ah.RectW > 0 && ah.RectH > 0)
                                {
                                    double cx = ah.RectX + ah.RectW / 2.0;
                                    double cy = ah.RectY + ah.RectH / 2.0;
                                    double rx = ah.RectW / 2.0;
                                    double ry = ah.RectH / 2.0;
                                    int steps = Math.Clamp((int)(Math.Abs(ah.AngularWidth) * 18 / Math.PI), 4, 64);
                                    float px = x1, py = y1;
                                    for (int i = 1; i <= steps; i++)
                                    {
                                        double ang = ah.StartAngle + ah.AngularWidth * i / steps;
                                        float nx = (float)(cx + rx * Math.Cos(ang));
                                        float ny = (float)(cy + ry * Math.Sin(ang));
                                        segs.Add(new PreviewSegment
                                        {
                                            X1 = px, Y1 = py, X2 = nx, Y2 = ny,
                                            LaserOn = burning, Alpha = alpha, IsFirst = first && i == 1
                                        });
                                        UpdateBounds(nx, ny, ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                                        px = nx; py = ny;
                                    }
                                }
                            }
                            first = false;
                        }
                    }
                    catch { }
                    finally
                    {
                        cmd.DeleteHelper();
                    }
                }
            }

            lock (_sync)
            {
                _segments = segs;
                _hasBounds = hasBounds;
                if (hasBounds)
                {
                    _minX = minX; _maxX = maxX;
                    _minY = minY; _maxY = maxY;
                }
                else
                {
                    _minX = 0; _maxX = 100; _minY = 0; _maxY = 100;
                }
            }

            FitToView();
        }

        private static void UpdateBounds(float x, float y, ref float minX, ref float maxX, ref float minY, ref float maxY, ref bool hasBounds)
        {
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y)) return;
            hasBounds = true;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }

        public void FitToView()
        {
            float w = (float)Bounds.Width;
            float h = (float)Bounds.Height;
            if (w < 20 || h < 20)
            {
                InvalidateVisual();
                return;
            }

            float minX, maxX, minY, maxY;
            lock (_sync)
            {
                minX = Math.Min(0, _minX);
                maxX = Math.Max(10, _maxX);
                minY = Math.Min(0, _minY);
                maxY = Math.Max(10, _maxY);
            }

            float spanX = Math.Max(1f, maxX - minX);
            float spanY = Math.Max(1f, maxY - minY);
            float margin = 48f;
            _zoom = Math.Clamp(Math.Min((w - margin * 2) / spanX, (h - margin * 2) / spanY), 0.1f, 200f);

            float cx = (minX + maxX) / 2f;
            float cy = (minY + maxY) / 2f;
            _panX = w / 2f - cx * _zoom;
            _panY = h / 2f - cy * _zoom;

            InvalidateVisual();
        }

        private (float wx, float wy) ScreenToWorld(Point pt)
        {
            float h = (float)Bounds.Height;
            float wx = ((float)pt.X - _panX) / _zoom;
            float wy = (h - (float)pt.Y - _panY) / _zoom;
            return (wx, wy);
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var pos = e.GetPosition(this);
            var (wx, wy) = ScreenToWorld(pos);
            float factor = e.Delta.Y > 0 ? 1.18f : 1f / 1.18f;
            _zoom = Math.Clamp(_zoom * factor, 0.05f, 400f);

            float h = (float)Bounds.Height;
            _panX = (float)pos.X - wx * _zoom;
            _panY = (h - (float)pos.Y) - wy * _zoom;
            InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var pt = e.GetCurrentPoint(this);
            if (e.ClickCount == 2 && pt.Properties.IsLeftButtonPressed)
            {
                var (wx, wy) = ScreenToWorld(pt.Position);
                DoubleClickedWorld?.Invoke(wx, wy);
                return;
            }
            if (pt.Properties.IsLeftButtonPressed || pt.Properties.IsMiddleButtonPressed)
            {
                _isPanning = true;
                _lastMouse = pt.Position;
                e.Pointer.Capture(this);
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var pos = e.GetPosition(this);
            if (_isPanning)
            {
                var dx = (float)(pos.X - _lastMouse.X);
                var dy = (float)(pos.Y - _lastMouse.Y);
                _panX += dx;
                _panY -= dy;
                _lastMouse = pos;
                InvalidateVisual();
            }
            var (wx, wy) = ScreenToWorld(pos);
            PointerWorldMoved?.Invoke(wx, wy);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _isPanning = false;
            e.Pointer.Capture(null);
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            List<PreviewSegment> segs;
            float minX, maxX, minY, maxY;
            bool hasBounds;
            lock (_sync)
            {
                segs = _segments;
                minX = _minX; maxX = _maxX; minY = _minY; maxY = _maxY;
                hasBounds = _hasBounds;
            }

            context.Custom(new PreviewDrawOp(
                new Rect(0, 0, Bounds.Width, Bounds.Height),
                segs, minX, maxX, minY, maxY, hasBounds,
                _zoom, _panX, _panY,
                ShowLaserOffMoves, ShowBoundingBox,
                ShowBedBounds, BedMinX, BedMinY, BedWidth, BedHeight,
                ShowLivePosition, LiveWorkPosition));
        }

        private sealed class PreviewDrawOp : ICustomDrawOperation
        {
            private readonly Rect _bounds;
            private readonly List<PreviewSegment> _segments;
            private readonly float _minX, _maxX, _minY, _maxY;
            private readonly bool _hasBounds;
            private readonly float _zoom, _panX, _panY;
            private readonly bool _showOff, _showBox, _showBed, _showLive;
            private readonly float _bedMinX, _bedMinY, _bedW, _bedH;
            private readonly GPoint _livePos;

            public PreviewDrawOp(Rect bounds, List<PreviewSegment> segments,
                float minX, float maxX, float minY, float maxY, bool hasBounds,
                float zoom, float panX, float panY,
                bool showOff, bool showBox,
                bool showBed, float bedMinX, float bedMinY, float bedW, float bedH,
                bool showLive, GPoint livePos)
            {
                _bounds = bounds;
                _segments = segments;
                _minX = minX; _maxX = maxX; _minY = minY; _maxY = maxY;
                _hasBounds = hasBounds;
                _zoom = zoom; _panX = panX; _panY = panY;
                _showOff = showOff; _showBox = showBox;
                _showBed = showBed; _bedMinX = bedMinX; _bedMinY = bedMinY; _bedW = bedW; _bedH = bedH;
                _showLive = showLive;
                _livePos = livePos;
            }

            public Rect Bounds => _bounds;
            public void Dispose() { }
            public bool Equals(ICustomDrawOperation other) => false;
            public bool HitTest(Point p) => _bounds.Contains(p);

            public void Render(ImmediateDrawingContext context)
            {
                var leaseFeature = context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature;
                if (leaseFeature == null) return;
                using var lease = leaseFeature.Lease();
                var canvas = lease.SkCanvas;

                float w = (float)_bounds.Width;
                float h = (float)_bounds.Height;

                // Dark CAD background
                canvas.Clear(new SKColor(24, 27, 32));

                float ToSX(float x) => _panX + x * _zoom;
                float ToSY(float y) => h - (_panY + y * _zoom);

                // Adaptive grid step (1mm, 5mm, 10mm, 50mm, 100mm)
                float step = 10f;
                if (_zoom > 15f) step = 1f;
                else if (_zoom > 4f) step = 5f;
                else if (_zoom < 0.8f) step = 50f;
                else if (_zoom < 0.25f) step = 100f;

                float worldLeft = (0 - _panX) / _zoom;
                float worldRight = (w - _panX) / _zoom;
                float worldBottom = (0 - _panY) / _zoom;
                float worldTop = (h - _panY) / _zoom;

                using (var gridPaint = new SKPaint { Color = new SKColor(42, 47, 56), StrokeWidth = 1f, IsAntialias = false })
                {
                    float startX = (float)Math.Floor(worldLeft / step) * step;
                    for (float x = startX; x <= worldRight; x += step)
                    {
                        float sx = ToSX(x);
                        canvas.DrawLine(sx, 0, sx, h, gridPaint);
                    }
                    float startY = (float)Math.Floor(worldBottom / step) * step;
                    for (float y = startY; y <= worldTop; y += step)
                    {
                        float sy = ToSY(y);
                        canvas.DrawLine(0, sy, w, sy, gridPaint);
                    }
                }

                // Origin axes (X = Red, Y = Green)
                using (var xAxis = new SKPaint { Color = new SKColor(220, 80, 80, 180), StrokeWidth = 1.5f })
                using (var yAxis = new SKPaint { Color = new SKColor(80, 200, 100, 180), StrokeWidth = 1.5f })
                {
                    float ox = ToSX(0), oy = ToSY(0);
                    canvas.DrawLine(0, oy, w, oy, xAxis);
                    canvas.DrawLine(ox, 0, ox, h, yAxis);
                }

                bool isOutOfBounds = _hasBounds && _showBed && _bedW > 0 && _bedH > 0
                    && (_minX < _bedMinX - 0.05f || _maxX > _bedMinX + _bedW + 0.05f
                     || _minY < _bedMinY - 0.05f || _maxY > _bedMinY + _bedH + 0.05f);

                // Physical Bed / Work Area Rectangle + Calibrated Bed Center Crosshair
                if (_showBed && _bedW > 0 && _bedH > 0)
                {
                    float rx1 = ToSX(_bedMinX), ry1 = ToSY(_bedMinY + _bedH);
                    float rx2 = ToSX(_bedMinX + _bedW), ry2 = ToSY(_bedMinY);
                    using var bedPaint = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        Color = isOutOfBounds ? new SKColor(240, 85, 85, 220) : new SKColor(110, 125, 145, 145),
                        StrokeWidth = isOutOfBounds ? 2f : 1.2f
                    };
                    canvas.DrawRect(rx1, ry1, rx2 - rx1, ry2 - ry1, bedPaint);

                    float bcx = ToSX(_bedMinX + _bedW / 2f);
                    float bcy = ToSY(_bedMinY + _bedH / 2f);
                    using var centerPaint = new SKPaint
                    {
                        Color = new SKColor(124, 232, 154, 150),
                        StrokeWidth = 1.2f
                    };
                    canvas.DrawLine(bcx - 8, bcy, bcx + 8, bcy, centerPaint);
                    canvas.DrawLine(bcx, bcy - 8, bcx, bcy + 8, centerPaint);
                }

                // Toolpath segments
                if (_segments != null && _segments.Count > 0)
                {
                    using var laserPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, IsAntialias = true };
                    using var rapidPaint = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        Color = new SKColor(100, 150, 230, 120),
                        StrokeWidth = 1f,
                        PathEffect = SKPathEffect.CreateDash(new[] { 4f, 4f }, 0)
                    };
                    using var firstPaint = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        Color = new SKColor(255, 200, 60, 200),
                        StrokeWidth = 1.2f,
                        PathEffect = SKPathEffect.CreateDash(new[] { 4f, 3f }, 0)
                    };

                    foreach (var s in _segments)
                    {
                        float sx1 = ToSX(s.X1), sy1 = ToSY(s.Y1);
                        float sx2 = ToSX(s.X2), sy2 = ToSY(s.Y2);

                        if (s.IsFirst)
                        {
                            if (_showOff) canvas.DrawLine(sx1, sy1, sx2, sy2, firstPaint);
                        }
                        else if (s.LaserOn)
                        {
                            laserPaint.Color = new SKColor(255, 85, 85, s.Alpha);
                            canvas.DrawLine(sx1, sy1, sx2, sy2, laserPaint);
                        }
                        else if (_showOff)
                        {
                            canvas.DrawLine(sx1, sy1, sx2, sy2, rapidPaint);
                        }
                    }
                }

                // Bounding box + dimensions + out-of-bounds alert
                if (_showBox && _hasBounds)
                {
                    float bx1 = ToSX(_minX), by1 = ToSY(_maxY);
                    float bx2 = ToSX(_maxX), by2 = ToSY(_minY);

                    if (isOutOfBounds)
                    {
                        using var warnFill = new SKPaint
                        {
                            Style = SKPaintStyle.Fill,
                            Color = new SKColor(255, 60, 60, 28)
                        };
                        canvas.DrawRect(bx1, by1, bx2 - bx1, by2 - by1, warnFill);
                    }

                    using var boxPaint = new SKPaint
                    {
                        Style = SKPaintStyle.Stroke,
                        Color = isOutOfBounds ? new SKColor(255, 80, 80, 235) : new SKColor(90, 210, 255, 180),
                        StrokeWidth = isOutOfBounds ? 1.8f : 1f,
                        PathEffect = SKPathEffect.CreateDash(new[] { 6f, 4f }, 0)
                    };
                    canvas.DrawRect(bx1, by1, bx2 - bx1, by2 - by1, boxPaint);

                    using var textPaint = new SKPaint
                    {
                        Color = isOutOfBounds ? new SKColor(255, 130, 120) : new SKColor(160, 230, 255),
                        IsAntialias = true,
                        TextSize = 11f
                    };
                    string dim = isOutOfBounds
                        ? $"{_maxX - _minX:0.0} × {_maxY - _minY:0.0} mm ⚠ FUERA DE LÍMITES"
                        : $"{_maxX - _minX:0.0} × {_maxY - _minY:0.0} mm";
                    canvas.DrawText(dim, bx1 + 4, Math.Max(14, by1 - 6), textPaint);

                    if (isOutOfBounds)
                    {
                        string banner = $"⚠ DISEÑO FUERA DE CAMA: X[{_minX:0.0}..{_maxX:0.0}] Y[{_minY:0.0}..{_maxY:0.0}] > Cama [{_bedMinX:0}..{_bedMinX + _bedW:0}, {_bedMinY:0}..{_bedMinY + _bedH:0}] mm";
                        using var bannerTextPaint = new SKPaint { Color = SKColors.White, IsAntialias = true, TextSize = 12f };
                        float tw = bannerTextPaint.MeasureText(banner);
                        float px = Math.Max(10, (w - tw) / 2f - 10);
                        float py = 42f;
                        using var pillPaint = new SKPaint { Style = SKPaintStyle.Fill, Color = new SKColor(140, 28, 28, 225) };
                        canvas.DrawRoundRect(new SKRoundRect(new SKRect(px, py, px + tw + 20, py + 24), 5, 5), pillPaint);
                        canvas.DrawText(banner, px + 10, py + 16, bannerTextPaint);
                    }
                }

                // Live laser head crosshair
                if (_showLive)
                {
                    float lx = ToSX(_livePos.X), ly = ToSY(_livePos.Y);
                    using var crossPaint = new SKPaint { Color = new SKColor(255, 60, 200), StrokeWidth = 1.8f, IsAntialias = true };
                    canvas.DrawLine(lx - 10, ly, lx + 10, ly, crossPaint);
                    canvas.DrawLine(lx, ly - 10, lx, ly + 10, crossPaint);
                    canvas.DrawCircle(lx, ly, 5, crossPaint);
                }
            }
        }
    }
}
