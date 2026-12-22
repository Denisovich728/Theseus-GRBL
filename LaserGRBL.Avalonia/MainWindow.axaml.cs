// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LaserGRBL.Avalonia.Views;
using LaserGRBL.ComWrapper;
using LaserGRBL.LinuxTools;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using Brushes = Avalonia.Media.Brushes;

namespace LaserGRBL.Avalonia
{
    public partial class MainWindow : Window
    {
        private GrblCore _core;
        private readonly PreviewForm _previewBridge = new PreviewForm();
        private readonly JogForm _jogBridge = new JogForm();
        private readonly System.Windows.Forms.Control _syncControl = new System.Windows.Forms.Control();
        private readonly DispatcherTimer _uiTimer;
        private readonly List<string> _logLines = new List<string>();
        private int _lastLoggedCount = 0;
        private MachineBedConfig _bedConfig;
        private bool _updatingBedUi = false;
        private bool _syncingJogStep = false;
        private List<string> _baseSingleJobLines;
        private bool _isInternalTransformLoad = false;
        private DateTime? _jobStartUtc;
        private DateTime? _holdStartUtc;
        private TimeSpan _accumulatedPause = TimeSpan.Zero;
        private bool _wasRunning = false;
        private TimeSpan? _lastFinishedDuration = null;
        private Process _inhibitProcess;
        private Key _heldJogKey = Key.None;
        private KeyModifiers _heldJogModifiers = KeyModifiers.None;
        private readonly DispatcherTimer _keyJogTimer;

        public MainWindow()
        {
            InitializeComponent();

            PlatformHost.UI = new AvaloniaPlatformUi(this);

            WrapperCombo.ItemsSource = Enum.GetValues(typeof(WrapperType));
            WrapperCombo.SelectedItem = Settings.GetObject("ComWrapper Protocol", WrapperType.UsbSerial);

            FirmwareCombo.ItemsSource = Enum.GetValues(typeof(Firmware));
            FirmwareCombo.SelectedItem = Settings.GetObject("Firmware Type", Firmware.Grbl);

            BaudCombo.ItemsSource = new[] { 115200, 250000, 57600, 38400, 19200, 9600, 230400 };
            BaudCombo.SelectedItem = Settings.GetObject("ComPort BaudRate", 115200);

            _bedConfig = MachineBedConfig.Load();
            ApplyBedConfigToUi();

            double savedStep = Settings.GetObject("Linux.ArrowStepMm", 5.0);
            _syncingJogStep = true;
            JogStepSlider.Value = Math.Clamp(savedStep, 0.1, 100.0);
            JogStepNum.Value = (decimal)Math.Clamp(savedStep, 0.1, 200.0);
            _syncingJogStep = false;

            RefreshPorts();
            InitCore();

            _keyJogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _keyJogTimer.Tick += OnKeyJogTick;

            KeyDown += OnMainWindowKeyDown;
            KeyUp += OnMainWindowKeyUp;
            Deactivated += (_, _) => StopHeldKeyJog();

            PreviewCanvas.PointerWorldMoved += (wx, wy) =>
            {
                CursorCoordText.Text = $"X: {wx:0.0}  Y: {wy:0.0}";
            };
            PreviewCanvas.DoubleClickedWorld += (wx, wy) =>
            {
                MoveLaserTo(wx, wy);
            };

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            Closed += (_, _) =>
            {
                ReleaseSleepInhibit();
                _keyJogTimer.Stop();
                _uiTimer.Stop();
                try { _core?.CloseCom(true); } catch { }
                System.Windows.Forms.Application.RaiseApplicationExit();
                LaserGRBL.Settings.Exiting();
            };
        }

        private void InitCore()
        {
            if (_core != null)
            {
                try { _core.CloseCom(true); } catch { }
            }

            var ftype = FirmwareCombo.SelectedItem is Firmware fw ? fw : Firmware.Grbl;
            _core = ftype switch
            {
                Firmware.Smoothie => new SmoothieCore(_syncControl, _previewBridge, _jogBridge),
                Firmware.Marlin => new MarlinCore(_syncControl, _previewBridge, _jogBridge),
                Firmware.VigoWork => new VigoCore(_syncControl, _previewBridge, _jogBridge),
                _ => new GrblCore(_syncControl, _previewBridge, _jogBridge)
            };

            _core.OnFileLoaded += (elapsed, filename) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    PreviewCanvas.LoadFile(_core.LoadedFile);
                    int cnt = _core.LoadedFile?.Count ?? 0;
                    var est = _core.LoadedFile?.EstimatedTime ?? TimeSpan.Zero;
                    string sizeInfo = "";
                    if (_core.LoadedFile?.Range.DrawingRange.ValidRange == true)
                    {
                        var r = _core.LoadedFile.Range.DrawingRange;
                        sizeInfo = $" | {r.X.Max - r.X.Min:0.0}×{r.Y.Max - r.Y.Min:0.0} mm";
                    }
                    FileSummaryText.Text = $"{Path.GetFileName(filename)} — {cnt:N0} líneas{sizeInfo} | Est: {est:hh\\:mm\\:ss}";
                    if (!_isInternalTransformLoad && _core.LoadedFile != null && _core.LoadedFile.Count > 0)
                        _baseSingleJobLines = _core.LoadedFile.Select(c => c.Command).ToList();
                    _lastFinishedDuration = null;
                    _jobStartUtc = null;
                    _holdStartUtc = null;
                    _accumulatedPause = TimeSpan.Zero;
                    _wasRunning = false;
                    CheckDesignBoundsWarning();
                });
            };

            _core.MachineStatusChanged += () =>
            {
                Dispatcher.UIThread.Post(UpdateMachineStateUi);
            };

            _lastLoggedCount = 0;
            _logLines.Clear();
            if (LogTextBox != null) LogTextBox.Text = "";
            UpdateMachineStateUi();
        }

        private void OnFirmwareChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_core == null) return;
            if (FirmwareCombo.SelectedItem is Firmware fw)
            {
                Settings.SetObject("Firmware Type", fw);
                InitCore();
            }
        }

        private void RefreshPorts(bool logResult = false)
        {
            string prev = PortCombo.SelectedItem?.ToString();
            var ports = PlatformHost.GetSerialPortNames();
            PortCombo.ItemsSource = ports;
            if (ports.Length > 0)
            {
                int idx = !string.IsNullOrEmpty(prev) ? Array.IndexOf(ports, prev) : -1;
                PortCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }
            else
            {
                PortCombo.SelectedItem = null;
            }

            if (logResult)
            {
                _logLines.Add(ports.Length > 0
                    ? $"[Puertos] Detectados: {string.Join(", ", ports)}"
                    : "[Puertos] No se detectaron puertos serie (verifica cable USB o driver CH340/CP210x).");
                while (_logLines.Count > 200) _logLines.RemoveAt(0);
                if (LogTextBox != null)
                {
                    LogTextBox.Text = string.Join(Environment.NewLine, _logLines);
                    LogTextBox.CaretIndex = LogTextBox.Text.Length;
                }
            }
        }

        private void OnRefreshPorts(object sender, RoutedEventArgs e) => RefreshPorts(logResult: true);

        private void OnConnectToggle(object sender, RoutedEventArgs e)
        {
            if (_core == null) return;

            if (_core.IsConnected || _core.MachineStatus == GrblCore.MacStatus.Connecting)
            {
                _core.CloseCom(true);
                return;
            }

            var wrapper = WrapperCombo.SelectedItem is WrapperType wt ? wt : WrapperType.UsbSerial;
            Settings.SetObject("ComWrapper Protocol", wrapper);

            int baud = BaudCombo.SelectedItem is int b ? b : 115200;
            Settings.SetObject("ComPort BaudRate", baud);

            string port = PortCombo.SelectedItem?.ToString()?.Trim();
            if (wrapper == WrapperType.Emulator)
            {
                _core.Configure(WrapperType.Emulator);
            }
            else if (wrapper == WrapperType.Telnet || wrapper == WrapperType.LaserWebESP8266)
            {
                _core.Configure(wrapper, string.IsNullOrWhiteSpace(port) ? "192.168.4.1:23" : port);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(port))
                {
                    PlatformHost.UI.ShowMessage("Selecciona un puerto serie (/dev/ttyUSB0, /dev/ttyACM0), o elige el protocolo Emulator para probar sin hardware.", "Puerto serie requerido");
                    return;
                }
                _core.Configure(wrapper, port, baud);
            }

            _core.OpenCom();
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_core == null) return;
            UpdateMachineStateUi();

            int total = _core.Executed;
            if (total > _lastLoggedCount)
            {
                int countToFetch = Math.Min(total - _lastLoggedCount, 40);
                int startIdx = total - countToFetch;
                var rows = _core.SentCommand(startIdx, countToFetch);
                if (rows != null && rows.Count > 0)
                {
                    foreach (var r in rows)
                    {
                        var msg = r.GetDecodedMessage();
                        var res = r.GetResult(true, false);
                        _logLines.Add(string.IsNullOrWhiteSpace(res) ? msg : $"{msg}  →  {res}");
                    }
                    while (_logLines.Count > 200)
                        _logLines.RemoveAt(0);

                    bool hasSelection = LogTextBox.SelectionStart != LogTextBox.SelectionEnd;
                    LogTextBox.Text = string.Join(Environment.NewLine, _logLines);
                    if (!hasSelection && !string.IsNullOrEmpty(LogTextBox.Text))
                        LogTextBox.CaretIndex = LogTextBox.Text.Length;
                }
                _lastLoggedCount = total;
            }
        }

        private void UpdateMachineStateUi()
        {
            if (_core == null) return;

            var status = _core.MachineStatus;
            StatusText.Text = status.ToString();
            ConnectBtn.Content = _core.IsConnected ? "Desconectar" : "Conectar";

            StatusDot.Fill = status switch
            {
                GrblCore.MacStatus.Idle => Brushes.LimeGreen,
                GrblCore.MacStatus.Run => Brushes.DeepSkyBlue,
                GrblCore.MacStatus.Hold => Brushes.Orange,
                GrblCore.MacStatus.Alarm => Brushes.Red,
                GrblCore.MacStatus.Connecting => Brushes.Yellow,
                _ => Brushes.IndianRed
            };

            var mp = _core.MachinePosition;
            var wp = _core.WorkPosition;
            MPosText.Text = $"MPos: {mp.X:0.00}, {mp.Y:0.00}, {mp.Z:0.00}";
            WPosText.Text = $"WPos: {wp.X:0.00}, {wp.Y:0.00}, {wp.Z:0.00}";

            PreviewCanvas.ShowLivePosition = _core.IsConnected;
            PreviewCanvas.LiveWorkPosition = wp;
            if (_core.IsConnected)
                PreviewCanvas.InvalidateVisual();

            int target = _core.ProgramTarget;
            int exec = _core.ProgramExecuted;
            LineCountText.Text = $"{exec:N0} / {target:N0}";
            double pct = target > 0 ? Math.Clamp(100.0 * exec / target, 0, 100) : 0;
            JobProgress.Value = pct;

            if (status == GrblCore.MacStatus.Run)
            {
                if (!_wasRunning)
                {
                    if (_holdStartUtc.HasValue)
                    {
                        _accumulatedPause += DateTime.UtcNow - _holdStartUtc.Value;
                        _holdStartUtc = null;
                    }
                    else
                    {
                        _jobStartUtc = DateTime.UtcNow;
                        _accumulatedPause = TimeSpan.Zero;
                        _lastFinishedDuration = null;
                    }
                    _wasRunning = true;
                    AcquireSleepInhibit();
                }
            }
            else if (status == GrblCore.MacStatus.Hold)
            {
                if (_wasRunning)
                {
                    _wasRunning = false;
                    _holdStartUtc ??= DateTime.UtcNow;
                }
                ReleaseSleepInhibit();
            }
            else
            {
                if (_wasRunning || _holdStartUtc.HasValue)
                {
                    TimeSpan finalElapsed = GetCurrentElapsed();
                    if (target > 0 && exec >= target)
                        _lastFinishedDuration = finalElapsed;
                    _wasRunning = false;
                    _holdStartUtc = null;
                    _jobStartUtc = null;
                    _accumulatedPause = TimeSpan.Zero;
                }
                ReleaseSleepInhibit();
            }

            if (TelemetryText != null)
            {
                if (status == GrblCore.MacStatus.Run || status == GrblCore.MacStatus.Hold)
                {
                    TimeSpan elapsed = GetCurrentElapsed();
                    TimeSpan remaining;
                    if (pct >= 2.0 && elapsed.TotalSeconds > 1.0)
                    {
                        remaining = TimeSpan.FromSeconds(elapsed.TotalSeconds * (100.0 - pct) / pct);
                    }
                    else
                    {
                        var estTotal = _core.LoadedFile?.EstimatedTime ?? TimeSpan.Zero;
                        remaining = estTotal > elapsed ? estTotal - elapsed : TimeSpan.Zero;
                    }
                    double lps = elapsed.TotalSeconds > 0.5 ? exec / elapsed.TotalSeconds : 0;
                    DateTime etaClock = DateTime.Now + remaining;
                    string tag = status == GrblCore.MacStatus.Hold ? "PAUSA " : "";
                    TelemetryText.Text = $"{tag}{pct:0.0}% | {elapsed:hh\\:mm\\:ss} | -{remaining:hh\\:mm\\:ss} (Fin {etaClock:HH:mm}) | {lps:0.0} l/s";
                }
                else if (_lastFinishedDuration.HasValue)
                {
                    TelemetryText.Text = $"✓ 100% | Completado en {_lastFinishedDuration.Value:hh\\:mm\\:ss}";
                }
                else if (_core.LoadedFile != null && _core.LoadedFile.Count > 0)
                {
                    var est = _core.LoadedFile.EstimatedTime;
                    TelemetryText.Text = $"Est: {est:hh\\:mm\\:ss} ({_core.LoadedFile.Count:N0} líneas)";
                }
                else
                {
                    TelemetryText.Text = "Listo";
                }
            }
        }

        private TimeSpan GetCurrentElapsed()
        {
            if (!_jobStartUtc.HasValue) return TimeSpan.Zero;
            DateTime refTime = _holdStartUtc ?? DateTime.UtcNow;
            var el = refTime - _jobStartUtc.Value - _accumulatedPause;
            return el > TimeSpan.Zero ? el : TimeSpan.Zero;
        }

        private void AcquireSleepInhibit()
        {
            try
            {
                if (_inhibitProcess != null && !_inhibitProcess.HasExited) return;
                _inhibitProcess = Process.Start(new ProcessStartInfo
                {
                    FileName = "/usr/bin/systemd-inhibit",
                    Arguments = "--what=idle:sleep --who=LaserGRBL --why=\"Trabajo láser en curso\" sleep infinity",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch { }
        }

        private void ReleaseSleepInhibit()
        {
            try
            {
                if (_inhibitProcess != null)
                {
                    if (!_inhibitProcess.HasExited)
                        _inhibitProcess.Kill(true);
                    _inhibitProcess.Dispose();
                    _inhibitProcess = null;
                }
            }
            catch { }
        }

        private async void OnOpenFile(object sender, RoutedEventArgs e) => await PickAndOpenFile(false);
        private async void OnAppendFile(object sender, RoutedEventArgs e) => await PickAndOpenFile(true);

        private async System.Threading.Tasks.Task PickAndOpenFile(bool append)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = append ? "Agregar archivo" : "Abrir archivo (Corte / Grabado)",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Todos los soportados (G-Code, DXF, SVG, Imágenes)")
                    {
                        Patterns = new[] { "*.nc", "*.gcode", "*.tap", "*.gc", "*.ngc", "*.dxf", "*.svg", "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" }
                    },
                    new FilePickerFileType("Vectores de Corte (DXF, SVG)") { Patterns = new[] { "*.dxf", "*.svg" } },
                    new FilePickerFileType("Imágenes Raster (PNG, JPG, BMP, GIF, WEBP)") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" } },
                    new FilePickerFileType("G-Code (*.nc, *.gcode, *.tap)") { Patterns = new[] { "*.nc", "*.gcode", "*.tap", "*.gc", "*.ngc" } },
                    FilePickerFileTypes.All
                }
            });

            if (files != null && files.Count > 0)
            {
                var path = files[0].TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;

                if (Path.GetExtension(path).Equals(".dxf", StringComparison.OrdinalIgnoreCase))
                {
                    var dlg = new SvgImportWindow(_core, path, append);
                    await dlg.ShowDialog(this);
                }
                else
                {
                    _core.OpenFile(path, append);
                }
            }
        }

        private async void OnSaveFile(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || _core.LoadedFile.Count == 0) return;

            var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Exportar G-Code (.nc)",
                SuggestedFileName = "laser_job.nc",
                DefaultExtension = "nc",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("G-Code (*.nc, *.gcode)") { Patterns = new[] { "*.nc", "*.gcode", "*.tap" } }
                }
            });
            var outPath = saveFile?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(outPath))
                GCodeTransform.ExportGCodeToFile(_core.LoadedFile, outPath);
        }

        private void OnExit(object sender, RoutedEventArgs e) => Close();

        private void OnRun(object sender, RoutedEventArgs e)
        {
            if (_core == null) return;
            if (_bedConfig != null && _bedConfig.EnforceSoftLimits && _core.LoadedFile?.Range.DrawingRange.ValidRange == true)
            {
                var r = _core.LoadedFile.Range.DrawingRange;
                if (!_bedConfig.IsWithinBounds((float)r.X.Min, (float)r.X.Max, (float)r.Y.Min, (float)r.Y.Max))
                {
                    PlatformHost.UI?.ShowMessage(
                        $"El diseño ({r.X.Min:0.0}..{r.X.Max:0.0}, {r.Y.Min:0.0}..{r.Y.Max:0.0} mm) excede los límites configurados de la cama " +
                        $"(X:[{_bedConfig.MinX:0.0}..{_bedConfig.MaxX:0.0}], Y:[{_bedConfig.MinY:0.0}..{_bedConfig.MaxY:0.0}] mm).\n\n" +
                        "Usa 'Diseño / Centrado' o ajusta el Techo X/Y antes de iniciar para evitar forzar los motores.",
                        "Límite de cama excedido", isError: true);
                    return;
                }
            }
            _core.RunProgram(null);
        }
        private void OnFeedHold(object sender, RoutedEventArgs e) => _core?.FeedHold(false);
        private void OnResume(object sender, RoutedEventArgs e) => _core?.CycleStartResume(false);
        private async void OnReset(object sender, RoutedEventArgs e)
        {
            if (_core == null) return;

            if (_core.IsConnected && (_core.MachineStatus == GrblCore.MacStatus.Run || _core.MachineStatus == GrblCore.MacStatus.Jog))
            {
                // Decelerate cleanly first so steppers don't lose steps on Reset
                _core.FeedHold(false);
                await System.Threading.Tasks.Task.Delay(350);
            }

            var savedWPos = _core.WorkPosition;
            bool hadPos = Math.Abs(savedWPos.X) > 0.05f || Math.Abs(savedWPos.Y) > 0.05f;

            _core.GrblReset();
            await System.Threading.Tasks.Task.Delay(500);

            if (_core.IsConnected && hadPos)
            {
                var afterPos = _core.WorkPosition;
                if (Math.Abs(afterPos.X - savedWPos.X) > 0.5f || Math.Abs(afterPos.Y - savedWPos.Y) > 0.5f)
                {
                    var inv = CultureInfo.InvariantCulture;
                    _core.EnqueueCommand(new GrblCommand("G92.1"));
                    _core.EnqueueCommand(new GrblCommand($"G10 L20 P1 X{savedWPos.X.ToString("0.###", inv)} Y{savedWPos.Y.ToString("0.###", inv)}"));
                    if (LimitAlertText != null)
                        LimitAlertText.Text = $"✓ Coords preservadas tras pausa/stop ({savedWPos.X:0.0}, {savedWPos.Y:0.0})";
                }
            }
        }
        private void OnHoming(object sender, RoutedEventArgs e) => _core?.EnqueueCommand(new GrblCommand("$H"));
        private void OnUnlock(object sender, RoutedEventArgs e) => _core?.EnqueueCommand(new GrblCommand("$X"));
        private void OnSetZero(object sender, RoutedEventArgs e)
        {
            if (_core != null)
            {
                _core.EnqueueCommand(new GrblCommand("G92.1"));
                _core.EnqueueCommand(new GrblCommand("G10 L20 P1 X0 Y0"));
            }
            if (_bedConfig != null)
            {
                _bedConfig.MinX = 0f;
                _bedConfig.MinY = 0f;
            }
            if (LimitAlertText != null)
                LimitAlertText.Text = "✓ Origen (0,0) fijado en G54";
        }
        private void OnZeroX(object sender, RoutedEventArgs e) => _core?.EnqueueCommand(new GrblCommand("G10 L20 P1 X0"));
        private void OnZeroY(object sender, RoutedEventArgs e) => _core?.EnqueueCommand(new GrblCommand("G10 L20 P1 Y0"));
        private void OnGoToOrigin(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            var cmds = SoftLandingMotion.BuildSoftMoveCommands(_core.WorkPosition.X, _core.WorkPosition.Y, 0.0, 0.0, _bedConfig);
            foreach (var c in cmds)
                _core.EnqueueCommand(new GrblCommand(c));
        }

        private void OnGoToCoords(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            double x = (double)(GoToXNum.Value ?? 0);
            double y = (double)(GoToYNum.Value ?? 0);
            MoveLaserTo(x, y);
        }

        // Design Centering & Alignment (Modifies loaded G-Code coordinates)
        private void OnAlignOriginBottomLeft(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            var lines = GCodeTransform.TranslateProgram(_core.LoadedFile, -(double)r.X.Min, -(double)r.Y.Min);
            GCodeTransform.LoadGCodeLinesIntoCore(_core, lines, "aligned_origin.nc");
        }

        private void OnCenterDesignAtZero(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            double cx = (double)(r.X.Min + r.X.Max) / 2.0;
            double cy = (double)(r.Y.Min + r.Y.Max) / 2.0;
            var lines = GCodeTransform.TranslateProgram(_core.LoadedFile, -cx, -cy);
            GCodeTransform.LoadGCodeLinesIntoCore(_core, lines, "centered_zero.nc");
        }

        private void ApplyBedConfigToUi()
        {
            if (_bedConfig == null || PreviewCanvas == null) return;
            _updatingBedUi = true;
            BedWNum.Value = (decimal)_bedConfig.Width;
            BedHNum.Value = (decimal)_bedConfig.Height;
            if (SoftLimitsCheck != null)
                SoftLimitsCheck.IsChecked = _bedConfig.EnforceSoftLimits;
            _updatingBedUi = false;

            PreviewCanvas.BedMinX = _bedConfig.MinX;
            PreviewCanvas.BedMinY = _bedConfig.MinY;
            PreviewCanvas.BedWidth = _bedConfig.Width;
            PreviewCanvas.BedHeight = _bedConfig.Height;
            PreviewCanvas.InvalidateVisual();
            CheckDesignBoundsWarning();
        }

        private void CheckDesignBoundsWarning()
        {
            if (LimitAlertText == null || _bedConfig == null) return;
            if (_core?.LoadedFile?.Range.DrawingRange.ValidRange == true)
            {
                var r = _core.LoadedFile.Range.DrawingRange;
                if (!_bedConfig.IsWithinBounds((float)r.X.Min, (float)r.X.Max, (float)r.Y.Min, (float)r.Y.Max))
                {
                    LimitAlertText.Text = "⚠ Diseño excede los límites de la cama";
                    return;
                }
            }
            if (LimitAlertText.Text?.StartsWith("⚠") == true)
                LimitAlertText.Text = "";
        }

        private void OnSoftLimitsChanged(object sender, RoutedEventArgs e)
        {
            if (_updatingBedUi || _bedConfig == null || SoftLimitsCheck == null) return;
            _bedConfig.EnforceSoftLimits = SoftLimitsCheck.IsChecked == true;
            _bedConfig.Save();
            if (!_bedConfig.EnforceSoftLimits && LimitAlertText != null)
                LimitAlertText.Text = "";
        }

        private void OnSetMaxXHere(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected || _bedConfig == null) return;
            float curX = _core.WorkPosition.X;
            if (curX <= _bedConfig.MinX + 1f)
            {
                if (LimitAlertText != null)
                    LimitAlertText.Text = "Mueve X > 0 antes de fijar Tope X.";
                return;
            }
            _bedConfig.MaxX = curX;
            _bedConfig.LastCalibratedUtc = DateTime.UtcNow;
            _bedConfig.Save();
            ApplyBedConfigToUi();
            if (LimitAlertText != null)
                LimitAlertText.Text = $"✓ Tope X fijado en {curX:0.0} mm";
        }

        private void OnSetMaxYHere(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected || _bedConfig == null) return;
            float curY = _core.WorkPosition.Y;
            if (curY <= _bedConfig.MinY + 1f)
            {
                if (LimitAlertText != null)
                    LimitAlertText.Text = "Mueve Y > 0 antes de fijar Tope Y.";
                return;
            }
            _bedConfig.MaxY = curY;
            _bedConfig.LastCalibratedUtc = DateTime.UtcNow;
            _bedConfig.Save();
            ApplyBedConfigToUi();
            if (LimitAlertText != null)
                LimitAlertText.Text = $"✓ Tope Y fijado en {curY:0.0} mm";
        }

        private void OnMainWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (KeyboardJogCheck?.IsChecked != true) return;
            if (FocusManager?.GetFocusedElement() is TextBox) return;
            if (_core == null || !_core.IsConnected) return;

            if (e.Key == Key.Escape)
            {
                StopHeldKeyJog();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Home)
            {
                OnGoToOrigin(sender, e);
                e.Handled = true;
                return;
            }

            if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
            {
                if (_heldJogKey == e.Key)
                {
                    e.Handled = true;
                    return; // ignore OS key auto-repeat so commands never pile up
                }

                _heldJogKey = e.Key;
                _heldJogModifiers = e.KeyModifiers;
                ExecuteBoundedArrowStep();
                _keyJogTimer.Start();
                e.Handled = true;
            }
        }

        private void OnMainWindowKeyUp(object sender, KeyEventArgs e)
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
                ExecuteBoundedArrowStep();
        }

        private void ExecuteBoundedArrowStep()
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

            decimal step = JogStepNum?.Value ?? (decimal)JogStepSlider.Value;
            if (_heldJogModifiers.HasFlag(KeyModifiers.Shift)) step = Math.Min(100m, step * 5m);
            else if (_heldJogModifiers.HasFlag(KeyModifiers.Control)) step = 0.5m;

            DoJogWithStep(dir.Value, step);
        }

        private async void OnOpenBedCalibration(object sender, RoutedEventArgs e)
        {
            var dlg = new BedCalibrationWindow(_core, _bedConfig);
            await dlg.ShowDialog(this);
            if (dlg.Saved)
                ApplyBedConfigToUi();
        }

        private async void OnOpenArraySeries(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || _core.LoadedFile.Count == 0)
            {
                PlatformHost.UI?.ShowMessage("Primero abre un archivo (G-Code, SVG, DXF o imagen) para repetirlo en serie.", "Sin diseño cargado");
                return;
            }
            var dlg = new ArraySeriesWindow(_core, _bedConfig, _baseSingleJobLines, v => _isInternalTransformLoad = v);
            await dlg.ShowDialog(this);
        }

        private void OnGoBedCenter(object sender, RoutedEventArgs e)
        {
            if (_bedConfig == null) return;
            MoveLaserTo(_bedConfig.CenterX, _bedConfig.CenterY);
        }

        private void OnCenterDesignOnBed(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            double cx = (double)(r.X.Min + r.X.Max) / 2.0;
            double cy = (double)(r.Y.Min + r.Y.Max) / 2.0;
            double bedCx = _bedConfig != null ? _bedConfig.CenterX : (double)(BedWNum.Value ?? 400) / 2.0;
            double bedCy = _bedConfig != null ? _bedConfig.CenterY : (double)(BedHNum.Value ?? 400) / 2.0;
            var lines = GCodeTransform.TranslateProgram(_core.LoadedFile, bedCx - cx, bedCy - cy);
            GCodeTransform.LoadGCodeLinesIntoCore(_core, lines, "centered_bed.nc");
        }

        // Move Laser Head to Work Center / 4 Corners (with Soft Limits)
        private void MoveLaserTo(double x, double y)
        {
            if (_core == null || !_core.IsConnected) return;
            if (_bedConfig != null && _bedConfig.EnforceSoftLimits)
            {
                var (cx, cy, clamped) = _bedConfig.ClampPoint((float)x, (float)y);
                if (LimitAlertText != null)
                    LimitAlertText.Text = clamped ? $"🛡 Recortado al límite ({cx:0.0}, {cy:0.0})" : "";
                x = cx;
                y = cy;
            }
            else if (LimitAlertText != null)
            {
                LimitAlertText.Text = "";
            }
            var cmds = SoftLandingMotion.BuildSoftMoveCommands(_core.WorkPosition.X, _core.WorkPosition.Y, x, y, _bedConfig);
            foreach (var c in cmds)
                _core.EnqueueCommand(new GrblCommand(c));
        }

        private void OnGoWorkCenter(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            MoveLaserTo((double)(r.X.Min + r.X.Max) / 2.0, (double)(r.Y.Min + r.Y.Max) / 2.0);
        }

        private void OnGoCornerTL(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            MoveLaserTo((double)r.X.Min, (double)r.Y.Max);
        }

        private void OnGoCornerTR(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            MoveLaserTo((double)r.X.Max, (double)r.Y.Max);
        }

        private void OnGoCornerBL(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            MoveLaserTo((double)r.X.Min, (double)r.Y.Min);
        }

        private void OnGoCornerBR(object sender, RoutedEventArgs e)
        {
            if (_core?.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            MoveLaserTo((double)r.X.Max, (double)r.Y.Min);
        }

        private void OnBedSizeChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_updatingBedUi || PreviewCanvas == null || _bedConfig == null) return;
            float bw = (float)(BedWNum.Value ?? 400);
            float bh = (float)(BedHNum.Value ?? 400);
            _bedConfig.MaxX = _bedConfig.MinX + bw;
            _bedConfig.MaxY = _bedConfig.MinY + bh;
            _bedConfig.Save();
            PreviewCanvas.BedWidth = bw;
            PreviewCanvas.BedHeight = bh;
            PreviewCanvas.InvalidateVisual();
            CheckDesignBoundsWarning();
        }

        private async void OnOpenGrblConfig(object sender, RoutedEventArgs e)
        {
            var dlg = new GrblConfigWindow(_core);
            await dlg.ShowDialog(this);
        }

        private async void OnOpenWifiServer(object sender, RoutedEventArgs e)
        {
            var dlg = new WifiServerWindow(_core);
            await dlg.ShowDialog(this);
        }

        private void OnFitView(object sender, RoutedEventArgs e) => PreviewCanvas.FitToView();

        private void OnToggleViewOptions(object sender, RoutedEventArgs e)
        {
            PreviewCanvas.ShowLaserOffMoves = ShowOffMovesMenu.IsChecked;
            PreviewCanvas.ShowBoundingBox = ShowBBoxMenu.IsChecked;
            PreviewCanvas.ShowBedBounds = ShowBedMenu.IsChecked;
            PreviewCanvas.InvalidateVisual();
        }

        private void OnCmdInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SendManualCmd();
                e.Handled = true;
            }
        }

        private async void OnCopyLog(object sender, RoutedEventArgs e)
        {
            var cb = TopLevel.GetTopLevel(this)?.Clipboard;
            if (cb != null)
                await cb.SetTextAsync(LogTextBox?.Text ?? "");
        }

        private void OnClearLog(object sender, RoutedEventArgs e)
        {
            _logLines.Clear();
            if (LogTextBox != null)
                LogTextBox.Text = "";
        }

        private void OnSendManualCmd(object sender, RoutedEventArgs e) => SendManualCmd();

        private void SendManualCmd()
        {
            var txt = CmdInput.Text?.Trim();
            if (string.IsNullOrEmpty(txt) || _core == null) return;
            bool preserveCase = txt.StartsWith("[ESP", StringComparison.OrdinalIgnoreCase)
                || txt.StartsWith("$Sta", StringComparison.OrdinalIgnoreCase)
                || txt.StartsWith("$74", StringComparison.OrdinalIgnoreCase)
                || txt.StartsWith("$75", StringComparison.OrdinalIgnoreCase)
                || txt.StartsWith("$SD", StringComparison.OrdinalIgnoreCase);
            _core.EnqueueCommand(new GrblCommand(txt, 0, preserveCase));
            CmdInput.Text = string.Empty;
        }

        private void OnJogParamsChanged(object sender, global::Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (!_syncingJogStep && JogStepNum != null && JogStepSlider != null)
            {
                _syncingJogStep = true;
                JogStepNum.Value = (decimal)Math.Round(JogStepSlider.Value, 1);
                _syncingJogStep = false;
                Settings.SetObject("Linux.ArrowStepMm", (double)JogStepNum.Value);
            }
            if (JogSpeedLabel != null && JogSpeedSlider != null)
                JogSpeedLabel.Text = $"{(int)JogSpeedSlider.Value}";
        }

        private void OnJogStepNumChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_syncingJogStep || !e.NewValue.HasValue || JogStepSlider == null) return;
            _syncingJogStep = true;
            JogStepSlider.Value = Math.Clamp((double)e.NewValue.Value, 0.1, 100.0);
            _syncingJogStep = false;
            Settings.SetObject("Linux.ArrowStepMm", (double)e.NewValue.Value);
        }

        private void OnQuickStep(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string s && double.TryParse(s, CultureInfo.InvariantCulture, out double val))
                JogStepNum.Value = (decimal)val;
        }

        private void DoJog(GrblCore.JogDirection dir) => DoJogWithStep(dir, JogStepNum?.Value ?? (decimal)JogStepSlider.Value);

        private void DoJogWithStep(GrblCore.JogDirection dir, decimal step)
        {
            if (_core == null || !_core.IsConnected) return;

            if (_bedConfig != null && _bedConfig.EnforceSoftLimits)
            {
                decimal dx = 0m, dy = 0m;
                switch (dir)
                {
                    case GrblCore.JogDirection.N: dy = step; break;
                    case GrblCore.JogDirection.S: dy = -step; break;
                    case GrblCore.JogDirection.E: dx = step; break;
                    case GrblCore.JogDirection.W: dx = -step; break;
                    case GrblCore.JogDirection.NE: dx = step; dy = step; break;
                    case GrblCore.JogDirection.NW: dx = -step; dy = step; break;
                    case GrblCore.JogDirection.SE: dx = step; dy = -step; break;
                    case GrblCore.JogDirection.SW: dx = -step; dy = -step; break;
                    default:
                        _core.JogToDirection(dir, (float)JogSpeedSlider.Value, step);
                        return;
                }

                var wp = _core.WorkPosition;
                float targetX = wp.X + (float)dx;
                float targetY = wp.Y + (float)dy;
                var (cx, cy, clamped) = _bedConfig.ClampPoint(targetX, targetY);
                float remX = cx - wp.X;
                float remY = cy - wp.Y;

                if (Math.Abs(remX) < 0.05f && Math.Abs(remY) < 0.05f)
                {
                    if (LimitAlertText != null)
                        LimitAlertText.Text = $"🛡 Límite alcanzado (X:[{_bedConfig.MinX:0}..{_bedConfig.MaxX:0}], Y:[{_bedConfig.MinY:0}..{_bedConfig.MaxY:0}])";
                    return;
                }

                if (LimitAlertText != null)
                    LimitAlertText.Text = clamped ? $"🛡 Recortado al límite ({cx:0.0}, {cy:0.0})" : "";

                float safeSpeed = SoftLandingMotion.ComputeEdgeAwareJogSpeed(wp.X, wp.Y, cx, cy, (float)JogSpeedSlider.Value, _bedConfig);
                _core.JogToPosition(new PointF(cx, cy), safeSpeed);
                return;
            }

            if (LimitAlertText != null)
                LimitAlertText.Text = "";
            _core.JogToDirection(dir, (float)JogSpeedSlider.Value, step);
        }

        private void OnJogNW(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.NW);
        private void OnJogN(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.N);
        private void OnJogNE(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.NE);
        private void OnJogW(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.W);
        private void OnJogE(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.E);
        private void OnJogSW(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.SW);
        private void OnJogS(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.S);
        private void OnJogSE(object sender, RoutedEventArgs e) => DoJog(GrblCore.JogDirection.SE);

        private void OnFrameBounds(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected || _core.LoadedFile == null || !_core.LoadedFile.Range.DrawingRange.ValidRange) return;
            var r = _core.LoadedFile.Range.DrawingRange;
            var inv = CultureInfo.InvariantCulture;
            bool guideLaser = FrameWithLaserCheck.IsChecked == true;
            var approach = SoftLandingMotion.BuildSoftMoveCommands(_core.WorkPosition.X, _core.WorkPosition.Y, (double)r.X.Min, (double)r.Y.Min, _bedConfig);
            foreach (var c in approach)
                _core.EnqueueCommand(new GrblCommand(c));

            if (guideLaser) _core.EnqueueCommand(new GrblCommand("M3 S5"));
            _core.EnqueueCommand(new GrblCommand($"G1 X{r.X.Max.ToString("0.###", inv)} Y{r.Y.Min.ToString("0.###", inv)} F1500"));
            _core.EnqueueCommand(new GrblCommand($"G1 X{r.X.Max.ToString("0.###", inv)} Y{r.Y.Max.ToString("0.###", inv)}"));
            _core.EnqueueCommand(new GrblCommand($"G1 X{r.X.Min.ToString("0.###", inv)} Y{r.Y.Max.ToString("0.###", inv)}"));
            _core.EnqueueCommand(new GrblCommand($"G1 X{r.X.Min.ToString("0.###", inv)} Y{r.Y.Min.ToString("0.###", inv)}"));
            if (guideLaser) _core.EnqueueCommand(new GrblCommand("M5 S0"));
        }

        private void OnTraceOutline(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected || _core.LoadedFile == null || _core.LoadedFile.Count == 0) return;
            if (_bedConfig != null && _bedConfig.EnforceSoftLimits && _core.LoadedFile.Range.DrawingRange.ValidRange)
            {
                var r = _core.LoadedFile.Range.DrawingRange;
                if (!_bedConfig.IsWithinBounds((float)r.X.Min, (float)r.X.Max, (float)r.Y.Min, (float)r.Y.Max))
                {
                    if (LimitAlertText != null)
                        LimitAlertText.Text = "⚠ Diseño fuera de cama: no se puede trazar contorno.";
                    return;
                }
            }

            bool guideLaser = FrameWithLaserCheck.IsChecked == true;
            var cmds = GCodeTransform.BuildOutlineTraceCommands(_core.LoadedFile, guideLaser, guidePower: 5, feedRate: 1800);
            foreach (var c in cmds)
                _core.EnqueueCommand(new GrblCommand(c));
        }

        private void OnLaserFocusOn(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            _core.EnqueueCommand(new GrblCommand("M3 S10"));
            _core.EnqueueCommand(new GrblCommand("G1 F100"));
        }

        private void OnLaserOff(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected) return;
            _core.EnqueueCommand(new GrblCommand("M5"));
        }
    }
}
