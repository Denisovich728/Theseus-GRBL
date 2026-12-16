// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LaserGRBL.LinuxTools;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace LaserGRBL.Avalonia.Views
{
    public partial class ArraySeriesWindow : Window
    {
        private readonly GrblCore _core;
        private readonly MachineBedConfig _bed;
        private readonly List<string> _singlePieceLines;
        private readonly Action<bool> _setInternalLoad;
        private readonly double _pieceW;
        private readonly double _pieceH;
        private bool _updatingLimits = false;

        public ArraySeriesWindow(GrblCore core, MachineBedConfig bed, List<string> singlePieceLines, Action<bool> setInternalLoad)
        {
            InitializeComponent();
            _core = core;
            _bed = bed;
            _singlePieceLines = singlePieceLines;
            _setInternalLoad = setInternalLoad;

            PlacementCombo.ItemsSource = new[]
            {
                "Esquina Inf-Izq en (0,0)",
                "Centrar bloque en (0,0)",
                "Centrar bloque en la Cama calibrada"
            };
            PlacementCombo.SelectedIndex = 0;

            // Measure single piece size
            var tempFile = new GrblFile();
            if (_singlePieceLines != null && _singlePieceLines.Count > 0)
            {
                string tmp = Path.Combine(GrblCore.TempPath, "array_measure.nc");
                File.WriteAllLines(tmp, _singlePieceLines);
                GCodeTransform.LoadFileSync(tempFile, tmp);
            }
            if (tempFile.Range.DrawingRange.ValidRange)
            {
                var r = tempFile.Range.DrawingRange;
                _pieceW = (double)(r.X.Max - r.X.Min);
                _pieceH = (double)(r.Y.Max - r.Y.Min);
            }
            else if (_core.LoadedFile?.Range.DrawingRange.ValidRange == true)
            {
                var r = _core.LoadedFile.Range.DrawingRange;
                _pieceW = (double)(r.X.Max - r.X.Min);
                _pieceH = (double)(r.Y.Max - r.Y.Min);
            }

            UpdateSummary();
        }

        private void OnParamsChanged(object sender, NumericUpDownValueChangedEventArgs e)
        {
            if (!_updatingLimits)
                UpdateSummary();
        }

        private void OnFillBed(object sender, RoutedEventArgs e)
        {
            _updatingLimits = true;
            ColsNum.Value = ColsNum.Maximum;
            RowsNum.Value = RowsNum.Maximum;
            _updatingLimits = false;
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            if (SummaryText == null) return;

            double gx = (double)(GapXNum.Value ?? 0);
            double gy = (double)(GapYNum.Value ?? 0);

            if (_bed != null)
            {
                var (maxCols, maxRows) = _bed.GetMaxArrayFit(_pieceW, _pieceH, gx, gy);
                _updatingLimits = true;
                ColsNum.Maximum = maxCols;
                RowsNum.Maximum = maxRows;
                if (ColsNum.Value > maxCols) ColsNum.Value = maxCols;
                if (RowsNum.Value > maxRows) RowsNum.Value = maxRows;
                _updatingLimits = false;
            }

            int cols = (int)(ColsNum.Value ?? 1);
            int rows = (int)(RowsNum.Value ?? 1);
            int passes = (int)(PassesNum.Value ?? 1);
            int restEvery = (int)(RestEveryNum?.Value ?? 0);
            int restSec = (int)(RestSecNum?.Value ?? 30);

            double totalW = cols * _pieceW + Math.Max(0, cols - 1) * gx;
            double totalH = rows * _pieceH + Math.Max(0, rows - 1) * gy;

            string maxInfo = _bed != null
                ? $"\nMáx en cama ({_bed.Width:0}×{_bed.Height:0} mm): {(int)ColsNum.Maximum} × {(int)RowsNum.Maximum} ({(int)ColsNum.Maximum * (int)RowsNum.Maximum} pzs)"
                : "";
            string restInfo = restEvery > 0 ? $"  |  Descanso: {restSec}s cada {restEvery} pzs" : "";

            SummaryText.Text = $"Pieza: {_pieceW:0.0} × {_pieceH:0.0} mm  |  Copias: {cols * rows} ({cols}×{rows})  |  Pasadas: {passes}{restInfo}\n" +
                               $"Tamaño total: {totalW:0.0} × {totalH:0.0} mm{maxInfo}";

            if (_bed != null && (totalW > _bed.Width + 0.05 || totalH > _bed.Height + 0.05))
                WarningText.Text = $"⚠ El bloque ({totalW:0.0} × {totalH:0.0} mm) supera el área de cama ({_bed.Width:0.0} × {_bed.Height:0.0} mm).";
            else
                WarningText.Text = "";
        }

        private void OnCancel(object sender, RoutedEventArgs e) => Close();

        private void OnRestoreSingle(object sender, RoutedEventArgs e)
        {
            if (_singlePieceLines == null || _singlePieceLines.Count == 0)
            {
                Close();
                return;
            }
            _setInternalLoad?.Invoke(true);
            try
            {
                GCodeTransform.LoadGCodeLinesIntoCore(_core, _singlePieceLines, "single_piece.nc");
            }
            finally
            {
                _setInternalLoad?.Invoke(false);
            }
            Close();
        }

        private void OnApply(object sender, RoutedEventArgs e)
        {
            ApplyArray();
            Close();
        }

        private async void OnApplyAndExport(object sender, RoutedEventArgs e)
        {
            ApplyArray();
            var saveFile = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Exportar Serie G-Code (.nc)",
                SuggestedFileName = $"serie_{ColsNum.Value}x{RowsNum.Value}.nc",
                DefaultExtension = "nc",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("G-Code (*.nc, *.gcode)") { Patterns = new[] { "*.nc", "*.gcode", "*.tap" } }
                }
            });
            var outPath = saveFile?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(outPath))
                GCodeTransform.ExportGCodeToFile(_core.LoadedFile, outPath);
            Close();
        }

        private void ApplyArray()
        {
            int cols = (int)(ColsNum.Value ?? 1);
            int rows = (int)(RowsNum.Value ?? 1);
            float gapX = (float)(GapXNum.Value ?? 5);
            float gapY = (float)(GapYNum.Value ?? 5);
            int passes = (int)(PassesNum.Value ?? 1);
            float zStep = (float)(ZStepNum.Value ?? 0);
            int restEvery = (int)(RestEveryNum?.Value ?? 0);
            int restSec = (int)(RestSecNum?.Value ?? 30);

            _setInternalLoad?.Invoke(true);
            try
            {
                // Restore single piece first so repeated edits never multiply existing arrays
                if (_singlePieceLines != null && _singlePieceLines.Count > 0)
                    GCodeTransform.LoadGCodeLinesIntoCore(_core, _singlePieceLines, "single_base.nc");

                // Normalize single piece to (0,0) before tiling
                var aligned = GCodeTransform.ApplyPlacement(_core.LoadedFile, GCodeTransform.PlacementMode.BottomLeftAtZero, 0, 0, _bed);
                if (aligned.Count > 0)
                    GCodeTransform.LoadGCodeLinesIntoCore(_core, aligned, "single_zeroed.nc");

                var tiled = GCodeTransform.BuildArrayAndPasses(_core.LoadedFile, cols, rows, gapX, gapY, passes, zStep, restEvery, restSec);
                GCodeTransform.LoadGCodeLinesIntoCore(_core, tiled, $"serie_{cols}x{rows}.nc");

                var mode = PlacementCombo.SelectedIndex switch
                {
                    1 => GCodeTransform.PlacementMode.CenterAtZero,
                    2 => GCodeTransform.PlacementMode.CenterOnBed,
                    _ => GCodeTransform.PlacementMode.BottomLeftAtZero
                };
                var placed = GCodeTransform.ApplyPlacement(_core.LoadedFile, mode, 0, 0, _bed);
                if (placed.Count > 0)
                    GCodeTransform.LoadGCodeLinesIntoCore(_core, placed, $"serie_{cols}x{rows}_final.nc");
            }
            finally
            {
                _setInternalLoad?.Invoke(false);
            }
        }
    }
}
