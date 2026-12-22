// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LaserGRBL.LinuxTools
{
    /// <summary>
    /// Generates multi-stage progressive deceleration (soft-landing) G-code moves
    /// so returning to (0,0), corners, or bed edges never slams into frame stops.
    /// </summary>
    public static class SoftLandingMotion
    {
        public const double DefaultBrakeZoneMm = 25.0;
        public const double DefaultFinalZoneMm = 6.0;
        public const int DefaultCruiseFeed = 2400;
        public const int DefaultApproachFeed = 750;
        public const int DefaultFinalFeed = 220;

        private static readonly Regex RegexX = new Regex(@"(?<![A-Z])X([+-]?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegexY = new Regex(@"(?<![A-Z])Y([+-]?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Builds a 1-to-3-stage G1 deceleration trajectory from (curX, curY) to (targetX, targetY).
        /// </summary>
        public static List<string> BuildSoftMoveCommands(
            double curX,
            double curY,
            double targetX,
            double targetY,
            MachineBedConfig bed = null,
            double brakeZoneMm = DefaultBrakeZoneMm,
            double finalZoneMm = DefaultFinalZoneMm,
            int cruiseFeed = DefaultCruiseFeed,
            int approachFeed = DefaultApproachFeed,
            int finalFeed = DefaultFinalFeed)
        {
            if (bed != null && bed.EnforceSoftLimits)
            {
                var (cx, cy, _) = bed.ClampPoint((float)targetX, (float)targetY);
                targetX = cx;
                targetY = cy;
            }

            var cmds = new List<string>(5) { "M5 S0", "G90" };
            double dx = targetX - curX;
            double dy = targetY - curY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 0.05)
                return cmds;

            var inv = CultureInfo.InvariantCulture;
            double ux = dx / dist;
            double uy = dy / dist;

            if (dist > brakeZoneMm)
            {
                double p1x = targetX - ux * brakeZoneMm;
                double p1y = targetY - uy * brakeZoneMm;
                cmds.Add($"G1 X{p1x.ToString("0.###", inv)} Y{p1y.ToString("0.###", inv)} F{cruiseFeed}");
            }

            if (dist > finalZoneMm)
            {
                double p2x = targetX - ux * finalZoneMm;
                double p2y = targetY - uy * finalZoneMm;
                cmds.Add($"G1 X{p2x.ToString("0.###", inv)} Y{p2y.ToString("0.###", inv)} F{approachFeed}");
            }

            cmds.Add($"G1 X{targetX.ToString("0.###", inv)} Y{targetY.ToString("0.###", inv)} F{finalFeed}");
            return cmds;
        }

        /// <summary>
        /// Scans G-code lines backwards to find the last absolute X/Y position and builds a soft return to (0,0).
        /// </summary>
        public static List<string> BuildSoftReturnToOriginForGCode(
            IReadOnlyList<string> programLines,
            double fallbackX = 50.0,
            double fallbackY = 50.0)
        {
            double lastX = fallbackX;
            double lastY = fallbackY;
            bool foundX = false;
            bool foundY = false;

            if (programLines != null)
            {
                for (int i = programLines.Count - 1; i >= 0; i--)
                {
                    string line = programLines[i];
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith(";") || trimmed.StartsWith("(")) continue;

                    string upper = trimmed.ToUpperInvariant();
                    if (upper.Contains("G91"))
                        break;

                    if (!foundX)
                    {
                        var mx = RegexX.Match(trimmed);
                        if (mx.Success && double.TryParse(mx.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
                        {
                            lastX = x;
                            foundX = true;
                        }
                    }

                    if (!foundY)
                    {
                        var my = RegexY.Match(trimmed);
                        if (my.Success && double.TryParse(my.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                        {
                            lastY = y;
                            foundY = true;
                        }
                    }

                    if (foundX && foundY)
                        break;
                }
            }

            return BuildSoftMoveCommands(lastX, lastY, 0.0, 0.0);
        }

        /// <summary>
        /// Caps manual jog speed as the head approaches a bed wall or corner so it brakes smoothly.
        /// </summary>
        public static float ComputeEdgeAwareJogSpeed(
            float curX,
            float curY,
            float targetX,
            float targetY,
            float requestedSpeed,
            MachineBedConfig bed)
        {
            if (bed == null || !bed.EnforceSoftLimits)
                return requestedSpeed;

            float minDist = float.MaxValue;
            if (targetX < curX - 0.01f)
                minDist = Math.Min(minDist, Math.Max(0f, targetX - bed.MinX));
            else if (targetX > curX + 0.01f)
                minDist = Math.Min(minDist, Math.Max(0f, bed.MaxX - targetX));

            if (targetY < curY - 0.01f)
                minDist = Math.Min(minDist, Math.Max(0f, targetY - bed.MinY));
            else if (targetY > curY + 0.01f)
                minDist = Math.Min(minDist, Math.Max(0f, bed.MaxY - targetY));

            if (minDist == float.MaxValue || minDist > 25.0f)
                return requestedSpeed;

            if (minDist <= 6.0f)
                return Math.Min(requestedSpeed, 300f);

            float t = (minDist - 6.0f) / 19.0f;
            float maxAllowed = 300f + t * (Math.Min(requestedSpeed, 900f) - 300f);
            return Math.Min(requestedSpeed, maxAllowed);
        }
    }
}
