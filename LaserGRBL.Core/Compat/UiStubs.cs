// SPDX-License-Identifier: GPL-3.0-or-later
// Theseus GRBL - Cross-platform Laser CNC Controller (Linux & Windows)
// Copyright (c) 2026 Felipe Denis C. (Denisovich728)
// Derivative work based on LaserGRBL - Copyright (c) 2016-2024 Diego Settimi (arkypita)
// Licensed under the GNU General Public License v3.0 or later. See LICENSE.md and NOTICE.md.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace System.Runtime.Remoting.Messaging
{
    public class AsyncResult : IAsyncResult
    {
        public object AsyncDelegate { get; set; }
        public object AsyncState { get; set; }
        public WaitHandle AsyncWaitHandle { get; set; }
        public bool CompletedSynchronously { get; set; }
        public bool IsCompleted { get; set; }
    }
}

namespace SharpGL.SceneGraph
{
    // Namespace shim for GrblFile.cs
}

namespace Tools
{
    public static class Protector
    {
        public static string Encrypt(string data, string entropy = null) => Protect(data, entropy);
        public static string Decrypt(string data, string entropy = null) => Unprotect(data, entropy);

        public static string Protect(string data, string entropy = null)
        {
            if (string.IsNullOrEmpty(data)) return data;
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(data));
        }

        public static string Unprotect(string data, string entropy = null)
        {
            if (string.IsNullOrEmpty(data)) return data;
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(data)); }
            catch { return data; }
        }
    }

    public static class FormsHelper
    {
        public static Form MainForm { get; } = new Form();
    }

    public class InputBoxResult
    {
        public string Text { get; set; }
        public DialogResult ReturnCode { get; set; }
    }

    public static class InputBox
    {
        public static InputBoxResult Show(object owner, string prompt, string title = "LaserGRBL", string defaultValue = "", object validator = null)
            => new InputBoxResult { Text = defaultValue, ReturnCode = DialogResult.Cancel };
    }
}

namespace LaserGRBL
{
    public static class GitHub
    {
        public static bool Updating { get; set; } = false;
        public static void CheckVersion() { }
    }

    public static class GrblPanel3D
    {
        public static bool Use3D { get; set; } = false;
        public static string CurrentVendor => "SkiaSharp";
        public static string CurrentRenderer => "Skia 2D/Linux";
        public static string CurrentGLVersion => "N/A";
        public static string GlDiagnosticMessage => "";
    }

    public static class SafetyCountdown
    {
        public static bool CanGo() => true;
        public static void Close() { }
    }

    public static class ResumeJobForm
    {
        public static int CreateAndShowDialog(Form parent, int exec, int sent, int target, GrblCore.DetectedIssue issue, bool homingEnabled, bool homingSuggested, out bool homing, bool wcoEnabled, bool wcoSuggested, out bool wco, GPoint lastWco)
        {
            homing = false;
            wco = false;
            return exec;
        }
    }

    public static class RunFromPositionForm
    {
        public static int CreateAndShowDialog(Form parent, int max, bool homingEnabled, out bool homing)
        {
            homing = false;
            return -1;
        }
    }

    public static class LaserSelector
    {
        public static string CreateAndShowDialog(Form parent) => null;
    }
}

namespace LaserGRBL.GrblEmulator
{
    public static class EmulatorUI
    {
        public static void ShowUI(string title) { }
    }
}

namespace LaserGRBL.RasterConverter
{
    public static class RasterToLaserForm
    {
        public static void CreateAndShowDialog(GrblCore core, string filename, bool append)
        {
            PlatformHost.UI?.ShowRasterImportDialog(core, filename, append);
        }
    }
}

namespace LaserGRBL.SvgConverter
{
    public static class SvgModeForm
    {
        public enum Mode { Vector, Raster, None }
        public static Mode CreateAndShow(string fcontent) => Mode.Vector;
    }

    public static class SvgToGCodeForm
    {
        public static void CreateAndShowDialog(GrblCore core, string filename, bool append)
        {
            PlatformHost.UI?.ShowSvgImportDialog(core, filename, append);
        }
    }
}

namespace LaserGRBL.Obj3D
{
    public class Object3DVertex
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public float Intensity { get; set; }
        public GrblCommand Command { get; set; }
    }

    public class Object3DDisplayList
    {
        public bool IsValid { get; private set; } = true;
        public List<Object3DVertex> Vertices { get; } = new List<Object3DVertex>();
        public void Invalidate() => IsValid = false;
    }
}

namespace LaserGRBL.UserControls
{
    public static class ThemeMgr
    {
        public static bool IsDark => ColorScheme.DarkScheme;
    }
}

namespace LaserGRBL.PSHelper
{
    public class MaterialDB
    {
        public static MaterialDB Load() => new MaterialDB();
    }
}

namespace LaserGRBL
{
    /// <summary>
    /// Headless bridge for GrblCore's PreviewForm reference (implemented/observed by Avalonia UI).
    /// </summary>
    public class PreviewForm
    {
        public class CustomButtonIB
        {
            public CustomButton CustomButton { get; set; }
            public bool EmulateMouseInside { get; set; }
            public void PerformMouseDown(MouseEventArgs e) { }
            public void PerformMouseUp(MouseEventArgs e) { }
            public void PerformClick(MouseEventArgs e = null) => OnClick?.Invoke(this, EventArgs.Empty);
            public event EventHandler OnClick;
        }

        public List<CustomButtonIB> CustomImageButtons { get; } = new List<CustomButtonIB>();
        public event Action<int> CustomButtonTriggered;
        public void TriggerCustomButton(int index) => CustomButtonTriggered?.Invoke(index);
    }

    /// <summary>
    /// Headless bridge for GrblCore's JogForm reference (implemented/observed by Avalonia UI).
    /// </summary>
    public class JogForm
    {
        public event Action<int> JogStepChanged;
        public event Action<int> JogSpeedChanged;
        public void ChangeJogStepIndexBy(int delta) => JogStepChanged?.Invoke(delta);
        public void ChangeJogSpeedIndexBy(int delta) => JogSpeedChanged?.Invoke(delta);
    }
}
