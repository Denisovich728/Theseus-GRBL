// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Interactivity;
using LaserGRBL.LinuxTools;
using System;
using System.Text;

namespace LaserGRBL.Avalonia.Views
{
    public partial class WifiServerWindow : Window
    {
        private readonly GrblCore _core;

        public WifiServerWindow(GrblCore core)
        {
            InitializeComponent();
            _core = core;

            BoardTypeCombo.ItemsSource = new[]
            {
                "MKS DLC32 / ESP3D",
                "FluidNC",
                "Ortur / GrblHAL"
            };
            BoardTypeCombo.SelectedIndex = Settings.GetObject("Linux.WifiBoardType", 0);

            IpBox.Text = Settings.GetObject("Linux.EngraverWifiIp", "");
            DetectSsid(false);
        }

        private WifiBoardType SelectedBoard => BoardTypeCombo.SelectedIndex switch
        {
            1 => WifiBoardType.FluidNC,
            2 => WifiBoardType.OrturGrblHal,
            _ => WifiBoardType.Esp3dMksDlc32
        };

        private void DetectSsid(bool showStatus = false)
        {
            var (ssid, pwd) = EngraverWifiClient.DetectCurrentLinuxWifiCredentials();
            if (!string.IsNullOrWhiteSpace(ssid))
                SsidBox.Text = ssid;
            if (!string.IsNullOrWhiteSpace(pwd))
                PasswordBox.Text = pwd;

            if (showStatus)
            {
                if (!string.IsNullOrWhiteSpace(ssid) && !string.IsNullOrWhiteSpace(pwd))
                    StatusText.Text = $"✓ Detectado Wi-Fi '{ssid}' y su contraseña desde Linux.";
                else if (!string.IsNullOrWhiteSpace(ssid))
                    StatusText.Text = $"Detectado SSID '{ssid}' (escribe la contraseña manualmente).";
                else
                    StatusText.Text = "No se detectó una red Wi-Fi activa en Linux.";
            }
        }

        private void OnDetectSsid(object sender, RoutedEventArgs e) => DetectSsid(true);

        private async void OnConfigureWifi(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected)
            {
                StatusText.Text = "Conecta primero la grabadora por USB para enviar la configuración Wi-Fi.";
                return;
            }

            string ssid = SsidBox.Text?.Trim();
            string pwd = PasswordBox.Text ?? "";
            if (string.IsNullOrWhiteSpace(ssid))
            {
                StatusText.Text = "Escribe el nombre (SSID) de tu red Wi-Fi.";
                return;
            }

            Settings.SetObject("Linux.WifiBoardType", BoardTypeCombo.SelectedIndex);
            var cmds = EngraverWifiClient.BuildWifiConnectCommands(SelectedBoard, ssid, pwd);

            ConfigureWifiBtn.IsEnabled = false;
            try
            {
                StatusText.Text = $"Enviando credenciales Wi-Fi para '{ssid}' (esperando guardado en flash)...";
                foreach (var cmd in cmds)
                {
                    if (cmd.Contains("RESTART", StringComparison.OrdinalIgnoreCase))
                        await System.Threading.Tasks.Task.Delay(800);

                    _core.EnqueueCommand(new GrblCommand(cmd, 0, preservecase: true));
                    await System.Threading.Tasks.Task.Delay(400);
                }

                StatusText.Text = $"✓ Credenciales Wi-Fi enviadas para '{ssid}'. Espera unos segundos a que reinicie y pulsa 'Consultar IP'.";
            }
            finally
            {
                ConfigureWifiBtn.IsEnabled = true;
            }
        }

        private void OnScanEspWifi(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected)
            {
                StatusText.Text = "Conecta por USB para escanear redes desde la grabadora.";
                return;
            }
            _core.EnqueueCommand(new GrblCommand("[ESP410]", 0, preservecase: true));
            StatusText.Text = "Enviado [ESP410]. Revisa en la consola las redes 2.4 GHz que detecta tu MKS DLC32.";
        }

        private void OnQueryIp(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected)
            {
                StatusText.Text = "Conecta por USB para consultar la IP en consola.";
                return;
            }
            string cmd = EngraverWifiClient.BuildGetIpCommand(SelectedBoard);
            _core.EnqueueCommand(new GrblCommand(cmd, 0, preservecase: true));
            StatusText.Text = $"Enviado {cmd}. Revisa la IP asignada en la consola G-Code de la izquierda.";
        }

        private async void OnPingServer(object sender, RoutedEventArgs e)
        {
            string ip = IpBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(ip))
            {
                StatusText.Text = "Escribe la IP de la grabadora (ej. 192.168.1.50).";
                return;
            }
            Settings.SetObject("Linux.EngraverWifiIp", ip);
            StatusText.Text = $"Probando http://{ip} ...";
            var (ok, status) = await EngraverWifiClient.PingServerAsync(ip);
            StatusText.Text = ok
                ? $"✓ Servidor accesible en http://{ip} ({status})"
                : $"✗ No responde http://{ip}: {status}";
        }

        private void OnOpenWebPage(object sender, RoutedEventArgs e)
        {
            string ip = IpBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(ip))
            {
                StatusText.Text = "Escribe la IP de la grabadora primero.";
                return;
            }
            Settings.SetObject("Linux.EngraverWifiIp", ip);
            PlatformHost.OpenUrl(EngraverWifiClient.NormalizeBaseUrl(ip));
        }

        private async void OnUploadAndRun(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || _core.LoadedFile.Count == 0)
            {
                StatusText.Text = "Primero abre o prepara un archivo G-Code en LaserGRBL.";
                return;
            }

            string ip = IpBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(ip))
            {
                StatusText.Text = "Escribe la IP de la grabadora para subir el archivo.";
                return;
            }

            Settings.SetObject("Linux.EngraverWifiIp", ip);
            Settings.SetObject("Linux.WifiBoardType", BoardTypeCombo.SelectedIndex);

            string remoteName = RemoteFileBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(remoteName)) remoteName = "laser_job.nc";

            UploadAndRunBtn.IsEnabled = false;
            try
            {
                StatusText.Text = $"Generando y subiendo '{remoteName}' a http://{ip} ...";
                var sb = new StringBuilder();
                foreach (GrblCommand cmd in _core.LoadedFile)
                    sb.AppendLine(cmd.Command);

                var (upOk, upMsg) = await EngraverWifiClient.UploadGCodeToSdAsync(ip, remoteName, sb.ToString());
                if (!upOk)
                {
                    StatusText.Text = $"✗ Error al subir a SD: {upMsg}";
                    return;
                }

                StatusText.Text = $"{upMsg} Iniciando ejecución autónoma en SD...";
                var (runOk, runMsg) = await EngraverWifiClient.StartSdJobHttpAsync(ip, SelectedBoard, remoteName);

                if (!runOk && _core.IsConnected)
                {
                    // Fallback via USB serial if HTTP /command endpoint differs
                    _core.EnqueueCommand(new GrblCommand(EngraverWifiClient.BuildSdRunCommand(SelectedBoard, remoteName), 0, preservecase: true));
                    runOk = true;
                    runMsg = "Iniciado en SD por comando serie.";
                }

                if (!runOk)
                {
                    StatusText.Text = $"Subido a SD, pero no se pudo iniciar automáticamente: {runMsg}";
                    return;
                }

                if (AutoDisconnectCheck.IsChecked == true && _core.IsConnected)
                    _core.CloseCom(true);

                StatusText.Text = $"✓ ¡Listo! {runMsg} Ya puedes desconectar la laptop y supervisar en {EngraverWifiClient.NormalizeBaseUrl(ip)}";
            }
            finally
            {
                UploadAndRunBtn.IsEnabled = true;
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
