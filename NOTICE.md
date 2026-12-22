# NOTICE — Modificaciones y Acreditación (GNU GPLv3 §5(a))

- **Obra derivada (Theseus GRBL)**: Copyright © 2026 **Felipe Denis C.** (`Denisovich728`)
- **Obra original (LaserGRBL)**: Copyright © 2016–2024 **Diego Settimi** (`arkypita`) — <https://github.com/arkypita/LaserGRBL>
- **Licencia**: GNU General Public License v3.0 (`LICENSE.md`)

**Theseus GRBL** es una obra derivada de **[LaserGRBL](https://github.com/arkypita/LaserGRBL)**, distribuida bajo la licencia **GNU General Public License v3.0** (`LICENSE.md`).

De conformidad con la **Sección 5(a) de la GPLv3**, a continuación se detallan las modificaciones realizadas sobre el código fuente original de LaserGRBL y los módulos añadidos para soporte nativo multiplataforma (Linux + Windows):

---

## 1. Archivos originales modificados (guardias `#if LINUX_PORT`)

Los archivos originales dentro de `LaserGRBL/` conservan la lógica primaria intacta y únicamente incorporan guardias de compilación condicional `#if LINUX_PORT` donde existían dependencias exclusivas de Win32 / .NET Framework:

| Archivo original | Cambio realizado bajo `#if LINUX_PORT` |
| :--- | :--- |
| `LaserGRBL/Core/GrblCore.cs` | Adaptación de consulta de puertos serie/CH340 sin `System.Management` (WMI de Windows) y retorno progresivo suave al origen en `OnJobEnd()`. |
| `LaserGRBL/Settings.cs` | Persistencia JSON (`Newtonsoft.Json`) en `~/.config/LaserGRBL` (Linux) / `AppData` (Windows) en lugar de `BinaryFormatter`. |
| `LaserGRBL/Tools/Serializer.cs` | Sustitución de `BinaryFormatter` obsoleto en .NET 10 por serialización segura compatible. |
| `LaserGRBL/Tools/HiResTimer.cs` | Temporizador de alta resolución basado en `System.Diagnostics.Stopwatch` en lugar de `winmm.dll`. |
| `LaserGRBL/Tools/TaskScheduler.cs` | Gestión de planificador sin APIs Win32 COM. |
| `LaserGRBL/Tools/ExpressionEvaluator.cs` | Compilación dinámica mediante `AssemblyBuilder.DefineDynamicAssembly` compatible con .NET 10. |
| `LaserGRBL/ComWrapper/MySerial/SerialPortStream.cs` | Guardia en el finalizador para evitar abortos de `MonoPosixHelper` cuando no hay descriptor nativo abierto. |
| `LaserGRBL/ComWrapper/UsbSerial2.cs` | Delegación a `UsbSerial` multiplataforma en compilaciones `LINUX_PORT`. |

---

## 2. Nuevos módulos añadidos en Theseus GRBL (bajo GPLv3)

- **`LaserGRBL.Core/`**:
  - `Compat/`: `PlatformHost.cs`, `SkiaDrawingCompat.cs` (wrapper `System.Drawing` sobre `SkiaSharp`), `WinFormsCompat.cs`, `WpfCompat.cs`, `UiStubs.cs`.
  - `LinuxTools/`: `DxfToGCode.cs`, `GCodeTransform.cs`, `MachineBedConfig.cs`, `EngraverWifiClient.cs`, `SoftLandingMotion.cs`.
- **`LaserGRBL.Avalonia/`**:
  - Interfaz multiplataforma Avalonia UI (`MainWindow.axaml/.cs`, `Controls/GrblPreviewControl.cs`).
  - Vistas en `Views/`: `SvgImportWindow`, `RasterImportWindow`, `ArraySeriesWindow`, `BedCalibrationWindow`, `GrblConfigWindow`, `WifiServerWindow`.
  - Artefactos visuales propios: `theseus.svg`, `Assets/theseus.png`, `Assets/theseus.ico`.
- **`installer/WinSetupBuilder/`**: Instalador autocontenido para Windows (`TheseusGRBL_Setup_Win64.exe`).
- **`.github/workflows/`**: Flujos de CI (`build.yml`) y publicación automática de releases (`release.yml`).
- **`FUNCIONES_THESEUS_GRBL.md`**: Documentación detallada de funcionalidades.
- **`LaserGRBL.Linux.sln`**: Solución .NET 10 para compilación y publicación en Linux y Windows.
