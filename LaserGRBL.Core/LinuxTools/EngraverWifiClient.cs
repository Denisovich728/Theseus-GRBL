// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace LaserGRBL.LinuxTools
{
    public enum WifiBoardType
    {
        Esp3dMksDlc32,
        FluidNC,
        OrturGrblHal
    }

    /// <summary>
    /// Wi-Fi provisioning + autonomous SD upload/execution client for ESP3D (MKS DLC32),
    /// FluidNC, and Ortur/GrblHAL laser boards.
    /// </summary>
    public static class EngraverWifiClient
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        public static string DetectCurrentLinuxWifiSsid()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "nmcli",
                    Arguments = "-t -f active,ssid dev wifi",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return string.Empty;
                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(2000);

                foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("yes:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("sí:", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(line.IndexOf(':') + 1).Trim();
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        public static (string ssid, string password) DetectCurrentLinuxWifiCredentials()
        {
            string ssid = string.Empty;
            string password = string.Empty;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "nmcli",
                    Arguments = "dev wifi show-password",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.Environment["LC_ALL"] = "C";
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(2000);
                    foreach (var rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var line = rawLine.Trim();
                        if (line.StartsWith("SSID:", StringComparison.OrdinalIgnoreCase))
                            ssid = line.Substring(line.IndexOf(':') + 1).Trim();
                        else if (line.StartsWith("Password:", StringComparison.OrdinalIgnoreCase) ||
                                 line.StartsWith("Contraseña:", StringComparison.OrdinalIgnoreCase))
                            password = line.Substring(line.IndexOf(':') + 1).Trim();
                    }
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(ssid))
                ssid = DetectCurrentLinuxWifiSsid();

            return (ssid ?? string.Empty, password ?? string.Empty);
        }

        public static List<string> BuildWifiConnectCommands(WifiBoardType board, string ssid, string password)
        {
            var cmds = new List<string>();
            switch (board)
            {
                case WifiBoardType.Esp3dMksDlc32:
                    cmds.Add($"$Sta/SSID={ssid}");
                    cmds.Add($"$Sta/Password={password}");
                    cmds.Add("$Sta/IPMode=DHCP");
                    cmds.Add("[ESP110]STA");
                    cmds.Add("[ESP444]RESTART");
                    break;
                case WifiBoardType.FluidNC:
                    cmds.Add($"$Sta/SSID={ssid}");
                    cmds.Add($"$Sta/Password={password}");
                    cmds.Add("$WiFi/Mode=STA");
                    cmds.Add("$ESP444=RESTART");
                    break;
                case WifiBoardType.OrturGrblHal:
                    cmds.Add($"$74={ssid}");
                    cmds.Add($"$75={password}");
                    cmds.Add("$W");
                    break;
            }
            return cmds;
        }

        public static string BuildGetIpCommand(WifiBoardType board)
        {
            return board == WifiBoardType.OrturGrblHal ? "$I" : "[ESP111]";
        }

        public static string BuildSdRunCommand(WifiBoardType board, string remoteFileName)
        {
            string clean = (remoteFileName ?? "laser_job.nc").Trim();
            if (!clean.StartsWith("/")) clean = "/" + clean;
            return board == WifiBoardType.Esp3dMksDlc32
                ? $"[ESP220]{clean}"
                : $"$SD/Run={clean}";
        }

        public static string NormalizeBaseUrl(string hostIp)
        {
            string s = (hostIp ?? "").Trim();
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                s = "http://" + s;
            }
            return s.TrimEnd('/');
        }

        public static async Task<(bool ok, string status)> PingServerAsync(string hostIp)
        {
            try
            {
                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(4));
                string url = NormalizeBaseUrl(hostIp) + "/";
                using var resp = await Http.GetAsync(url, cts.Token);
                return (resp.IsSuccessStatusCode, $"HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase})");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static async Task<(bool ok, string message)> UploadGCodeToSdAsync(string hostIp, string remoteFileName, string gcodeContent)
        {
            try
            {
                string baseUrl = NormalizeBaseUrl(hostIp);
                string cleanName = (remoteFileName ?? "laser_job.nc").Trim().TrimStart('/');
                if (string.IsNullOrEmpty(cleanName)) cleanName = "laser_job.nc";

                using var form = new MultipartFormDataContent();
                form.Add(new StringContent("/"), "path");
                var bytes = Encoding.UTF8.GetBytes(gcodeContent ?? "");
                var fileContent = new ByteArrayContent(bytes);
                fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                form.Add(fileContent, "myfile", cleanName);

                using var resp = await Http.PostAsync($"{baseUrl}/upload", form);
                string body = await resp.Content.ReadAsStringAsync();
                if (resp.IsSuccessStatusCode)
                    return (true, $"Subido '{cleanName}' ({bytes.Length / 1024.0:0.1} KB) a SD.");

                return (false, $"HTTP {(int)resp.StatusCode}: {body}");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static async Task<(bool ok, string message)> StartSdJobHttpAsync(string hostIp, WifiBoardType board, string remoteFileName)
        {
            try
            {
                string baseUrl = NormalizeBaseUrl(hostIp);
                string cmd = BuildSdRunCommand(board, remoteFileName);
                string encoded = Uri.EscapeDataString(cmd);

                if (board == WifiBoardType.Esp3dMksDlc32)
                {
                    using var resp = await Http.GetAsync($"{baseUrl}/command?commandText={encoded}");
                    if (resp.IsSuccessStatusCode)
                        return (true, $"Ejecutando {cmd} en SD.");

                    using var resp2 = await Http.GetAsync($"{baseUrl}/command?plain={encoded}");
                    if (resp2.IsSuccessStatusCode)
                        return (true, $"Ejecutando {cmd} en SD.");

                    return (false, $"HTTP {(int)resp.StatusCode} al iniciar SD.");
                }
                else
                {
                    using var resp = await Http.GetAsync($"{baseUrl}/command?cmd={encoded}");
                    if (resp.IsSuccessStatusCode)
                        return (true, $"Ejecutando {cmd} en SD.");

                    return (false, $"HTTP {(int)resp.StatusCode} al iniciar SD.");
                }
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }
    }
}
