// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace WinSetupBuilder
{
    internal static class Program
    {
        private const uint MB_OK = 0x00000000;
        private const uint MB_YESNO = 0x00000004;
        private const uint MB_ICONERROR = 0x00000010;
        private const uint MB_ICONQUESTION = 0x00000020;
        private const uint MB_ICONINFORMATION = 0x00000040;
        private const int IDYES = 6;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        private static string GetMeta(string key, string fallback)
        {
            var attrs = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>();
            return attrs.FirstOrDefault(a => a.Key == key)?.Value ?? fallback;
        }

        [STAThread]
        private static int Main()
        {
            string appTitle = GetMeta("AppTitle", "App");
            string installDirName = GetMeta("InstallDirName", "App");
            string mainExeName = GetMeta("MainExeName", "App.exe");
            string publisher = GetMeta("Publisher", "Felipe Denis C.");
            string appVersion = GetMeta("AppVersion", "1.0.0");
            string regKeyName = GetMeta("RegKeyName", "App");

            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string installDir = Path.Combine(programFiles, installDirName);
            string mainExePath = Path.Combine(installDir, mainExeName);

            int confirm = MessageBoxW(
                IntPtr.Zero,
                $"¿Deseas instalar {appTitle} v{appVersion} en:\n{installDir}\n\nSe crearán accesos directos en el Menú Inicio y Escritorio.",
                $"Instalador — {appTitle}",
                MB_YESNO | MB_ICONQUESTION);

            if (confirm != IDYES)
                return 0;

            try
            {
                Directory.CreateDirectory(installDir);

                using (Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                {
                    if (resStream == null)
                        throw new InvalidOperationException("No se encontró payload.zip embebido.");
                    using var archive = new ZipArchive(resStream, ZipArchiveMode.Read);
                    foreach (var entry in archive.Entries)
                    {
                        string relPath = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string destPath = Path.GetFullPath(Path.Combine(installDir, relPath));
                        if (!destPath.StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            Directory.CreateDirectory(destPath);
                            continue;
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                        entry.ExtractToFile(destPath, overwrite: true);
                    }
                }

                string uninstallCmd = Path.Combine(installDir, "Uninstall.cmd");
                string startMenuLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                    $"{appTitle}.lnk");
                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    $"{appTitle}.lnk");

                File.WriteAllText(uninstallCmd,
$@"@echo off
del /f /q ""{desktopLnk}"" 2>nul
del /f /q ""{startMenuLnk}"" 2>nul
reg delete ""HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{regKeyName}"" /f 2>nul
start """" /b cmd /c ""timeout /t 2 /nobreak >nul & rmdir /s /q """"{installDir}""""""
");

                CreateShortcut(startMenuLnk, mainExePath, installDir, appTitle);
                CreateShortcut(desktopLnk, mainExePath, installDir, appTitle);

                RegisterUninstall(regKeyName, appTitle, appVersion, publisher, installDir, mainExePath, uninstallCmd);

                int launch = MessageBoxW(
                    IntPtr.Zero,
                    $"¡{appTitle} se instaló correctamente en:\n{installDir}\n\n¿Deseas abrirlo ahora?",
                    $"Instalación Completa — {appTitle}",
                    MB_YESNO | MB_ICONINFORMATION);

                if (launch == IDYES && File.Exists(mainExePath))
                {
                    Process.Start(new ProcessStartInfo(mainExePath)
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    });
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBoxW(
                    IntPtr.Zero,
                    $"Error durante la instalación:\n{ex.Message}",
                    $"Error — {appTitle}",
                    MB_OK | MB_ICONERROR);
                return 1;
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string workDir, string description)
        {
            string ps = $@"$s=(New-Object -ComObject WScript.Shell).CreateShortcut('{lnkPath.Replace("'", "''")}');$s.TargetPath='{targetExe.Replace("'", "''")}';$s.WorkingDirectory='{workDir.Replace("'", "''")}';$s.IconLocation='{targetExe.Replace("'", "''")},0';$s.Description='{description.Replace("'", "''")}';$s.Save()";
            RunHidden("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{ps}\"");
        }

        private static void RegisterUninstall(string keyName, string displayName, string version, string publisher, string installDir, string iconPath, string uninstallCmd)
        {
            string regPath = $@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{keyName}";
            RunHidden("reg.exe", $@"add ""{regPath}"" /v DisplayName /t REG_SZ /d ""{displayName}"" /f");
            RunHidden("reg.exe", $@"add ""{regPath}"" /v DisplayVersion /t REG_SZ /d ""{version}"" /f");
            RunHidden("reg.exe", $@"add ""{regPath}"" /v Publisher /t REG_SZ /d ""{publisher}"" /f");
            RunHidden("reg.exe", $@"add ""{regPath}"" /v InstallLocation /t REG_SZ /d ""{installDir}"" /f");
            RunHidden("reg.exe", $@"add ""{regPath}"" /v DisplayIcon /t REG_SZ /d ""{iconPath}"" /f");
            RunHidden("reg.exe", $@"add ""{regPath}"" /v UninstallString /t REG_SZ /d ""\""{uninstallCmd}\"""" /f");
        }

        private static void RunHidden(string fileName, string arguments)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(fileName, arguments)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                p?.WaitForExit(10000);
            }
            catch { }
        }
    }
}
