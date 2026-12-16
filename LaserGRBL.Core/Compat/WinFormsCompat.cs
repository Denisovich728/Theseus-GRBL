// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Drawing;
using System.IO;
using SkiaSharp;
using Svg.Skia;

namespace System.Windows.Forms
{
    public enum DialogResult
    {
        None = 0,
        OK = 1,
        Cancel = 2,
        Abort = 3,
        Retry = 4,
        Ignore = 5,
        Yes = 6,
        No = 7
    }

    public enum MessageBoxButtons
    {
        OK = 0,
        OKCancel = 1,
        AbortRetryIgnore = 2,
        YesNoCancel = 3,
        YesNo = 4,
        RetryCancel = 5
    }

    public enum MessageBoxDefaultButton
    {
        Button1 = 0,
        Button2 = 256,
        Button3 = 512
    }

    [Flags]
    public enum MouseButtons
    {
        None = 0,
        Left = 1048576,
        Right = 2097152,
        Middle = 4194304,
        XButton1 = 8388608,
        XButton2 = 16777216
    }

    public class MouseEventArgs : EventArgs
    {
        public MouseButtons Button { get; }
        public int Clicks { get; }
        public int X { get; }
        public int Y { get; }
        public int Delta { get; }

        public MouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta)
        {
            Button = button; Clicks = clicks; X = x; Y = y; Delta = delta;
        }
    }

    public sealed class Cursor
    {
        public static Cursor Current { get; set; }
    }

    public static class Cursors
    {
        public static Cursor Default { get; } = new Cursor();
        public static Cursor WaitCursor { get; } = new Cursor();
        public static Cursor Cross { get; } = new Cursor();
        public static Cursor Hand { get; } = new Cursor();
    }

    public enum MessageBoxIcon
    {
        None = 0,
        Hand = 16,
        Error = 16,
        Stop = 16,
        Question = 32,
        Exclamation = 48,
        Warning = 48,
        Asterisk = 64,
        Information = 64
    }

    [Flags]
    public enum Keys
    {
        None = 0,
        LButton = 1, RButton = 2, Cancel = 3, MButton = 4,
        Back = 8, Tab = 9, LineFeed = 10, Clear = 12, Return = 13, Enter = 13,
        ShiftKey = 16, ControlKey = 17, Menu = 18, Pause = 19, Capital = 20, CapsLock = 20,
        Escape = 27, Space = 32, PageUp = 33, Prior = 33, PageDown = 34, Next = 34,
        End = 35, Home = 36, Left = 37, Up = 38, Right = 39, Down = 40,
        Insert = 45, Delete = 46,
        D0 = 48, D1 = 49, D2 = 50, D3 = 51, D4 = 52, D5 = 53, D6 = 54, D7 = 55, D8 = 56, D9 = 57,
        A = 65, B = 66, C = 67, D = 68, E = 69, F = 70, G = 71, H = 72, I = 73, J = 74, K = 75, L = 76, M = 77,
        N = 78, O = 79, P = 80, Q = 81, R = 82, S = 83, T = 84, U = 85, V = 86, W = 87, X = 88, Y = 89, Z = 90,
        NumPad0 = 96, NumPad1 = 97, NumPad2 = 98, NumPad3 = 99, NumPad4 = 100,
        NumPad5 = 101, NumPad6 = 102, NumPad7 = 103, NumPad8 = 104, NumPad9 = 105,
        Multiply = 106, Add = 107, Separator = 108, Subtract = 109, Decimal = 110, Divide = 111,
        F1 = 112, F2 = 113, F3 = 114, F4 = 115, F5 = 116, F6 = 117, F7 = 118, F8 = 119, F9 = 120, F10 = 121, F11 = 122, F12 = 123,
        F13 = 124, F14 = 125, F15 = 126, F16 = 127, F17 = 128, F18 = 129, F19 = 130, F20 = 131, F21 = 132, F22 = 133, F23 = 134, F24 = 135,
        OemSemicolon = 186, Oemplus = 187, Oemcomma = 188, OemMinus = 189, OemPeriod = 190, OemQuestion = 191,
        Oemtilde = 192, OemOpenBrackets = 219, OemPipe = 220, OemCloseBrackets = 221, OemQuotes = 222,
        KeyCode = 65535,
        Modifiers = -65536,
        Shift = 65536,
        Control = 131072,
        Alt = 262144
    }

    public class Control
    {
        public bool InvokeRequired => LaserGRBL.PlatformHost.UI?.InvokeRequired ?? false;

        public IAsyncResult BeginInvoke(Delegate method, params object[] args)
        {
            LaserGRBL.PlatformHost.InvokeOnUi(() => method?.DynamicInvoke(args));
            return null;
        }

        public object Invoke(Delegate method, params object[] args)
        {
            object res = null;
            LaserGRBL.PlatformHost.InvokeOnUi(() => res = method?.DynamicInvoke(args));
            return res;
        }
    }

    public class Form : Control
    {
        public string Text { get; set; }
        public IntPtr Handle => IntPtr.Zero;
        public DialogResult ShowDialog(object owner = null) => DialogResult.Cancel;
        public void Close() { }
    }

    public class ProgressBar : Control
    {
        public IntPtr Handle => IntPtr.Zero;
        public int Value { get; set; }
        public int Maximum { get; set; } = 100;
        public int Minimum { get; set; } = 0;
    }

    public class KeysConverter
    {
        public string ConvertToString(object value) => value?.ToString() ?? string.Empty;
    }

    public static class MessageBox
    {
        public static DialogResult Show(string text, string caption = "LaserGRBL", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        {
            if (LaserGRBL.PlatformHost.UI == null) return DialogResult.OK;
            if (buttons == MessageBoxButtons.YesNo || buttons == MessageBoxButtons.OKCancel)
            {
                return LaserGRBL.PlatformHost.UI.Confirm(text, caption)
                    ? (buttons == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK)
                    : (buttons == MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.Cancel);
            }
            LaserGRBL.PlatformHost.UI.ShowMessage(text, caption, icon == MessageBoxIcon.Error);
            return DialogResult.OK;
        }

        public static DialogResult Show(object owner, string text, string caption = "LaserGRBL", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
            => Show(text, caption, buttons, icon);

        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton defaultButton)
            => Show(text, caption, buttons, icon);

        public static DialogResult Show(object owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton defaultButton)
            => Show(text, caption, buttons, icon);
    }

    public class OpenFileDialog : IDisposable
    {
        public string Title { get; set; }
        public string Filter { get; set; }
        public string FileName { get; set; }
        public string InitialDirectory { get; set; }
        public bool RestoreDirectory { get; set; }
        public bool CheckFileExists { get; set; }
        public bool AutoUpgradeEnabled { get; set; }
        public bool Multiselect { get; set; }
        public bool AddExtension { get; set; }

        public DialogResult ShowDialog(object owner = null)
        {
            var path = LaserGRBL.PlatformHost.UI?.ShowOpenFileDialog(Title, Filter, InitialDirectory);
            if (!string.IsNullOrEmpty(path))
            {
                FileName = path;
                return DialogResult.OK;
            }
            return DialogResult.Cancel;
        }

        public void Dispose() { }
    }

    public class SaveFileDialog : IDisposable
    {
        public string Title { get; set; }
        public string Filter { get; set; }
        public string FileName { get; set; }
        public string InitialDirectory { get; set; }
        public string DefaultExt { get; set; }
        public bool AddExtension { get; set; }
        public bool RestoreDirectory { get; set; }
        public bool AutoUpgradeEnabled { get; set; }

        public DialogResult ShowDialog(object owner = null)
        {
            var path = LaserGRBL.PlatformHost.UI?.ShowSaveFileDialog(Title, Filter, FileName);
            if (!string.IsNullOrEmpty(path))
            {
                FileName = path;
                return DialogResult.OK;
            }
            return DialogResult.Cancel;
        }

        public void Dispose() { }
    }

    public static class Application
    {
        public static event EventHandler ApplicationExit;
        public static string ExecutablePath => AppContext.BaseDirectory;
        public static string StartupPath => AppContext.BaseDirectory;
        public static void DoEvents() { }
        public static void RaiseApplicationExit() => ApplicationExit?.Invoke(null, EventArgs.Empty);
    }
}

namespace System.Media
{
    public class SoundPlayer : IDisposable
    {
        private readonly string _soundLocation;
        public SoundPlayer(string soundLocation) => _soundLocation = soundLocation;
        public void Play()
        {
            if (string.IsNullOrEmpty(_soundLocation)) return;
            LaserGRBL.PlatformHost.UI?.PlaySound(_soundLocation);
        }
        public void PlaySync() => Play();
        public void Dispose() { }
    }
}

namespace Svg
{
    /// <summary>
    /// Minimal Svg.SvgDocument compatibility wrapper backed by Svg.Skia,
    /// allowing GrblCore and Autotrace to rasterize SVG documents natively on Linux.
    /// </summary>
    public class SvgDocument
    {
        private readonly string _svgContent;

        public SvgDocument() => _svgContent = "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>";
        private SvgDocument(string content) => _svgContent = content ?? "";

        public static T FromSvg<T>(string svgContent) where T : SvgDocument
        {
            return (T)(object)new SvgDocument(svgContent);
        }

        public int Ppi { get; set; } = 96;

        public string GetXML() => _svgContent;

        public void Draw(Graphics g)
        {
            using var bmp = Draw();
            g?.DrawImage(bmp, 0, 0);
        }

        public void Draw(System.Drawing.Drawing2D.GraphicsPath path)
        {
            // Autotrace vector preview path fallback
        }

        public Bitmap Draw()
        {
            using var svg = new SKSvg();
            svg.FromSvg(_svgContent);
            if (svg.Picture == null)
                return new Bitmap(1, 1);

            var bounds = svg.Picture.CullRect;
            int w = Math.Max(1, (int)Math.Ceiling(bounds.Width));
            int h = Math.Max(1, (int)Math.Ceiling(bounds.Height));
            var bmp = new Bitmap(w, h);
            using var canvas = new SKCanvas(bmp.GetUnderlyingSKBitmap());
            canvas.Clear(SKColors.White);
            canvas.Translate(-bounds.Left, -bounds.Top);
            canvas.DrawPicture(svg.Picture);
            return bmp;
        }
    }
}
