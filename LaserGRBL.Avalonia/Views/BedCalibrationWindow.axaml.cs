// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LaserGRBL.LinuxTools;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace LaserGRBL.Avalonia.Views
{
    public partial class BedCalibrationWindow : Window
    {
        private readonly GrblCore _core;
        private readonly MachineBedConfig _cfg;
        private readonly DispatcherTimer _timer;
        private readonly DispatcherTimer _keyJogTimer;
        private Key _heldJogKey = Key.None;
        private KeyModifiers _heldJogModifiers = KeyModifiers.None;
        private CancellationTokenSource _probeCts;

        public bool Saved { get; private set; }

        public BedCalibrationWindow(GrblCore core, MachineBedConfig config)
        {
            InitializeComponent();
            _core = core;
            _cfg = config;

            ConfigPathText.Text = $"Archivo de configuración: {MachineBedConfig.ConfigPath}";
            RefreshLabels();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _timer.Tick += (_, _) => UpdateLiveReadout();
            _timer.Start();

            _keyJogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _keyJogTimer.Tick += OnKeyJogTick;

            KeyDown += OnWindowKeyDown;
            KeyUp += OnWindowKeyUp;
            Deactivated += (_, _) => StopHeldKeyJog();

            Closed += (_, _) =>
            {
                _probeCts?.Cancel();
                _keyJogTimer.Stop();
                _timer.Stop();
            };
        }

        private void UpdateLiveReadout()
        {
            if (_core == null) return;
            var mp = _core.MachinePosition;
            var wp = _core.WorkPosition;
            LivePosText.Text = $"MPos: {mp.X:0.00}, {mp.Y:0.00}  |  WPos: {wp.X:0.00}, {wp.Y:0.00}  |  Estado: {_core.MachineStatus}";
        }

        private void OnSetZeroHere(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            _core.EnqueueCommand(new GrblCommand("G92.1"));
            _core.EnqueueCommand(new GrblCommand("G10 L20 P1 X0 Y0"));
        }

        private void OnSetMaxXHere(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            float x = _core.WorkPosition.X;
            if (x <= _cfg.MinX + 1f)
            {
                ProbeStatusText.Text = "Mueve X > 0 antes de fijar Tope X.";
                return;
            }
            _cfg.MaxX = x;
            _cfg.LastCalibratedUtc = DateTime.UtcNow;
            RefreshLabels();
            ProbeStatusText.Text = $"✓ Tope X fijado en {x:0.00} mm.";
        }

        private void OnSetMaxYHere(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            float y = _core.WorkPosition.Y;
            if (y <= _cfg.MinY + 1f)
            {
                ProbeStatusText.Text = "Mueve Y > 0 antes de fijar Tope Y.";
                return;
            }
            _cfg.MaxY = y;
            _cfg.LastCalibratedUtc = DateTime.UtcNow;
            RefreshLabels();
            ProbeStatusText.Text = $"✓ Tope Y fijado en {y:0.00} mm.";
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (FocusManager?.GetFocusedElement() is TextBox) return;

            if (e.Key == Key.Escape)
            {
                _probeCts?.Cancel();
                StopHeldKeyJog();
                e.Handled = true;
                return;
            }

            if (_core == null || !_core.IsConnected) return;

            if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
            {
                if (_heldJogKey == e.Key)
                {
                    e.Handled = true;
                    return; // ignore OS key auto-repeat
                }

                _heldJogKey = e.Key;
                _heldJogModifiers = e.KeyModifiers;
                ExecuteCalibrationArrowStep();
                _keyJogTimer.Start();
                e.Handled = true;
            }
        }

        private void OnWindowKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == _heldJogKey)
            {
                StopHeldKeyJog();
                e.Handled = true;
            }
        }

        private void StopHeldKeyJog()
        {
            _heldJogKey = Key.None;
            _keyJogTimer.Stop();
            if (_core != null && _core.IsConnected && _core.SupportTrueJogging)
                _core.ContinuousJogAbort();
        }

        private void OnKeyJogTick(object sender, EventArgs e)
        {
            if (_heldJogKey == Key.None || _core == null || !_core.IsConnected)
            {
                StopHeldKeyJog();
                return;
            }

            if (_core.MachineStatus == GrblCore.MacStatus.Idle)
                ExecuteCalibrationArrowStep();
        }

        private void ExecuteCalibrationArrowStep()
        {
            if (_core == null || !_core.IsConnected) return;

            GrblCore.JogDirection? dir = _heldJogKey switch
            {
                Key.Up => GrblCore.JogDirection.N,
                Key.Down => GrblCore.JogDirection.S,
                Key.Left => GrblCore.JogDirection.W,
                Key.Right => GrblCore.JogDirection.E,
                _ => null
            };

            if (!dir.HasValue) return;

            decimal step = StepNum.Value ?? 5m;
            if (_heldJogModifiers.HasFlag(KeyModifiers.Shift)) step = 25m;
            else if (_heldJogModifiers.HasFlag(KeyModifiers.Control)) step = 0.5m;

            _core.JogToDirection(dir.Value, 1200f, step);
        }

        private void CaptureCorner(BedCornerPoint corner)
        {
            if (_core == null) return;
            var mp = _core.MachinePosition;
            corner.X = mp.X;
            corner.Y = mp.Y;
            corner.IsCaptured = true;
            _cfg.RecalculateFromCorners();
            RefreshLabels();
        }

        private void OnCaptureTL(object sender, RoutedEventArgs e) => CaptureCorner(_cfg.TopLeft);
        private void OnCaptureTR(object sender, RoutedEventArgs e) => CaptureCorner(_cfg.TopRight);
        private void OnCaptureBL(object sender, RoutedEventArgs e) => CaptureCorner(_cfg.BottomLeft);
        private void OnCaptureBR(object sender, RoutedEventArgs e) => CaptureCorner(_cfg.BottomRight);

        private void RefreshLabels()
        {
            TxtTL.Text = _cfg.TopLeft.IsCaptured ? $"X={_cfg.TopLeft.X:0.00}, Y={_cfg.TopLeft.Y:0.00}" : "Sin capturar";
            TxtTR.Text = _cfg.TopRight.IsCaptured ? $"X={_cfg.TopRight.X:0.00}, Y={_cfg.TopRight.Y:0.00}" : "Sin capturar";
            TxtBL.Text = _cfg.BottomLeft.IsCaptured ? $"X={_cfg.BottomLeft.X:0.00}, Y={_cfg.BottomLeft.Y:0.00}" : "Sin capturar";
            TxtBR.Text = _cfg.BottomRight.IsCaptured ? $"X={_cfg.BottomRight.X:0.00}, Y={_cfg.BottomRight.Y:0.00}" : "Sin capturar";

            SummaryBoundsText.Text = $"X: [{_cfg.MinX:0.00} .. {_cfg.MaxX:0.00}]  |  Y: [{_cfg.MinY:0.00} .. {_cfg.MaxY:0.00}]  |  Cama: {_cfg.Width:0.0} × {_cfg.Height:0.0} mm";
            SummaryCenterText.Text = $"Centro Absoluto: X = {_cfg.CenterX:0.00} mm, Y = {_cfg.CenterY:0.00} mm";
        }

        private async void OnProbeMinX(object sender, RoutedEventArgs e) => await ProbeWallAsync(GrblCore.JogDirection.W, "MinX");
        private async void OnProbeMaxX(object sender, RoutedEventArgs e) => await ProbeWallAsync(GrblCore.JogDirection.E, "MaxX");
        private async void OnProbeMinY(object sender, RoutedEventArgs e) => await ProbeWallAsync(GrblCore.JogDirection.S, "MinY");
        private async void OnProbeMaxY(object sender, RoutedEventArgs e) => await ProbeWallAsync(GrblCore.JogDirection.N, "MaxY");

        private void OnStopProbe(object sender, RoutedEventArgs e)
        {
            _probeCts?.Cancel();
            _core?.JogAbort();
            ProbeStatusText.Text = "Sondeo detenido por el usuario.";
        }

        private async Task ProbeWallAsync(GrblCore.JogDirection dir, string wallName)
        {
            if (_core == null || !_core.IsConnected)
            {
                ProbeStatusText.Text = "Conecta la grabadora primero.";
                return;
            }

            _probeCts?.Cancel();
            _probeCts = new CancellationTokenSource();
            var ct = _probeCts.Token;

            StopProbeBtn.IsEnabled = true;
            ProbeStatusText.Text = $"Sondeando pared {wallName}... (pulsa Esc o Parar si tu máquina no tiene limit switches)";

            try
            {
                float stepMm = 2.0f;
                int maxSteps = 250; // up to 500 mm safety cap

                for (int i = 0; i < maxSteps; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    if (_core.MachineStatus == GrblCore.MacStatus.Alarm)
                    {
                        var hitPos = _core.MachinePosition;
                        _cfg.HasLimitSwitches = true;
                        float pull = _cfg.PullOffMm;

                        switch (wallName)
                        {
                            case "MinX": _cfg.MinX = hitPos.X + pull; break;
                            case "MaxX": _cfg.MaxX = hitPos.X - pull; break;
                            case "MinY": _cfg.MinY = hitPos.Y + pull; break;
                            case "MaxY": _cfg.MaxY = hitPos.Y - pull; break;
                        }

                        // Unlock & pull off safely
                        _core.GrblReset();
                        await Task.Delay(350, ct);
                        _core.EnqueueCommand(new GrblCommand("$X"));
                        await Task.Delay(200, ct);

                        var opposite = dir switch
                        {
                            GrblCore.JogDirection.W => GrblCore.JogDirection.E,
                            GrblCore.JogDirection.E => GrblCore.JogDirection.W,
                            GrblCore.JogDirection.S => GrblCore.JogDirection.N,
                            _ => GrblCore.JogDirection.S
                        };
                        _core.JogToDirection(opposite, 600f, (decimal)pull);

                        _cfg.LastCalibratedUtc = DateTime.UtcNow;
                        RefreshLabels();
                        ProbeStatusText.Text = $"¡Tope {wallName} detectado por Limit Switch en ({hitPos.X:0.00}, {hitPos.Y:0.00})! Retrocedido {pull:0.0} mm.";
                        return;
                    }

                    _core.JogToDirection(dir, 600f, (decimal)stepMm);
                    await Task.Delay(160, ct);
                }

                ProbeStatusText.Text = $"No se disparó ningún Limit Switch tras {maxSteps * stepMm:0} mm. Usa las flechas y captura manual.";
            }
            catch (OperationCanceledException)
            {
                ProbeStatusText.Text = "Sondeo cancelado.";
            }
            finally
            {
                StopProbeBtn.IsEnabled = false;
            }
        }

        private void OnTestGoCenter(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            var inv = CultureInfo.InvariantCulture;
            _core.EnqueueCommand(new GrblCommand("G90"));
            _core.EnqueueCommand(new GrblCommand($"G0 X{_cfg.CenterX.ToString("0.###", inv)} Y{_cfg.CenterY.ToString("0.###", inv)}"));
        }

        private void OnWriteGrblTravel(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected)
            {
                ProbeStatusText.Text = "Conecta la grabadora para escribir $130 y $131.";
                return;
            }
            var inv = CultureInfo.InvariantCulture;
            _core.EnqueueCommand(new GrblCommand($"$130={_cfg.Width.ToString("0.###", inv)}"));
            _core.EnqueueCommand(new GrblCommand($"$131={_cfg.Height.ToString("0.###", inv)}"));
            ProbeStatusText.Text = $"Enviado $130={_cfg.Width:0.0} y $131={_cfg.Height:0.0} a GRBL EEPROM.";
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            _cfg.Save();
            Saved = true;
            Close();
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
