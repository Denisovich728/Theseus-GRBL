// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;

namespace System.Windows
{
    public struct Point : IEquatable<Point>
    {
        public double X { get; set; }
        public double Y { get; set; }

        public Point(double x, double y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(Point other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is Point p && Equals(p);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public static bool operator ==(Point a, Point b) => a.Equals(b);
        public static bool operator !=(Point a, Point b) => !a.Equals(b);
    }

    public struct Rect
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        public Rect(double x, double y, double width, double height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public Rect(Point point1, Point point2)
        {
            X = Math.Min(point1.X, point2.X);
            Y = Math.Min(point1.Y, point2.Y);
            Width = Math.Abs(point2.X - point1.X);
            Height = Math.Abs(point2.Y - point1.Y);
        }

        public void Offset(double offsetX, double offsetY)
        {
            X += offsetX;
            Y += offsetY;
        }

        public double Left => X;
        public double Top => Y;
        public double Right => X + Width;
        public double Bottom => Y + Height;
        public bool IsEmpty => Width <= 0 || Height <= 0;

        public void Union(Point point)
        {
            if (IsEmpty)
            {
                X = point.X; Y = point.Y; Width = 0; Height = 0;
                return;
            }
            double left = Math.Min(Left, point.X);
            double top = Math.Min(Top, point.Y);
            double right = Math.Max(Right, point.X);
            double bottom = Math.Max(Bottom, point.Y);
            X = left; Y = top; Width = right - left; Height = bottom - top;
        }
    }
}

namespace System.Windows.Media
{
    /// <summary>
    /// Drop-in 2D affine matrix compatible with WPF System.Windows.Media.Matrix,
    /// used verbatim by SvgConverter/GCodeFromSVG.cs.
    /// </summary>
    public struct Matrix
    {
        public double M11 { get; set; }
        public double M12 { get; set; }
        public double M21 { get; set; }
        public double M22 { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }

        public static Matrix Identity => new Matrix(1, 0, 0, 1, 0, 0);

        public Matrix(double m11, double m12, double m21, double m22, double offsetX, double offsetY)
        {
            M11 = m11;
            M12 = m12;
            M21 = m21;
            M22 = m22;
            OffsetX = offsetX;
            OffsetY = offsetY;
        }

        public void SetIdentity()
        {
            M11 = 1; M12 = 0;
            M21 = 0; M22 = 1;
            OffsetX = 0; OffsetY = 0;
        }

        public static Matrix Multiply(Matrix a, Matrix b)
        {
            return new Matrix(
                a.M11 * b.M11 + a.M12 * b.M21,
                a.M11 * b.M12 + a.M12 * b.M22,
                a.M21 * b.M11 + a.M22 * b.M21,
                a.M21 * b.M12 + a.M22 * b.M22,
                a.OffsetX * b.M11 + a.OffsetY * b.M21 + b.OffsetX,
                a.OffsetX * b.M12 + a.OffsetY * b.M22 + b.OffsetY
            );
        }

        public static Matrix operator *(Matrix a, Matrix b) => Multiply(a, b);

        public void Translate(double offsetX, double offsetY)
        {
            OffsetX += offsetX;
            OffsetY += offsetY;
        }

        public void Scale(double scaleX, double scaleY)
        {
            this = Multiply(this, new Matrix(scaleX, 0, 0, scaleY, 0, 0));
        }

        public void Rotate(double angleDegrees)
        {
            double rad = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            this = Multiply(this, new Matrix(cos, sin, -sin, cos, 0, 0));
        }

        public void RotateAt(double angleDegrees, double centerX, double centerY)
        {
            Translate(-centerX, -centerY);
            Rotate(angleDegrees);
            Translate(centerX, centerY);
        }

        public void Skew(double skewXDegrees, double skewYDegrees)
        {
            double tx = Math.Tan(skewXDegrees * Math.PI / 180.0);
            double ty = Math.Tan(skewYDegrees * Math.PI / 180.0);
            this = Multiply(this, new Matrix(1, ty, tx, 1, 0, 0));
        }

        public System.Windows.Point Transform(System.Windows.Point pt)
        {
            return new System.Windows.Point(
                pt.X * M11 + pt.Y * M21 + OffsetX,
                pt.X * M12 + pt.Y * M22 + OffsetY);
        }
    }
}
