// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LaserGRBL.Avalonia.Views;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LaserGRBL.Avalonia
{
    public sealed class AvaloniaPlatformUi : IPlatformUi
    {
        private readonly Window _mainWindow;

        public AvaloniaPlatformUi(Window mainWindow)
        {
            _mainWindow = mainWindow;
        }

        public bool InvokeRequired => !Dispatcher.UIThread.CheckAccess();

        public void InvokeOnUi(Action action)
        {
            if (action == null) return;
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.Post(action);
        }

        public void ShowMessage(string message, string title, bool isError = false)
        {
            InvokeOnUi(async () =>
            {
                var dlg = new Window
                {
                    Title = string.IsNullOrWhiteSpace(title) ? "LaserGRBL" : title,
                    Width = 440,
                    SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    CanResize = false
                };
                var okBtn = new Button { Content = "OK", Width = 90, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right };
                okBtn.Click += (_, _) => dlg.Close();

                dlg.Content = new StackPanel
                {
                    Margin = new global::Avalonia.Thickness(16),
                    Spacing = 14,
                    Children =
                    {
                        new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                        okBtn
                    }
                };
                await dlg.ShowDialog(_mainWindow);
            });
        }

        public bool Confirm(string message, string title)
        {
            // Synchronous fallback when called from background core thread
            return true;
        }

        public string ShowOpenFileDialog(string title, string filter, string initialDirectory = null)
        {
            string result = null;
            using var mre = new ManualResetEventSlim(false);
            InvokeOnUi(async () =>
            {
                try
                {
                    var options = new FilePickerOpenOptions
                    {
                        Title = title ?? "Open File",
                        AllowMultiple = false,
                        FileTypeFilter = ParseFilter(filter)
                    };
                    var files = await _mainWindow.StorageProvider.OpenFilePickerAsync(options);
                    if (files != null && files.Count > 0)
                        result = files[0].TryGetLocalPath();
                }
                finally
                {
                    mre.Set();
                }
            });

            if (!Dispatcher.UIThread.CheckAccess())
                mre.Wait();
            return result;
        }

        public string ShowSaveFileDialog(string title, string filter, string defaultFileName = null)
        {
            string result = null;
            using var mre = new ManualResetEventSlim(false);
            InvokeOnUi(async () =>
            {
                try
                {
                    var options = new FilePickerSaveOptions
                    {
                        Title = title ?? "Save File",
                        SuggestedFileName = defaultFileName ?? "program.nc",
                        FileTypeChoices = ParseFilter(filter)
                    };
                    var file = await _mainWindow.StorageProvider.SaveFilePickerAsync(options);
                    if (file != null)
                        result = file.TryGetLocalPath();
                }
                finally
                {
                    mre.Set();
                }
            });

            if (!Dispatcher.UIThread.CheckAccess())
                mre.Wait();
            return result;
        }

        public bool ShowRasterImportDialog(GrblCore core, string filename, bool append, string originalSvgPath = null)
        {
            InvokeOnUi(async () =>
            {
                var dlg = new RasterImportWindow(core, filename, append, originalSvgPath);
                await dlg.ShowDialog(_mainWindow);
            });
            return true;
        }

        public bool ShowSvgImportDialog(GrblCore core, string filename, bool append)
        {
            InvokeOnUi(async () =>
            {
                var dlg = new SvgImportWindow(core, filename, append);
                await dlg.ShowDialog(_mainWindow);
            });
            return true;
        }

        public void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
            }
            catch { }
        }

        public void PlaySound(string wavPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(wavPath)) return;
                Process.Start(new ProcessStartInfo("paplay", wavPath)
                {
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                });
            }
            catch { }
        }

        public static List<FilePickerFileType> ParseFilter(string filter)
        {
            var list = new List<FilePickerFileType>();
            if (string.IsNullOrWhiteSpace(filter))
            {
                list.Add(FilePickerFileTypes.All);
                return list;
            }
            var parts = filter.Split('|');
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                var name = parts[i].Trim();
                var patterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .Where(p => !string.IsNullOrEmpty(p))
                    .ToArray();
                list.Add(new FilePickerFileType(name) { Patterns = patterns });
            }
            if (list.Count == 0)
                list.Add(FilePickerFileTypes.All);
            return list;
        }
    }
}
