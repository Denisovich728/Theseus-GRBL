// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LaserGRBL.LinuxTools;
using LaserGRBL.RasterConverter;
using SkiaSharp;
using System;
using System.Drawing;
using System.IO;

namespace LaserGRBL.Avalonia.Views
{
    public partial class RasterImportWindow : Window
    {
        private readonly GrblCore _core;
        private readonly ImageProcessor _ip;
        private readonly string _baseFileName;
        private readonly bool _append;
        private readonly string _originalSvgPath;
        private readonly MachineBedConfig _bed = MachineBedConfig.Load();
        private bool _updatingSize = false;
        private bool _initialized = false;
        private bool _exportAfterGenerate = false;

        public RasterImportWindow(GrblCore core, string filename, bool append, string originalSvgPath = null)
        {
            InitializeComponent();
            _core = core;
            _append = append;
            _originalSvgPath = originalSvgPath;
            _baseFileName = Path.GetFileNameWithoutExtension(filename);
            BackToSvgBtn.IsVisible = !string.IsNullOrEmpty(_originalSvgPath);

            PresetCombo.ItemsSource = new[]
            {
                "Personalizado",
                "Grabado Foto (Line2Line)",
                "Grabado Foto (Dithering Floyd-Steinberg)",
                "Photo-Vector Grabado (Contorno 1 pasada)",
                "Photo-Vector Corte (Contorno 3 pasadas, baja vel.)",
                "⚡ Alta Fidelidad B&N (Formas Geométricas / Logos)"
            };
            PresetCombo.SelectedIndex = 0;

            ToolCombo.ItemsSource = new[]
            {
                ImageProcessor.Tool.Line2Line,
                ImageProcessor.Tool.Dithering,
                ImageProcessor.Tool.Vectorize,
                ImageProcessor.Tool.Centerline
            };
            ToolCombo.SelectedItem = ImageProcessor.Tool.Line2Line;

            DitherCombo.ItemsSource = Enum.GetValues(typeof(ImageTransform.DitheringMode));
            DitherCombo.SelectedItem = ImageTransform.DitheringMode.FloydSteinberg;

            DirectionCombo.ItemsSource = new[]
            {
                ImageProcessor.Direction.Horizontal,
                ImageProcessor.Direction.Vertical,
                ImageProcessor.Direction.Diagonal
            };
            DirectionCombo.SelectedItem = ImageProcessor.Direction.Horizontal;

            VectorFillCombo.ItemsSource = new[]
            {
                ImageProcessor.Direction.None,
                ImageProcessor.Direction.Horizontal,
                ImageProcessor.Direction.Vertical,
                ImageProcessor.Direction.Diagonal,
                ImageProcessor.Direction.NewGrid,
                ImageProcessor.Direction.NewZigZag,
                ImageProcessor.Direction.NewInsetFilling
            };
            VectorFillCombo.SelectedItem = ImageProcessor.Direction.None;

            LaserModeCombo.ItemsSource = new[] { "M4", "M3" };
            LaserModeCombo.SelectedIndex = 0;

            PlacementCombo.ItemsSource = new[]
            {
                "Esquina Inf-Izq en (0,0)",
                "Empezar centrado en (0,0)",
                "Centrar en la Cama calibrada",
                "Usar Offset manual X/Y"
            };
            PlacementCombo.SelectedIndex = 0;

            ImageProcessor.PreviewReady += OnPreviewReady;
            ImageProcessor.GenerationComplete += OnGenerationComplete;

            _ip = new ImageProcessor(core, filename, new System.Drawing.Size(600, 560), append);
            _ip.Suspend();
            _ip.SelectedTool = ImageProcessor.Tool.Line2Line;
            _ip.Quality = 5m;
            _ip.Brightness = 100;
            _ip.Contrast = 100;
            _ip.WhiteClip = 5;
            _ip.UseThreshold = false;
            _ip.Threshold = 50;
            _ip.LineDirection = ImageProcessor.Direction.Horizontal;
            _ip.FillingDirection = ImageProcessor.Direction.None;
            _ip.UseSmoothing = false;
            _ip.Smoothing = 0m;
            _ip.UseOptimize = false;
            _ip.Optimize = 0.2m;
            _ip.UseSpotRemoval = true;
            _ip.SpotRemoval = 2;
            _ip.UseAdaptiveQuality = true;
            _ip.UseDownSampling = false;

            bool autoTrim = Settings.GetObject("Linux.RasterAutoTrim", true);
            AutoTrimOnOpenCheck.IsChecked = autoTrim;
            if (autoTrim)
                _ip.AutoTrim();

            float w = 100f;
            float h = _ip.WidthToHeight(w);
            _updatingSize = true;
            WidthNum.Value = (decimal)Math.Max(1f, w);
            HeightNum.Value = (decimal)Math.Max(1f, h);
            _updatingSize = false;

            _initialized = true;
            _ip.Resume();
            UpdateArrayLimits();

            Closed += (_, _) =>
            {
                ImageProcessor.PreviewReady -= OnPreviewReady;
                ImageProcessor.GenerationComplete -= OnGenerationComplete;
                _ip?.Dispose();
            };
        }

        private void OnPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_initialized) return;
            switch (PresetCombo.SelectedIndex)
            {
                case 1: // Grabado Line2Line
                    ToolCombo.SelectedItem = ImageProcessor.Tool.Line2Line;
                    SpeedNum.Value = 1500;
                    MaxPowerNum.Value = 800;
                    PassesNum.Value = 1;
                    LaserModeCombo.SelectedItem = "M4";
                    break;
                case 2: // Dithering
                    ToolCombo.SelectedItem = ImageProcessor.Tool.Dithering;
                    DitherCombo.SelectedItem = ImageTransform.DitheringMode.FloydSteinberg;
                    SpeedNum.Value = 1500;
                    MaxPowerNum.Value = 800;
                    PassesNum.Value = 1;
                    LaserModeCombo.SelectedItem = "M4";
                    break;
                case 3: // Photo-Vector Grabado
                    SharpCornersCheck.IsChecked = true;
                    OptimizeCurvesCheck.IsChecked = false;
                    ToolCombo.SelectedItem = ImageProcessor.Tool.Vectorize;
                    SpeedNum.Value = 1000;
                    MaxPowerNum.Value = 800;
                    PassesNum.Value = 1;
                    LaserModeCombo.SelectedItem = "M4";
                    break;
                case 4: // Photo-Vector Corte
                    SharpCornersCheck.IsChecked = true;
                    OptimizeCurvesCheck.IsChecked = false;
                    ToolCombo.SelectedItem = ImageProcessor.Tool.Vectorize;
                    SpeedNum.Value = 300;
                    MaxPowerNum.Value = 1000;
                    PassesNum.Value = 3;
                    LaserModeCombo.SelectedItem = "M3";
                    break;
                case 5: // Alta Fidelidad B&N (Formas Geometricas / Logos)
                    _ip.Suspend();
                    BrightnessSlider.Value = 100;
                    ContrastSlider.Value = 100;
                    WhiteClipSlider.Value = 0;
                    UseThresholdCheck.IsChecked = true;
                    ThresholdSlider.Value = 50;
                    SharpCornersCheck.IsChecked = true;
                    OptimizeCurvesCheck.IsChecked = false;
                    SpotRemovalNum.Value = 2;
                    AdaptiveQualityCheck.IsChecked = true;
                    VectorFillCombo.SelectedItem = ImageProcessor.Direction.None;
                    ToolCombo.SelectedItem = ImageProcessor.Tool.Vectorize;
                    SpeedNum.Value = 1000;
                    MaxPowerNum.Value = 800;
                    PassesNum.Value = 1;
                    LaserModeCombo.SelectedItem = "M4";
                    _ip.Resume();
                    OnParamChanged(null, null);
                    break;
            }
        }

        private void OnPreviewReady(System.Drawing.Image img)
        {
            if (img is not System.Drawing.Bitmap bmp) return;
            var sk = bmp.GetUnderlyingSKBitmap();
            if (sk == null) return;

            byte[] pngBytes;
            using (var skImg = SKImage.FromBitmap(sk))
            using (var data = skImg.Encode(SKEncodedImageFormat.Png, 90))
            {
                pngBytes = data.ToArray();
            }

            Dispatcher.UIThread.Post(() =>
            {
                using var ms = new MemoryStream(pngBytes);
                PreviewImage.Source = new global::Avalonia.Media.Imaging.Bitmap(ms);
            });
        }

        private void OnGenerationComplete(Exception ex)
        {
            Dispatcher.UIThread.Post(async () =>
            {
                if (ex != null)
                {
                    CreateBtn.IsEnabled = true;
                    ExportBtn.IsEnabled = true;
                    StatusLabel.Text = $"Error: {ex.Message}";
                    return;
                }

                // Apply multi-pass cutting and/or array tiling if requested
                int cols = (int)(ArrayColsNum.Value ?? 1);
                int rows = (int)(ArrayRowsNum.Value ?? 1);
                float gapX = (float)(ArrayGapXNum.Value ?? 5);
                float gapY = (float)(ArrayGapYNum.Value ?? 5);
                int passes = (int)(PassesNum.Value ?? 1);
                float zStep = (float)(ZStepNum.Value ?? 0);

                if (cols > 1 || rows > 1 || passes > 1)
                {
                    StatusLabel.Text = $"Aplicando matriz {cols}×{rows} y {passes} pasadas...";
                    int restEvery = (int)(RestEveryNum?.Value ?? 0);
                    int restSec = (int)(RestSecNum?.Value ?? 30);
                    var tiled = GCodeTransform.BuildArrayAndPasses(_core.LoadedFile, cols, rows, gapX, gapY, passes, zStep, restEvery, restSec);
                    GCodeTransform.LoadGCodeLinesIntoCore(_core, tiled, $"{_baseFileName}_{cols}x{rows}.nc");
                }

                if (PlacementCombo.SelectedIndex != 3 && _core.LoadedFile?.Range.DrawingRange.ValidRange == true)
                {
                    var mode = PlacementCombo.SelectedIndex switch
                    {
                        1 => GCodeTransform.PlacementMode.CenterAtZero,
                        2 => GCodeTransform.PlacementMode.CenterOnBed,
                        _ => GCodeTransform.PlacementMode.BottomLeftAtZero
                    };
                    var placed = GCodeTransform.ApplyPlacement(_core.LoadedFile, mode, 0, 0, MachineBedConfig.Load());
                    if (placed.Count > 0)
                        GCodeTransform.LoadGCodeLinesIntoCore(_core, placed, $"{_baseFileName}_placed.nc");
                }

                if (_exportAfterGenerate)
                {
                    var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Exportar G-Code (.nc)",
                        SuggestedFileName = $"{_baseFileName}.nc",
                        DefaultExtension = "nc",
                        FileTypeChoices = new[]
                        {
                            new FilePickerFileType("G-Code (*.nc, *.gcode)") { Patterns = new[] { "*.nc", "*.gcode", "*.tap" } }
                        }
                    });
                    var outPath = saveFile?.TryGetLocalPath();
                    if (!string.IsNullOrEmpty(outPath))
                    {
                        GCodeTransform.ExportGCodeToFile(_core.LoadedFile, outPath);
                    }
                }

                CreateBtn.IsEnabled = true;
                ExportBtn.IsEnabled = true;
                Close();
            });
        }

        private void OnParamChanged(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _ip == null) return;

            BrightnessVal.Text = ((int)BrightnessSlider.Value).ToString();
            ContrastVal.Text = ((int)ContrastSlider.Value).ToString();
            WhiteClipVal.Text = ((int)WhiteClipSlider.Value).ToString();

            _ip.Suspend();
            var selectedTool = ToolCombo.SelectedItem is ImageProcessor.Tool tool ? tool : ImageProcessor.Tool.Line2Line;
            _ip.SelectedTool = selectedTool;
            if (VectorizePanel != null)
                VectorizePanel.IsVisible = selectedTool == ImageProcessor.Tool.Vectorize;

            if (DitherCombo.SelectedItem is ImageTransform.DitheringMode dm) _ip.DitheringMode = dm;
            if (DirectionCombo.SelectedItem is ImageProcessor.Direction dir) _ip.LineDirection = dir;
            if (VectorFillCombo?.SelectedItem is ImageProcessor.Direction fillDir) _ip.FillingDirection = fillDir;
            if (QualityNum.Value.HasValue) _ip.Quality = QualityNum.Value.Value;
            _ip.Brightness = (int)BrightnessSlider.Value;
            _ip.Contrast = (int)ContrastSlider.Value;
            _ip.WhiteClip = (int)WhiteClipSlider.Value;
            _ip.UseThreshold = UseThresholdCheck.IsChecked == true;
            _ip.Threshold = (int)ThresholdSlider.Value;

            bool sharp = SharpCornersCheck?.IsChecked == true;
            if (SmoothingNum != null) SmoothingNum.IsEnabled = !sharp;
            _ip.UseSmoothing = !sharp;
            _ip.Smoothing = sharp ? 0m : (SmoothingNum?.Value ?? 0.5m);
            _ip.UseOptimize = OptimizeCurvesCheck?.IsChecked == true;
            _ip.Optimize = 0.2m;
            int spot = (int)(SpotRemovalNum?.Value ?? 2);
            _ip.UseSpotRemoval = spot > 0;
            _ip.SpotRemoval = spot;
            _ip.UseAdaptiveQuality = AdaptiveQualityCheck?.IsChecked == true;
            _ip.UseDownSampling = false;
            _ip.Interpolation = (selectedTool == ImageProcessor.Tool.Vectorize && sharp)
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

            _ip.Resume();
        }

        private void OnWidthChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_updatingSize || !_initialized || !e.NewValue.HasValue) return;
            _updatingSize = true;
            HeightNum.Value = (decimal)Math.Max(1f, _ip.WidthToHeight((float)e.NewValue.Value));
            _updatingSize = false;
            UpdateArrayLimits();
        }

        private void OnHeightChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_updatingSize || !_initialized || !e.NewValue.HasValue) return;
            _updatingSize = true;
            WidthNum.Value = (decimal)Math.Max(1f, _ip.HeightToWidht((float)e.NewValue.Value));
            _updatingSize = false;
            UpdateArrayLimits();
        }

        private void OnArrayLimitInputChanged(object sender, NumericUpDownValueChangedEventArgs e) => UpdateArrayLimits();

        private void UpdateArrayLimits()
        {
            if (ArrayColsNum == null || ArrayRowsNum == null || ArrayLimitLabel == null) return;
            double w = (double)(WidthNum?.Value ?? 100);
            double h = (double)(HeightNum?.Value ?? 100);
            double gx = (double)(ArrayGapXNum?.Value ?? 5);
            double gy = (double)(ArrayGapYNum?.Value ?? 5);

            var (maxCols, maxRows) = _bed.GetMaxArrayFit(w, h, gx, gy);
            ArrayColsNum.Maximum = maxCols;
            ArrayRowsNum.Maximum = maxRows;
            if (ArrayColsNum.Value > maxCols) ArrayColsNum.Value = maxCols;
            if (ArrayRowsNum.Value > maxRows) ArrayRowsNum.Value = maxRows;
            ArrayLimitLabel.Text = $"Límite en cama ({_bed.Width:0}×{_bed.Height:0} mm): máx {maxCols} × {maxRows} ({maxCols * maxRows} copias)";
        }

        private void SyncHeightFromAspect()
        {
            if (_ip == null) return;
            _updatingSize = true;
            HeightNum.Value = (decimal)Math.Max(1f, _ip.WidthToHeight((float)(WidthNum.Value ?? 100)));
            _updatingSize = false;
            UpdateArrayLimits();
        }

        private void OnAutoTrimToggle(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _ip == null) return;
            bool enabled = AutoTrimOnOpenCheck.IsChecked == true;
            Settings.SetObject("Linux.RasterAutoTrim", enabled);
            if (enabled)
                _ip.AutoTrim();
            else
                _ip.Revert();
            SyncHeightFromAspect();
        }

        private void OnRotateCW(object sender, RoutedEventArgs e) { _ip?.RotateCW(); SyncHeightFromAspect(); }
        private void OnRotateCCW(object sender, RoutedEventArgs e) { _ip?.RotateCCW(); SyncHeightFromAspect(); }
        private void OnFlipH(object sender, RoutedEventArgs e) => _ip?.FlipH();
        private void OnFlipV(object sender, RoutedEventArgs e) => _ip?.FlipV();
        private void OnInvert(object sender, RoutedEventArgs e) => _ip?.Invert();
        private void OnAutoTrim(object sender, RoutedEventArgs e) { _ip?.AutoTrim(); SyncHeightFromAspect(); }
        private void OnRevert(object sender, RoutedEventArgs e) { _ip?.Revert(); SyncHeightFromAspect(); }

        private void OnCancel(object sender, RoutedEventArgs e) => Close();

        private void OnBackToSvg(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_originalSvgPath)) return;
            Close();
            PlatformHost.UI?.ShowSvgImportDialog(_core, _originalSvgPath, _append);
        }

        private void OnCreate(object sender, RoutedEventArgs e)
        {
            _exportAfterGenerate = false;
            StartGenerate();
        }

        private void OnCreateAndExport(object sender, RoutedEventArgs e)
        {
            _exportAfterGenerate = true;
            StartGenerate();
        }

        private void StartGenerate()
        {
            if (_ip == null) return;
            CreateBtn.IsEnabled = false;
            ExportBtn.IsEnabled = false;
            StatusLabel.Text = "Generando G-Code...";

            _ip.MarkSpeed = (int)(SpeedNum.Value ?? 1000);
            _ip.BorderSpeed = _ip.MarkSpeed;
            _ip.MinPower = (int)(MinPowerNum.Value ?? 0);
            _ip.MaxPower = (int)(MaxPowerNum.Value ?? 1000);
            _ip.LaserOn = LaserModeCombo.SelectedItem as string ?? "M4";
            _ip.LaserOff = "M5";
            _ip.TargetSize = new SizeF((float)(WidthNum.Value ?? 100), (float)(HeightNum.Value ?? 100));
            _ip.TargetOffset = new PointF((float)(OffsetXNum.Value ?? 0), (float)(OffsetYNum.Value ?? 0));

            _ip.GenerateGCode();
        }
    }
}
