// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LaserGRBL.Avalonia.Views
{
    public partial class GrblConfigWindow : Window
    {
        private static readonly Regex ParamLineRegex = new Regex(@"\$(?<num>\d+)\s*=\s*(?<val>[^\s\(\r\n]+)", RegexOptions.Compiled);

        private readonly GrblCore _core;
        private readonly Dictionary<int, (TextBox box, string orig)> _editors = new Dictionary<int, (TextBox, string)>();

        public GrblConfigWindow(GrblCore core)
        {
            InitializeComponent();
            _core = core;
            LoadFromCore();
            Opened += async (_, _) =>
            {
                if (_core != null && _core.IsConnected)
                    await ReadFromMachineAsync();
            };
        }

        private void LoadFromCore()
        {
            var dict = new SortedDictionary<int, (string val, string name, string unit)>();
            var conf = GrblCore.Configuration;
            if (conf != null && conf.Count > 0)
            {
                foreach (var kv in conf.ToList())
                    dict[kv.Number] = (kv.Value ?? "", kv.Parameter ?? "", kv.Unit ?? "");
            }
            RenderParams(dict);
        }

        private async Task ReadFromMachineAsync()
        {
            if (_core == null || !_core.IsConnected)
            {
                StatusText.Text = "Conecta la grabadora para leer los parámetros $$.";
                return;
            }

            StatusText.Text = "Leyendo parámetros $$ de la máquina...";
            int before = _core.Executed;
            _core.EnqueueCommand(new GrblCommand("$$"));
            await Task.Delay(750);

            var dict = new SortedDictionary<int, (string val, string name, string unit)>();
            var conf = GrblCore.Configuration;
            if (conf != null)
            {
                foreach (var kv in conf.ToList())
                    dict[kv.Number] = (kv.Value ?? "", kv.Parameter ?? "", kv.Unit ?? "");
            }

            int total = _core.Executed;
            int start = Math.Max(0, Math.Min(before, total - 80));
            int count = Math.Max(0, total - start);
            if (count > 0)
            {
                var rows = _core.SentCommand(start, count);
                if (rows != null)
                {
                    foreach (var r in rows)
                    {
                        string text = r.GetDecodedMessage() ?? "";
                        foreach (Match m in ParamLineRegex.Matches(text))
                        {
                            if (int.TryParse(m.Groups["num"].Value, out int num))
                            {
                                string val = m.Groups["val"].Value;
                                string name = "";
                                string unit = "";
                                try
                                {
                                    name = CSVD.Settings.GetItem(num.ToString(), 0) ?? "";
                                    unit = CSVD.Settings.GetItem(num.ToString(), 1) ?? "";
                                }
                                catch { }
                                dict[num] = (val, name, unit);
                            }
                        }
                    }
                }
            }

            RenderParams(dict);
        }

        private void RenderParams(SortedDictionary<int, (string val, string name, string unit)> dict)
        {
            ParamsPanel.Children.Clear();
            _editors.Clear();

            if (dict.Count == 0)
            {
                StatusText.Text = "Sin parámetros cargados. Conecta la grabadora y pulsa '⟳ Leer de la máquina ($$)'.";
                return;
            }

            StatusText.Text = $"{dict.Count} parámetros GRBL cargados.";

            foreach (var kv in dict)
            {
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("55,250,120,*"),
                    Margin = new Thickness(0, 2)
                };

                var tbNum = new TextBlock { Text = $"${kv.Key}", VerticalAlignment = VerticalAlignment.Center, FontWeight = global::Avalonia.Media.FontWeight.SemiBold };
                var tbName = new TextBlock { Text = kv.Value.name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = global::Avalonia.Media.TextTrimming.CharacterEllipsis };
                var boxVal = new TextBox { Text = kv.Value.val, Margin = new Thickness(4, 0) };
                var tbUnit = new TextBlock { Text = kv.Value.unit, VerticalAlignment = VerticalAlignment.Center, Foreground = global::Avalonia.Media.Brushes.Gray, Margin = new Thickness(6, 0, 0, 0) };

                Grid.SetColumn(tbNum, 0);
                Grid.SetColumn(tbName, 1);
                Grid.SetColumn(boxVal, 2);
                Grid.SetColumn(tbUnit, 3);

                row.Children.Add(tbNum);
                row.Children.Add(tbName);
                row.Children.Add(boxVal);
                row.Children.Add(tbUnit);

                ParamsPanel.Children.Add(row);
                _editors[kv.Key] = (boxVal, kv.Value.val);
            }
        }

        private async void OnRefresh(object sender, RoutedEventArgs e)
        {
            await ReadFromMachineAsync();
        }

        private void OnWrite(object sender, RoutedEventArgs e)
        {
            if (_core == null || !_core.IsConnected)
            {
                StatusText.Text = "Conecta la grabadora para escribir parámetros.";
                return;
            }

            int changed = 0;
            var updated = new Dictionary<int, (TextBox box, string orig)>();
            foreach (var kv in _editors)
            {
                var newVal = kv.Value.box.Text?.Trim();
                if (!string.IsNullOrEmpty(newVal) && newVal != kv.Value.orig)
                {
                    _core.EnqueueCommand(new GrblCommand($"${kv.Key}={newVal}"));
                    updated[kv.Key] = (kv.Value.box, newVal);
                    changed++;
                }
                else
                {
                    updated[kv.Key] = kv.Value;
                }
            }
            _editors.Clear();
            foreach (var kv in updated) _editors[kv.Key] = kv.Value;

            StatusText.Text = changed > 0 ? $"✓ Enviados {changed} cambios a GRBL EEPROM." : "Sin cambios pendientes.";
        }

        private async void OnSendManualParam(object sender, RoutedEventArgs e)
        {
            var txt = ManualParamBox.Text?.Trim();
            if (string.IsNullOrEmpty(txt) || _core == null || !_core.IsConnected) return;
            _core.EnqueueCommand(new GrblCommand(txt));
            ManualParamBox.Text = "";
            await ReadFromMachineAsync();
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
