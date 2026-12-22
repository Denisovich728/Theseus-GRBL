// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LaserGRBL.LinuxTools
{
    /// <summary>
    /// Lightweight, self-contained DXF (ASCII) vector parser for laser cutting.
    /// Converts LINE, LWPOLYLINE, POLYLINE, CIRCLE, ARC, and ELLIPSE entities
    /// directly into clean GRBL G-Code with multi-pass cutting and optional Z-step.
    /// </summary>
    public static class DxfToGCode
    {
        public sealed class CutOptions
        {
            public int FeedRate { get; set; } = 400;
            public int PowerMax { get; set; } = 1000;
            public string LaserOn { get; set; } = "M4";
            public string LaserOff { get; set; } = "M5";
            public int Passes { get; set; } = 1;
            public float ZStepPerPass { get; set; } = 0f;
            public float Scale { get; set; } = 1.0f;
            public float OffsetX { get; set; } = 0f;
            public float OffsetY { get; set; } = 0f;
            public bool NormalizeToOrigin { get; set; } = true;
        }

        private readonly struct Pt
        {
            public readonly double X, Y;
            public Pt(double x, double y) { X = x; Y = y; }
        }

        public static List<string> ConvertFile(string dxfPath, CutOptions opt)
        {
            var lines = File.ReadAllLines(dxfPath);
            var polylines = ParseEntities(lines);

            if (polylines.Count == 0)
                return new List<string>();

            // Compute bounds
            double minX = double.MaxValue, minY = double.MaxValue;
            foreach (var pl in polylines)
            {
                foreach (var p in pl)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                }
            }
            if (!opt.NormalizeToOrigin)
            {
                minX = 0;
                minY = 0;
            }

            var inv = CultureInfo.InvariantCulture;
            var gcode = new List<string>
            {
                "G90",
                "G21",
                $"{opt.LaserOff} S0"
            };

            int passes = Math.Max(1, opt.Passes);
            for (int pass = 0; pass < passes; pass++)
            {
                if (passes > 1)
                    gcode.Add($"; Pass {pass + 1}/{passes}");

                if (pass > 0 && Math.Abs(opt.ZStepPerPass) > 0.0001f)
                {
                    gcode.Add("G91");
                    gcode.Add($"G0 Z{(-Math.Abs(opt.ZStepPerPass)).ToString("0.###", inv)}");
                    gcode.Add("G90");
                }

                foreach (var pl in polylines)
                {
                    if (pl.Count < 2) continue;

                    double sx = (pl[0].X - minX) * opt.Scale + opt.OffsetX;
                    double sy = (pl[0].Y - minY) * opt.Scale + opt.OffsetY;

                    gcode.Add($"{opt.LaserOff} S0");
                    gcode.Add($"G0 X{sx.ToString("0.###", inv)} Y{sy.ToString("0.###", inv)}");
                    gcode.Add($"{opt.LaserOn} S{opt.PowerMax}");

                    for (int i = 1; i < pl.Count; i++)
                    {
                        double px = (pl[i].X - minX) * opt.Scale + opt.OffsetX;
                        double py = (pl[i].Y - minY) * opt.Scale + opt.OffsetY;
                        string feed = i == 1 ? $" F{opt.FeedRate}" : "";
                        gcode.Add($"G1 X{px.ToString("0.###", inv)} Y{py.ToString("0.###", inv)}{feed}");
                    }
                    gcode.Add($"{opt.LaserOff} S0");
                }
            }

            gcode.AddRange(SoftLandingMotion.BuildSoftReturnToOriginForGCode(gcode));
            return gcode;
        }

        private static List<List<Pt>> ParseEntities(string[] lines)
        {
            var result = new List<List<Pt>>();
            bool inEntities = false;
            int i = 0;

            while (i + 1 < lines.Length)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1].Trim();
                i += 2;

                if (code == "2" && val.Equals("ENTITIES", StringComparison.OrdinalIgnoreCase))
                {
                    inEntities = true;
                    continue;
                }
                if (inEntities && code == "0" && val.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
                    break;

                if (!inEntities || code != "0") continue;

                string entityType = val.ToUpperInvariant();
                if (entityType == "LINE" || entityType == "LWPOLYLINE" || entityType == "CIRCLE" || entityType == "ARC" || entityType == "ELLIPSE")
                {
                    var pairs = new List<(int code, string val)>();
                    while (i + 1 < lines.Length)
                    {
                        string nextCode = lines[i].Trim();
                        string nextVal = lines[i + 1].Trim();
                        if (nextCode == "0") break;
                        if (int.TryParse(nextCode, out int c))
                            pairs.Add((c, nextVal));
                        i += 2;
                    }

                    switch (entityType)
                    {
                        case "LINE":
                            ParseLine(pairs, result);
                            break;
                        case "LWPOLYLINE":
                            ParseLwPolyline(pairs, result);
                            break;
                        case "CIRCLE":
                            ParseCircle(pairs, result);
                            break;
                        case "ARC":
                            ParseArc(pairs, result);
                            break;
                        case "ELLIPSE":
                            ParseEllipse(pairs, result);
                            break;
                    }
                }
                else if (entityType == "POLYLINE")
                {
                    bool closed = false;
                    var pts = new List<Pt>();
                    while (i + 1 < lines.Length)
                    {
                        string c = lines[i].Trim();
                        string v = lines[i + 1].Trim();
                        i += 2;
                        if (c == "70" && int.TryParse(v, out int flags))
                            closed = (flags & 1) != 0;
                        if (c == "0" && v.Equals("SEQEND", StringComparison.OrdinalIgnoreCase))
                            break;
                        if (c == "0" && v.Equals("VERTEX", StringComparison.OrdinalIgnoreCase))
                        {
                            double vx = 0, vy = 0;
                            while (i + 1 < lines.Length && lines[i].Trim() != "0")
                            {
                                string vc = lines[i].Trim();
                                string vv = lines[i + 1].Trim();
                                i += 2;
                                if (vc == "10") vx = ParseDouble(vv);
                                else if (vc == "20") vy = ParseDouble(vv);
                            }
                            pts.Add(new Pt(vx, vy));
                        }
                    }
                    if (pts.Count >= 2)
                    {
                        if (closed) pts.Add(pts[0]);
                        result.Add(pts);
                    }
                }
            }

            return result;
        }

        private static void ParseLine(List<(int code, string val)> pairs, List<List<Pt>> result)
        {
            double x1 = 0, y1 = 0, x2 = 0, y2 = 0;
            foreach (var (c, v) in pairs)
            {
                if (c == 10) x1 = ParseDouble(v);
                else if (c == 20) y1 = ParseDouble(v);
                else if (c == 11) x2 = ParseDouble(v);
                else if (c == 21) y2 = ParseDouble(v);
            }
            result.Add(new List<Pt> { new Pt(x1, y1), new Pt(x2, y2) });
        }

        private static void ParseLwPolyline(List<(int code, string val)> pairs, List<List<Pt>> result)
        {
            bool closed = false;
            var pts = new List<Pt>();
            double? curX = null;

            foreach (var (c, v) in pairs)
            {
                if (c == 70 && int.TryParse(v, out int flags))
                    closed = (flags & 1) != 0;
                else if (c == 10)
                    curX = ParseDouble(v);
                else if (c == 20 && curX.HasValue)
                {
                    pts.Add(new Pt(curX.Value, ParseDouble(v)));
                    curX = null;
                }
            }

            if (pts.Count >= 2)
            {
                if (closed) pts.Add(pts[0]);
                result.Add(pts);
            }
        }

        private static void ParseCircle(List<(int code, string val)> pairs, List<List<Pt>> result)
        {
            double cx = 0, cy = 0, r = 0;
            foreach (var (c, v) in pairs)
            {
                if (c == 10) cx = ParseDouble(v);
                else if (c == 20) cy = ParseDouble(v);
                else if (c == 40) r = ParseDouble(v);
            }
            if (r <= 0) return;

            int segs = Math.Clamp((int)(2 * Math.PI * r / 0.5), 24, 180);
            var pts = new List<Pt>(segs + 1);
            for (int k = 0; k <= segs; k++)
            {
                double a = 2.0 * Math.PI * k / segs;
                pts.Add(new Pt(cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
            result.Add(pts);
        }

        private static void ParseArc(List<(int code, string val)> pairs, List<List<Pt>> result)
        {
            double cx = 0, cy = 0, r = 0, a1 = 0, a2 = 360;
            foreach (var (c, v) in pairs)
            {
                if (c == 10) cx = ParseDouble(v);
                else if (c == 20) cy = ParseDouble(v);
                else if (c == 40) r = ParseDouble(v);
                else if (c == 50) a1 = ParseDouble(v);
                else if (c == 51) a2 = ParseDouble(v);
            }
            if (r <= 0) return;
            while (a2 <= a1) a2 += 360.0;

            double spanRad = (a2 - a1) * Math.PI / 180.0;
            int segs = Math.Clamp((int)(spanRad * r / 0.5), 8, 120);
            var pts = new List<Pt>(segs + 1);
            for (int k = 0; k <= segs; k++)
            {
                double a = (a1 + (a2 - a1) * k / segs) * Math.PI / 180.0;
                pts.Add(new Pt(cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
            result.Add(pts);
        }

        private static void ParseEllipse(List<(int code, string val)> pairs, List<List<Pt>> result)
        {
            double cx = 0, cy = 0, mx = 1, my = 0, ratio = 1, p1 = 0, p2 = 2 * Math.PI;
            foreach (var (c, v) in pairs)
            {
                if (c == 10) cx = ParseDouble(v);
                else if (c == 20) cy = ParseDouble(v);
                else if (c == 11) mx = ParseDouble(v);
                else if (c == 21) my = ParseDouble(v);
                else if (c == 40) ratio = ParseDouble(v);
                else if (c == 41) p1 = ParseDouble(v);
                else if (c == 42) p2 = ParseDouble(v);
            }

            double a = Math.Sqrt(mx * mx + my * my);
            double b = a * ratio;
            double rot = Math.Atan2(my, mx);
            if (p2 <= p1) p2 += 2 * Math.PI;

            int segs = 72;
            var pts = new List<Pt>(segs + 1);
            for (int k = 0; k <= segs; k++)
            {
                double t = p1 + (p2 - p1) * k / segs;
                double lx = a * Math.Cos(t);
                double ly = b * Math.Sin(t);
                double wx = cx + lx * Math.Cos(rot) - ly * Math.Sin(rot);
                double wy = cy + lx * Math.Sin(rot) + ly * Math.Cos(rot);
                pts.Add(new Pt(wx, wy));
            }
            result.Add(pts);
        }

        private static double ParseDouble(string s)
            => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0.0;
    }
}
