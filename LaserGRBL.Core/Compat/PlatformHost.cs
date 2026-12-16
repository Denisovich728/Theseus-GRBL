// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LaserGRBL
{
    /// <summary>
    /// Platform UI bridge implemented by the Avalonia frontend so GrblCore
    /// can dispatch events, open file dialogs, and show notifications without WinForms.
    /// </summary>
    public interface IPlatformUi
    {
        void InvokeOnUi(Action action);
        bool InvokeRequired { get; }
        void ShowMessage(string message, string title, bool isError = false);
        bool Confirm(string message, string title);
        string ShowOpenFileDialog(string title, string filter, string initialDirectory = null);
        string ShowSaveFileDialog(string title, string filter, string defaultFileName = null);
        bool ShowRasterImportDialog(GrblCore core, string filename, bool append, string originalSvgPath = null);
        bool ShowSvgImportDialog(GrblCore core, string filename, bool append);
        void OpenUrl(string url);
        void PlaySound(string wavPath);
    }

    public static class PlatformHost
    {
        public static IPlatformUi UI { get; set; }

        public static void InvokeOnUi(Action action)
        {
            if (UI != null)
                UI.InvokeOnUi(action);
            else
                action?.Invoke();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint QueryDosDeviceW(string lpDeviceName, char[] lpTargetPath, int ucchMax);

        public static string[] GetSerialPortNames()
        {
            var ports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in System.IO.Ports.SerialPort.GetPortNames())
                {
                    if (!string.IsNullOrWhiteSpace(p))
                        ports.Add(p.Trim());
                }
            }
            catch { }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // Layer 2: Win32 kernel QueryDosDeviceW
                try
                {
                    int bufSize = 65536;
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        var buf = new char[bufSize];
                        uint len = QueryDosDeviceW(null, buf, buf.Length);
                        if (len == 0)
                        {
                            if (Marshal.GetLastWin32Error() == 122) // ERROR_INSUFFICIENT_BUFFER
                            {
                                bufSize *= 2;
                                continue;
                            }
                            break;
                        }
                        string raw = new string(buf, 0, (int)len);
                        foreach (var dev in raw.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (dev.StartsWith("COM", StringComparison.OrdinalIgnoreCase) &&
                                dev.Length > 3 &&
                                int.TryParse(dev.AsSpan(3), out _))
                            {
                                ports.Add(dev.ToUpperInvariant());
                            }
                        }
                        break;
                    }
                }
                catch { }

                // Layer 3: Windows Registry HKLM\HARDWARE\DEVICEMAP\SERIALCOMM
                try
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM", false);
                    if (key != null)
                    {
                        foreach (var valueName in key.GetValueNames())
                        {
                            if (key.GetValue(valueName) is string val && !string.IsNullOrWhiteSpace(val))
                                ports.Add(val.Trim().ToUpperInvariant());
                        }
                    }
                }
                catch { }
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                try
                {
                    if (Directory.Exists("/dev"))
                    {
                        foreach (var pattern in new[] { "ttyUSB*", "ttyACM*", "ttyAMA*", "rfcomm*" })
                        {
                            foreach (var dev in Directory.GetFiles("/dev", pattern))
                                ports.Add(dev);
                        }
                    }
                }
                catch { }
            }

            var list = ports.ToList();
            list.Sort((a, b) =>
            {
                int aNum = 0, bNum = 0;
                bool aCom = a.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && int.TryParse(a.AsSpan(3), out aNum);
                bool bCom = b.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && int.TryParse(b.AsSpan(3), out bNum);
                if (aCom && bCom) return aNum.CompareTo(bNum);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
            return list.ToArray();
        }

        public static void OpenUrl(string url)
        {
            if (UI != null)
            {
                UI.OpenUrl(url);
                return;
            }
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
            }
            catch { }
        }
    }

    public static class Program
    {
        public static Version CurrentVersion { get; } =
            System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0, 0);
        public static string ApplicationName => "LaserGRBL";
    }
}
