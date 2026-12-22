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
using System.Text.RegularExpressions;

namespace LaserGRBL.LinuxTools
{
    /// <summary>
    /// Post-processing utilities for loaded GRBL programs:
    /// - Step & Repeat (Grid Array: Cols x Rows with X/Y spacing)
    /// - Multi-pass duplication (for cutting through thicker materials)
    /// - Re-centering / Translating design to (0,0), center (0,0), or bed center
    /// - Direct export to .nc/.gcode file
    /// </summary>
    public static class GCodeTransform
    {
        public enum PlacementMode
        {
            BottomLeftAtZero,
            CenterAtZero,
            CenterOnBed,
            ManualOffset
        }

        private static readonly Regex CoordRegex = new Regex(@"(?<axis>[XY])(?<val>[-+]?\d*\.?\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ArcOffsetRegex = new Regex(@"(?<axis>[IJ])(?<val>[-+]?\d*\.?\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Duplicates the current GrblFile into a cols x rows array with gapX/gapY spacing,
        /// and optionally repeats each item for multi-pass cutting.
        /// Loads the result into a temporary .nc file and reloads it into GrblCore.LoadedFile.
        /// </summary>
        public static List<string> BuildArrayAndPasses(GrblFile source, int cols, int rows, float gapX, float gapY, int extraPasses = 1, float zStepPerPass = 0f, int restEveryCopies = 0, int restSeconds = 0)
        {
            var output = new List<string>();
            if (source == null || source.Count == 0)
                return output;

            cols = Math.Max(1, cols);
            rows = Math.Max(1, rows);
            extraPasses = Math.Max(1, extraPasses);

            double width = 0, height = 0;
            if (source.Range.DrawingRange.ValidRange)
            {
                width = (double)(source.Range.DrawingRange.X.Max - source.Range.DrawingRange.X.Min);
                height = (double)(source.Range.DrawingRange.Y.Max - source.Range.DrawingRange.Y.Min);
            }

            var rawLines = new List<string>(source.Count);
            foreach (GrblCommand cmd in source)
                rawLines.Add(cmd.Command);

            var inv = CultureInfo.InvariantCulture;
            output.Add("G90");
            output.Add("G21");

            int copyIndex = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    copyIndex++;
                    double dx = c * (width + gapX);
                    double dy = r * (height + gapY);

                    if (cols > 1 || rows > 1)
                        output.Add($"; Copy #{copyIndex} (Col {c + 1}, Row {r + 1}) Offset X={dx.ToString("0.###", inv)} Y={dy.ToString("0.###", inv)}");

                    for (int pass = 0; pass < extraPasses; pass++)
                    {
                        if (extraPasses > 1)
                            output.Add($"; Pass {pass + 1}/{extraPasses}");

                        if (pass > 0 && Math.Abs(zStepPerPass) > 0.0001f)
                        {
                            output.Add("G91");
                            output.Add($"G0 Z{(-Math.Abs(zStepPerPass)).ToString("0.###", inv)}");
                            output.Add("G90");
                        }

                        bool isRelative = false;
                        foreach (string line in rawLines)
                        {
                            string upper = line.ToUpperInvariant();
                            if (upper.Contains("G91")) isRelative = true;
                            else if (upper.Contains("G90")) isRelative = false;

                            if (!isRelative && (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6))
                                output.Add(OffsetLine(line, dx, dy));
                            else
                                output.Add(line);
                        }
                        output.Add("M5 S0");
                    }

                    if (restEveryCopies > 0 && restSeconds > 0 && copyIndex < cols * rows && (copyIndex % restEveryCopies == 0))
                    {
                        output.Add("M5 S0");
                        output.Add($"; Descanso de enfriamiento tras pieza #{copyIndex} ({restSeconds}s)");
                        int chunks = restSeconds / 5;
                        int rem = restSeconds % 5;
                        for (int k = 0; k < chunks; k++)
                            output.Add("G4 P5");
                        if (rem > 0)
                            output.Add($"G4 P{rem}");
                    }
                }
            }

            output.AddRange(SoftLandingMotion.BuildSoftReturnToOriginForGCode(output));
            return output;
        }

        /// <summary>
        /// Translates all absolute X/Y coordinates in the loaded GrblFile by (dx, dy).
        /// Useful for centering the design on (0,0), moving bottom-left to (0,0), or centering on bed.
        /// </summary>
        public static List<string> TranslateProgram(GrblFile source, double dx, double dy)
        {
            var output = new List<string>();
            if (source == null || source.Count == 0)
                return output;

            bool isRelative = false;
            foreach (GrblCommand cmd in source)
            {
                string line = cmd.Command;
                string upper = line.ToUpperInvariant();
                if (upper.Contains("G91")) isRelative = true;
                else if (upper.Contains("G90")) isRelative = false;

                output.Add(!isRelative ? OffsetLine(line, dx, dy) : line);
            }
            return output;
        }

        public static void LoadGCodeLinesIntoCore(GrblCore core, IEnumerable<string> lines, string virtualFileName = "generated.nc")
        {
            string tmpPath = Path.Combine(GrblCore.TempPath, virtualFileName);
            File.WriteAllLines(tmpPath, lines, Encoding.UTF8);
            LoadFileSync(core.LoadedFile, tmpPath);
        }

        public static void LoadFileSync(GrblFile file, string path, int timeoutMs = 15000)
        {
            using var done = new System.Threading.ManualResetEventSlim(false);
            void Handler(long elapsed, string f) => done.Set();
            file.OnFileLoaded += Handler;
            try
            {
                file.LoadFile(path, false);
                done.Wait(timeoutMs);
            }
            finally
            {
                file.OnFileLoaded -= Handler;
            }
        }

        public static void ExportGCodeToFile(GrblFile file, string outputPath)
        {
            if (file == null || string.IsNullOrWhiteSpace(outputPath)) return;
            using var sw = new StreamWriter(outputPath, false, Encoding.UTF8);
            foreach (GrblCommand cmd in file)
                sw.WriteLine(cmd.Command);
        }

        private static string OffsetLine(string line, double dx, double dy)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(";") || line.TrimStart().StartsWith("("))
                return line;

            var inv = CultureInfo.InvariantCulture;
            return CoordRegex.Replace(line, m =>
            {
                char axis = char.ToUpperInvariant(m.Groups["axis"].Value[0]);
                if (!double.TryParse(m.Groups["val"].Value, NumberStyles.Float, inv, out double v))
                    return m.Value;

                double nv = axis == 'X' ? v + dx : v + dy;
                return $"{axis}{nv.ToString("0.###", inv)}";
            });
        }

        /// <summary>
        /// Scales the loaded GrblFile to exact targetWidth x targetHeight (mm), anchored at (0,0).
        /// When uniformAspect is true, uses uniform scale min(sx, sy) so shapes never distort.
        /// </summary>
        public static List<string> ScaleToSize(GrblFile source, double targetWidth, double targetHeight, bool uniformAspect = false)
        {
            var output = new List<string>();
            if (source == null || source.Count == 0 || !source.Range.DrawingRange.ValidRange)
                return output;

            var r = source.Range.DrawingRange;
            double minX = (double)r.X.Min;
            double minY = (double)r.Y.Min;
            double curW = (double)(r.X.Max - r.X.Min);
            double curH = (double)(r.Y.Max - r.Y.Min);
            double sx = curW > 1e-4 ? targetWidth / curW : 1.0;
            double sy = curH > 1e-4 ? targetHeight / curH : 1.0;
            if (uniformAspect)
            {
                double s = Math.Min(sx, sy);
                sx = s;
                sy = s;
            }

            var inv = CultureInfo.InvariantCulture;
            bool isRelative = false;

            foreach (GrblCommand cmd in source)
            {
                string line = cmd.Command;
                string upper = line.ToUpperInvariant();
                if (upper.Contains("G91")) isRelative = true;
                else if (upper.Contains("G90")) isRelative = false;

                if (!isRelative && !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith(";") && !line.TrimStart().StartsWith("("))
                {
                    string scaled = CoordRegex.Replace(line, m =>
                    {
                        char axis = char.ToUpperInvariant(m.Groups["axis"].Value[0]);
                        if (!double.TryParse(m.Groups["val"].Value, NumberStyles.Float, inv, out double v))
                            return m.Value;
                        double nv = axis == 'X' ? (v - minX) * sx : (v - minY) * sy;
                        return $"{axis}{nv.ToString("0.###", inv)}";
                    });

                    scaled = ArcOffsetRegex.Replace(scaled, m =>
                    {
                        char axis = char.ToUpperInvariant(m.Groups["axis"].Value[0]);
                        if (!double.TryParse(m.Groups["val"].Value, NumberStyles.Float, inv, out double v))
                            return m.Value;
                        double nv = axis == 'I' ? v * sx : v * sy;
                        return $"{axis}{nv.ToString("0.###", inv)}";
                    });

                    output.Add(scaled);
                }
                else
                {
                    output.Add(line);
                }
            }
            return output;
        }

        private static readonly Regex ArcCmdRegex = new Regex(@"\bG0?(?<code >2|3)\b".Replace(" ", ""), RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Rotates (0/90/180/270 deg CW) and/or flips (H/V) the loaded GrblFile around its bounding-box center
        /// without rasterizing or distorting pure vector geometry.
        /// </summary>
        public static List<string> TransformGeometry(GrblFile source, int rotationDegreesCW, bool flipH, bool flipV)
        {
            int rot = ((rotationDegreesCW % 360) + 360) % 360;
            if ((rot == 0 && !flipH && !flipV) || source == null || source.Count == 0 || !source.Range.DrawingRange.ValidRange)
                return new List<string>();

            var r = source.Range.DrawingRange;
            double cx = ((double)r.X.Min + (double)r.X.Max) / 2.0;
            double cy = ((double)r.Y.Min + (double)r.Y.Max) / 2.0;

            var output = new List<string>(source.Count);
            var inv = CultureInfo.InvariantCulture;
            bool isRelative = false;
            double curX = 0.0, curY = 0.0;
            bool swapArcDir = flipH ^ flipV;

            (double tx, double ty) TransformVec(double dx, double dy)
            {
                double rx = dx, ry = dy;
                switch (rot)
                {
                    case 90:
                        rx = dy;
                        ry = -dx;
                        break;
                    case 180:
                        rx = -dx;
                        ry = -dy;
                        break;
                    case 270:
                        rx = -dy;
                        ry = dx;
                        break;
                }
                if (flipH) rx = -rx;
                if (flipV) ry = -ry;
                return (rx, ry);
            }

            foreach (GrblCommand cmd in source)
            {
                string line = cmd.Command;
                string trimmed = line.TrimStart();
                string upper = line.ToUpperInvariant();
                if (upper.Contains("G91")) isRelative = true;
                else if (upper.Contains("G90")) isRelative = false;

                if (isRelative || string.IsNullOrWhiteSpace(line) || trimmed.StartsWith(";") || trimmed.StartsWith("("))
                {
                    output.Add(line);
                    continue;
                }

                var xyMatches = CoordRegex.Matches(line);
                if (xyMatches.Count > 0)
                {
                    foreach (Match m in xyMatches)
                    {
                        char axis = char.ToUpperInvariant(m.Groups["axis"].Value[0]);
                        if (double.TryParse(m.Groups["val"].Value, NumberStyles.Float, inv, out double v))
                        {
                            if (axis == 'X') curX = v;
                            else if (axis == 'Y') curY = v;
                        }
                    }

                    var (dx, dy) = TransformVec(curX - cx, curY - cy);
                    double nx = cx + dx;
                    double ny = cy + dy;

                    bool inserted = false;
                    line = CoordRegex.Replace(line, _ =>
                    {
                        if (inserted) return string.Empty;
                        inserted = true;
                        return $"X{nx.ToString("0.###", inv)} Y{ny.ToString("0.###", inv)}";
                    });
                }

                var ijMatches = ArcOffsetRegex.Matches(line);
                if (ijMatches.Count > 0)
                {
                    double origI = 0.0, origJ = 0.0;
                    foreach (Match m in ijMatches)
                    {
                        char axis = char.ToUpperInvariant(m.Groups["axis"].Value[0]);
                        if (double.TryParse(m.Groups["val"].Value, NumberStyles.Float, inv, out double v))
                        {
                            if (axis == 'I') origI = v;
                            else if (axis == 'J') origJ = v;
                        }
                    }

                    var (ni, nj) = TransformVec(origI, origJ);
                    bool inserted = false;
                    line = ArcOffsetRegex.Replace(line, _ =>
                    {
                        if (inserted) return string.Empty;
                        inserted = true;
                        return $"I{ni.ToString("0.###", inv)} J{nj.ToString("0.###", inv)}";
                    });
                }

                if (swapArcDir)
                {
                    line = ArcCmdRegex.Replace(line, m => m.Groups["code"].Value == "2" ? "G3" : "G2");
                }

                line = Regex.Replace(line, @"\s{2,}", " ").Trim();
                output.Add(line);
            }

            return output;
        }

        /// <summary>
        /// Places the loaded GrblFile according to PlacementMode (bottom-left at 0,0, centered at 0,0, centered on bed, or manual offset).
        /// </summary>
        public static List<string> ApplyPlacement(GrblFile source, PlacementMode mode, double manualOffsetX, double manualOffsetY, MachineBedConfig bed)
        {
            if (source == null || !source.Range.DrawingRange.ValidRange)
                return new List<string>();

            var r = source.Range.DrawingRange;
            double dx = 0, dy = 0;

            switch (mode)
            {
                case PlacementMode.BottomLeftAtZero:
                    dx = -(double)r.X.Min;
                    dy = -(double)r.Y.Min;
                    break;
                case PlacementMode.CenterAtZero:
                    dx = -(double)(r.X.Min + r.X.Max) / 2.0;
                    dy = -(double)(r.Y.Min + r.Y.Max) / 2.0;
                    break;
                case PlacementMode.CenterOnBed:
                    double bx = bed?.CenterX ?? 200.0;
                    double by = bed?.CenterY ?? 200.0;
                    dx = bx - (double)(r.X.Min + r.X.Max) / 2.0;
                    dy = by - (double)(r.Y.Min + r.Y.Max) / 2.0;
                    break;
                case PlacementMode.ManualOffset:
                    dx = manualOffsetX - (double)r.X.Min;
                    dy = manualOffsetY - (double)r.Y.Min;
                    break;
            }

            return TranslateProgram(source, dx, dy);
        }

        /// <summary>
        /// Generates dry-run / low-power guide commands that trace the actual figure contours in the loaded GrblFile.
        /// </summary>
        public static List<string> BuildOutlineTraceCommands(GrblFile source, bool useGuideLaser, int guidePower = 5, int feedRate = 1800, int maxSegments = 500)
        {
            var result = new List<string>();
            if (source == null || source.Count == 0)
                return result;

            var polylines = new List<List<(double x, double y)>>();
            List<(double x, double y)> currentPoly = null;
            var spb = new GrblCommand.StatePositionBuilder();
            int totalSegs = 0;

            foreach (GrblCommand cmd in source)
            {
                if (cmd.Command.TrimStart().StartsWith("; Pass 2/", StringComparison.OrdinalIgnoreCase))
                    break;

                try
                {
                    cmd.BuildHelper();
                    spb.AnalyzeCommand(cmd, false);

                    if (spb.TrueMovement())
                    {
                        if (spb.LaserBurning)
                        {
                            double x1 = (double)spb.X.Previous;
                            double y1 = (double)spb.Y.Previous;
                            double x2 = (double)spb.X.Number;
                            double y2 = (double)spb.Y.Number;

                            if (currentPoly == null)
                            {
                                currentPoly = new List<(double, double)> { (x1, y1), (x2, y2) };
                                polylines.Add(currentPoly);
                            }
                            else
                            {
                                var last = currentPoly[currentPoly.Count - 1];
                                if (Math.Abs(last.x - x1) > 0.01 || Math.Abs(last.y - y1) > 0.01)
                                {
                                    currentPoly = new List<(double, double)> { (x1, y1), (x2, y2) };
                                    polylines.Add(currentPoly);
                                }
                                else
                                {
                                    currentPoly.Add((x2, y2));
                                }
                            }
                            totalSegs++;
                        }
                        else
                        {
                            currentPoly = null;
                        }
                    }
                }
                catch { }
                finally
                {
                    cmd.DeleteHelper();
                }
            }

            if (polylines.Count == 0)
                return result;

            int decimate = Math.Max(1, totalSegs / Math.Max(1, maxSegments));
            var inv = CultureInfo.InvariantCulture;

            result.Add("G90");
            result.Add("M5 S0");

            foreach (var poly in polylines)
            {
                if (poly.Count < 2) continue;
                result.Add($"G0 X{poly[0].x.ToString("0.###", inv)} Y{poly[0].y.ToString("0.###", inv)}");
                if (useGuideLaser)
                    result.Add($"M3 S{guidePower}");

                bool firstMove = true;
                for (int i = 1; i < poly.Count; i++)
                {
                    if (i < poly.Count - 1 && (i % decimate) != 0)
                        continue;

                    string f = firstMove ? $" F{feedRate}" : "";
                    result.Add($"G1 X{poly[i].x.ToString("0.###", inv)} Y{poly[i].y.ToString("0.###", inv)}{f}");
                    firstMove = false;
                }

                if (useGuideLaser)
                    result.Add("M5 S0");
            }

            result.Add("M5 S0");
            return result;
        }
    }
}
