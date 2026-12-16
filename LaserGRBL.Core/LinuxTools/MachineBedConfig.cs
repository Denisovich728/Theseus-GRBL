// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Newtonsoft.Json;
using System;
using System.IO;

namespace LaserGRBL.LinuxTools
{
    public sealed class BedCornerPoint
    {
        public bool IsCaptured { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
    }

    /// <summary>
    /// Persistent absolute machine bed calibration (4 corners + computed walls, size & center).
    /// Saved to ~/.config/LaserGRBL/machine_bed.json.
    /// </summary>
    public sealed class MachineBedConfig
    {
        public BedCornerPoint BottomLeft { get; set; } = new BedCornerPoint();
        public BedCornerPoint BottomRight { get; set; } = new BedCornerPoint();
        public BedCornerPoint TopRight { get; set; } = new BedCornerPoint();
        public BedCornerPoint TopLeft { get; set; } = new BedCornerPoint();

        public float MinX { get; set; } = 0f;
        public float MaxX { get; set; } = 400f;
        public float MinY { get; set; } = 0f;
        public float MaxY { get; set; } = 400f;

        public float PullOffMm { get; set; } = 2.0f;
        public bool HasLimitSwitches { get; set; } = false;
        public bool EnforceSoftLimits { get; set; } = true;
        public DateTime LastCalibratedUtc { get; set; } = DateTime.MinValue;

        [JsonIgnore] public float Width => Math.Max(1f, MaxX - MinX);
        [JsonIgnore] public float Height => Math.Max(1f, MaxY - MinY);
        [JsonIgnore] public float CenterX => (MinX + MaxX) / 2f;
        [JsonIgnore] public float CenterY => (MinY + MaxY) / 2f;

        public (float x, float y, bool clamped) ClampPoint(float x, float y)
        {
            if (!EnforceSoftLimits)
                return (x, y, false);

            float cx = Math.Clamp(x, MinX, MaxX);
            float cy = Math.Clamp(y, MinY, MaxY);
            bool clamped = Math.Abs(cx - x) > 0.0001f || Math.Abs(cy - y) > 0.0001f;
            return (cx, cy, clamped);
        }

        public bool IsWithinBounds(float minX, float maxX, float minY, float maxY)
        {
            return minX >= MinX - 0.05f && maxX <= MaxX + 0.05f
                && minY >= MinY - 0.05f && maxY <= MaxY + 0.05f;
        }

        public (int maxCols, int maxRows) GetMaxArrayFit(double pieceW, double pieceH, double gapX, double gapY)
        {
            int maxCols = pieceW > 0.1
                ? Math.Max(1, (int)Math.Floor((Width + gapX + 0.05) / (pieceW + gapX)))
                : 1;
            int maxRows = pieceH > 0.1
                ? Math.Max(1, (int)Math.Floor((Height + gapY + 0.05) / (pieceH + gapY)))
                : 1;
            return (Math.Min(50, maxCols), Math.Min(50, maxRows));
        }

        public static string ConfigPath => Path.Combine(GrblCore.DataPath, "machine_bed.json");

        public void RecalculateFromCorners()
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            int count = 0;

            void Consider(BedCornerPoint pt)
            {
                if (pt == null || !pt.IsCaptured) return;
                count++;
                if (pt.X < minX) minX = pt.X;
                if (pt.X > maxX) maxX = pt.X;
                if (pt.Y < minY) minY = pt.Y;
                if (pt.Y > maxY) maxY = pt.Y;
            }

            Consider(BottomLeft);
            Consider(BottomRight);
            Consider(TopRight);
            Consider(TopLeft);

            if (count >= 2 && maxX > minX && maxY > minY)
            {
                MinX = minX;
                MaxX = maxX;
                MinY = minY;
                MaxY = maxY;
                LastCalibratedUtc = DateTime.UtcNow;
            }
        }

        public static MachineBedConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var cfg = JsonConvert.DeserializeObject<MachineBedConfig>(json);
                    if (cfg != null) return cfg;
                }
            }
            catch { }
            return new MachineBedConfig();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                var json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(ConfigPath, json);
            }
            catch { }
        }
    }
}
