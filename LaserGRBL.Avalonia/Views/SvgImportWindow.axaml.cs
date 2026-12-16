// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LaserGRBL.LinuxTools;
using LaserGRBL.SvgConverter;
using SkiaSharp;
using Svg.Skia;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace LaserGRBL.Avalonia.Views
{
    public partial class SvgImportWindow : Window
    {
        private readonly GrblCore _core;
        private readonly string _filename;
        private readonly bool _append;
        private readonly bool _isDxf;
        private readonly MachineBedConfig _bed = MachineBedConfig.Load();
        private double _aspectRatio = 1.0;
        private double _nativeWidth = 100.0;
        private double _nativeHeight = 100.0;
        private int _rotationDeg = 0;
        private bool _flipH = false;
        private bool _flipV = false;
        private bool _updatingSize = false;
        private SKSvg _previewSvg;

        public SvgImportWindow(GrblCore core, string filename, bool append)
        {
            InitializeComponent();
            _core = core;
            _filename = filename;
            _append = append;
            _isDxf = Path.GetExtension(filename).Equals(".dxf", StringComparison.OrdinalIgnoreCase);

            FileLabel.Text = $"{(_isDxf ? "[DXF Corte]" : "[SVG Vector]")} {Path.GetFileName(filename)}";
            ColorFilterRow.IsVisible = !_isDxf;
            DxfScaleRow.IsVisible = _isDxf;
            OpenAsRasterBtn.IsVisible = !_isDxf;

            PresetCombo.ItemsSource = new[]
            {
                "Personalizado",
                "Grabado Vectorial (1000 mm/m, 1 pasada)",
                "Corte Cartón / Papel (600 mm/m, 1 pasada)",
                "Corte Madera 3mm (250 mm/m, 3 pasadas)",
                "Corte Acrílico / MDF (180 mm/m, 5 pasadas)"
            };
            PresetCombo.SelectedIndex = 0;

            PlacementCombo.ItemsSource = new[]
            {
                "Esquina Inf-Izq en (0,0)",
                "Empezar centrado en (0,0)",
                "Centrar en la Cama calibrada",
                "Usar Offset manual X/Y"
            };
            PlacementCombo.SelectedIndex = 0;

            LaserModeCombo.ItemsSource = new[] { "M4", "M3" };
            LaserModeCombo.SelectedIndex = _isDxf ? 1 : 0;

            ColorFilterCombo.ItemsSource = Enum.GetValues(typeof(ColorFilter));
            ColorFilterCombo.SelectedItem = ColorFilter.All;

            SpeedNum.Value = Settings.GetObject("GrayScaleConversion.VectorizeOptions.BorderSpeed", _isDxf ? 300 : 1000);
            PowerNum.Value = Settings.GetObject("GrayScaleConversion.Gcode.LaserOptions.PowerMax", 1000);

            if (!_isDxf)
            {
                InitSvgSize();
                RenderSvgPreview();
            }
            else
            {
                UseCustomSizeCheck.IsChecked = false;
                SvgPreviewBorder.IsVisible = false;
                Width = 490;
            }

            Closed += (_, _) => _previewSvg?.Dispose();
            UpdateArrayLimits();
        }

        private void InitSvgSize()
        {
            double w = 100.0, h = 100.0;
            try
            {
                _previewSvg = new SKSvg();
                _previewSvg.Load(_filename);
                if (_previewSvg.Picture != null && _previewSvg.Picture.CullRect.Width > 0.1f && _previewSvg.Picture.CullRect.Height > 0.1f)
                {
                    w = _previewSvg.Picture.CullRect.Width;
                    h = _previewSvg.Picture.CullRect.Height;
                }
            }
            catch { }

            try
            {
                var doc = XDocument.Load(_filename);
                var root = doc.Root;
                if (root != null)
                {
                    double aw = ParseSvgLen(root.Attribute("width")?.Value);
                    double ah = ParseSvgLen(root.Attribute("height")?.Value);
                    if (aw > 0 && ah > 0)
                    {
                        w = aw;
                        h = ah;
                    }
                    else
                    {
                        var vb = root.Attribute("viewBox")?.Value;
                        if (!string.IsNullOrWhiteSpace(vb))
                        {
                            var parts = vb.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length == 4
                                && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double vbw)
                                && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double vbh)
                                && vbw > 0 && vbh > 0)
                            {
                                w = vbw;
                                h = vbh;
                            }
                        }
                    }
                }
            }
            catch { }

            _nativeWidth = w;
            _nativeHeight = h;
            _aspectRatio = h > 0.001 ? w / h : 1.0;
            _updatingSize = true;
            WidthNum.Value = (decimal)Math.Clamp(w, 1.0, 3000.0);
            HeightNum.Value = (decimal)Math.Clamp(h, 1.0, 3000.0);
            _updatingSize = false;
        }

        private void RenderSvgPreview()
        {
            if (_isDxf || _previewSvg?.Picture == null) return;
            try
            {
                var bounds = _previewSvg.Picture.CullRect;
                float bw = Math.Max(1f, bounds.Width);
                float bh = Math.Max(1f, bounds.Height);
                bool swapped = (_rotationDeg % 180) != 0;
                float outW = swapped ? bh : bw;
                float outH = swapped ? bw : bh;

                float scale = Math.Clamp(600f / Math.Max(outW, outH), 0.25f, 25f);
                int pxW = Math.Clamp((int)Math.Ceiling(outW * scale), 64, 900);
                int pxH = Math.Clamp((int)Math.Ceiling(outH * scale), 64, 900);

                using var bmp = new SKBitmap(new SKImageInfo(pxW, pxH, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(bmp))
                {
                    canvas.Clear(SKColors.White);
                    canvas.Translate(pxW / 2f, pxH / 2f);
                    canvas.Scale(_flipH ? -scale : scale, _flipV ? -scale : scale);
                    canvas.RotateDegrees(_rotationDeg);
                    canvas.Translate(-(bounds.Left + bw / 2f), -(bounds.Top + bh / 2f));
                    canvas.DrawPicture(_previewSvg.Picture);
                }

                using var img = SKImage.FromBitmap(bmp);
                using var data = img.Encode(SKEncodedImageFormat.Png, 95);
                using var ms = new MemoryStream(data.ToArray());
                SvgPreviewImage.Source = new global::Avalonia.Media.Imaging.Bitmap(ms);

                string tx = (_rotationDeg == 0 && !_flipH && !_flipV)
                    ? "Original"
                    : $"Rot {_rotationDeg}°{(_flipH ? " + FlipH" : "")}{(_flipV ? " + FlipV" : "")}";
                PreviewInfoLabel.Text = $"Vector puro (sin distorsión) | Nativo: {_nativeWidth:0.#}×{_nativeHeight:0.#} | {tx}";
            }
            catch { }
        }

        private void OnRotateCW(object sender, RoutedEventArgs e) => ApplyQuarterTurn(90);
        private void OnRotateCCW(object sender, RoutedEventArgs e) => ApplyQuarterTurn(270);

        private void ApplyQuarterTurn(int deltaDeg)
        {
            _rotationDeg = (_rotationDeg + deltaDeg) % 360;
            double curW = (double)(WidthNum.Value ?? 100);
            double curH = (double)(HeightNum.Value ?? 100);
            _aspectRatio = curW > 0.001 ? curH / curW : 1.0;
            _updatingSize = true;
            WidthNum.Value = (decimal)Math.Clamp(curH, 1.0, 3000.0);
            HeightNum.Value = (decimal)Math.Clamp(curW, 1.0, 3000.0);
            _updatingSize = false;
            RenderSvgPreview();
            UpdateArrayLimits();
        }

        private void OnFlipH(object sender, RoutedEventArgs e)
        {
            _flipH = !_flipH;
            RenderSvgPreview();
        }

        private void OnFlipV(object sender, RoutedEventArgs e)
        {
            _flipV = !_flipV;
            RenderSvgPreview();
        }

        private void OnResetOriginalSize(object sender, RoutedEventArgs e)
        {
            bool swapped = (_rotationDeg % 180) != 0;
            double w = swapped ? _nativeHeight : _nativeWidth;
            double h = swapped ? _nativeWidth : _nativeHeight;
            _aspectRatio = h > 0.001 ? w / h : 1.0;
            _updatingSize = true;
            WidthNum.Value = (decimal)Math.Clamp(w, 1.0, 3000.0);
            HeightNum.Value = (decimal)Math.Clamp(h, 1.0, 3000.0);
            _updatingSize = false;
            UpdateArrayLimits();
        }

        private void OnResetTransform(object sender, RoutedEventArgs e)
        {
            _rotationDeg = 0;
            _flipH = false;
            _flipV = false;
            OnResetOriginalSize(sender, e);
            RenderSvgPreview();
        }

        private static double ParseSvgLen(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return 0;
            var numStr = new string(raw.TakeWhile(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            return double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0;
        }

        private void OnWidthChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_updatingSize || !e.NewValue.HasValue) return;
            if (KeepAspectCheck?.IsChecked == true)
            {
                _updatingSize = true;
                HeightNum.Value = (decimal)Math.Clamp((double)e.NewValue.Value / _aspectRatio, 1.0, 3000.0);
                _updatingSize = false;
            }
            UpdateArrayLimits();
        }

        private void OnHeightChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (_updatingSize || !e.NewValue.HasValue) return;
            if (KeepAspectCheck?.IsChecked == true)
            {
                _updatingSize = true;
                WidthNum.Value = (decimal)Math.Clamp((double)e.NewValue.Value * _aspectRatio, 1.0, 3000.0);
                _updatingSize = false;
            }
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

        private void OnPlacementChanged(object sender, SelectionChangedEventArgs e)
        {
            if (OffsetRow != null)
                OffsetRow.IsVisible = PlacementCombo.SelectedIndex == 3;
        }

        private void OnPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            switch (PresetCombo.SelectedIndex)
            {
                case 1:
                    SpeedNum.Value = 1000; PowerNum.Value = 800; PassesNum.Value = 1; LaserModeCombo.SelectedItem = "M4";
                    break;
                case 2:
                    SpeedNum.Value = 600; PowerNum.Value = 1000; PassesNum.Value = 1; LaserModeCombo.SelectedItem = "M3";
                    break;
                case 3:
                    SpeedNum.Value = 250; PowerNum.Value = 1000; PassesNum.Value = 3; LaserModeCombo.SelectedItem = "M3";
                    break;
                case 4:
                    SpeedNum.Value = 180; PowerNum.Value = 1000; PassesNum.Value = 5; LaserModeCombo.SelectedItem = "M3";
                    break;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => Close();

        private void OnOpenAsRaster(object sender, RoutedEventArgs e)
        {
            if (_isDxf) return;
            try
            {
                using var svg = new SKSvg();
                svg.Load(_filename);
                if (svg.Picture == null)
                {
                    PlatformHost.UI?.ShowMessage("No se pudo rasterizar el archivo SVG.", "Error SVG", isError: true);
                    return;
                }

                var bounds = svg.Picture.CullRect;
                float bw = Math.Max(1f, bounds.Width);
                float bh = Math.Max(1f, bounds.Height);
                float maxDim = Math.Max(bw, bh);
                float scale = Math.Clamp(1200f / maxDim, 1f, 40f);

                int pxW = Math.Clamp((int)Math.Ceiling(bw * scale), 200, 2400);
                int pxH = Math.Clamp((int)Math.Ceiling(bh * scale), 200, 2400);

                using var bmp = new SKBitmap(new SKImageInfo(pxW, pxH, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(bmp))
                {
                    canvas.Clear(SKColors.White);
                    canvas.Scale(scale);
                    canvas.Translate(-bounds.Left, -bounds.Top);
                    canvas.DrawPicture(svg.Picture);
                }

                string pngPath = Path.Combine(GrblCore.TempPath, Path.GetFileNameWithoutExtension(_filename) + "_raster.png");
                using (var img = SKImage.FromBitmap(bmp))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Open(pngPath, FileMode.Create, FileAccess.Write))
                {
                    data.SaveTo(fs);
                }

                Close();
                PlatformHost.UI?.ShowRasterImportDialog(_core, pngPath, _append, _filename);
            }
            catch (Exception ex)
            {
                PlatformHost.UI?.ShowMessage($"Error al rasterizar SVG: {ex.Message}", "Error SVG", isError: true);
            }
        }

        private async void OnCreate(object sender, RoutedEventArgs e) => await GenerateAsync(false);
        private async void OnCreateAndExport(object sender, RoutedEventArgs e) => await GenerateAsync(true);

        private async Task GenerateAsync(bool exportFile)
        {
            int speed = (int)(SpeedNum.Value ?? 400);
            int power = (int)(PowerNum.Value ?? 1000);
            string laserOn = LaserModeCombo.SelectedItem as string ?? "M4";
            int passes = (int)(PassesNum.Value ?? 1);
            float zStep = (float)(ZStepNum.Value ?? 0);
            float ox = (float)(OffsetXNum.Value ?? 0);
            float oy = (float)(OffsetYNum.Value ?? 0);
            int cols = (int)(ArrayColsNum.Value ?? 1);
            int rows = (int)(ArrayRowsNum.Value ?? 1);
            float gapX = (float)(ArrayGapXNum.Value ?? 5);
            float gapY = (float)(ArrayGapYNum.Value ?? 5);
            string baseName = Path.GetFileNameWithoutExtension(_filename);

            if (_isDxf)
            {
                var opt = new DxfToGCode.CutOptions
                {
                    FeedRate = speed,
                    PowerMax = power,
                    LaserOn = laserOn,
                    LaserOff = "M5",
                    Passes = passes,
                    ZStepPerPass = zStep,
                    Scale = (float)(DxfScaleNum.Value ?? 1.0m),
                    OffsetX = 0,
                    OffsetY = 0
                };
                var lines = DxfToGCode.ConvertFile(_filename, opt);
                GCodeTransform.LoadGCodeLinesIntoCore(_core, lines, $"{baseName}.nc");
            }
            else
            {
                Settings.SetObject("GrayScaleConversion.VectorizeOptions.BorderSpeed", speed);
                Settings.SetObject("GrayScaleConversion.Gcode.LaserOptions.PowerMax", power);
                Settings.SetObject("GrayScaleConversion.Gcode.LaserOptions.LaserOn", laserOn);
                Settings.SetObject("GrayScaleConversion.Gcode.LaserOptions.LaserOff", "M5");
                Settings.SetObject("GrayScaleConversion.Gcode.LaserOptions.Passes", 1);

                var tcs = new TaskCompletionSource<bool>();
                void Handler(long elapsed, string f) => tcs.TrySetResult(true);
                _core.OnFileLoaded += Handler;
                try
                {
                    var filter = ColorFilterCombo.SelectedItem is ColorFilter cf ? cf : ColorFilter.All;
                    _core.LoadedFile.LoadImportedSVG(_filename, _append, _core, filter);
                    await Task.WhenAny(tcs.Task, Task.Delay(10000));
                }
                finally
                {
                    _core.OnFileLoaded -= Handler;
                }
            }

            if (_rotationDeg != 0 || _flipH || _flipV)
            {
                var xformed = GCodeTransform.TransformGeometry(_core.LoadedFile, _rotationDeg, _flipH, _flipV);
                if (xformed.Count > 0)
                    GCodeTransform.LoadGCodeLinesIntoCore(_core, xformed, $"{baseName}_xform.nc");
            }

            if (UseCustomSizeCheck.IsChecked == true && _core.LoadedFile.Range.DrawingRange.ValidRange)
            {
                double tw = (double)(WidthNum.Value ?? 100);
                double th = (double)(HeightNum.Value ?? 100);
                bool uniform = KeepAspectCheck.IsChecked == true;
                var scaled = GCodeTransform.ScaleToSize(_core.LoadedFile, tw, th, uniformAspect: uniform);
                GCodeTransform.LoadGCodeLinesIntoCore(_core, scaled, $"{baseName}_scaled.nc");
            }

            if (cols > 1 || rows > 1 || (!_isDxf && passes > 1))
            {
                int extraPasses = _isDxf ? 1 : passes;
                int restEvery = (int)(RestEveryNum?.Value ?? 0);
                int restSec = (int)(RestSecNum?.Value ?? 30);
                var tiled = GCodeTransform.BuildArrayAndPasses(_core.LoadedFile, cols, rows, gapX, gapY, extraPasses, zStep, restEvery, restSec);
                GCodeTransform.LoadGCodeLinesIntoCore(_core, tiled, $"{baseName}_{cols}x{rows}.nc");
            }

            var mode = PlacementCombo.SelectedIndex switch
            {
                1 => GCodeTransform.PlacementMode.CenterAtZero,
                2 => GCodeTransform.PlacementMode.CenterOnBed,
                3 => GCodeTransform.PlacementMode.ManualOffset,
                _ => GCodeTransform.PlacementMode.BottomLeftAtZero
            };
            var placed = GCodeTransform.ApplyPlacement(_core.LoadedFile, mode, ox, oy, MachineBedConfig.Load());
            if (placed.Count > 0)
                GCodeTransform.LoadGCodeLinesIntoCore(_core, placed, $"{baseName}_final.nc");

            if (exportFile)
            {
                var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Exportar G-Code (.nc)",
                    SuggestedFileName = $"{baseName}.nc",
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

            Close();
        }
    }
}
