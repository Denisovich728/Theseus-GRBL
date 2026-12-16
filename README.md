<p align="center">
  <img src="theseus.svg" alt="Theseus GRBL Logo" width="140" />
</p>

<h1 align="center">Theseus GRBL</h1>

<p align="center">
  <strong>Controlador Láser CNC multiplataforma (.NET 10 + Avalonia UI + SkiaSharp) para Linux y Windows</strong><br/>
  Derivado bajo licencia <strong>GNU GPLv3</strong> del proyecto original <a href="https://github.com/arkypita/LaserGRBL"><strong>LaserGRBL</strong></a> de <strong>Diego Settimi (arkypita)</strong>.
</p>

---

## Aviso Legal y Acreditación (GNU GPLv3)

> **License & Upstream Attribution Notice (GPLv3):**
> **Theseus GRBL** — Copyright © 2026 **Felipe Denis C. (`Denisovich728`)** — is a derivative work based on **[LaserGRBL](https://github.com/arkypita/LaserGRBL)**, originally created by **Diego Settimi (`arkypita`)** (Copyright © 2016–2024), and is distributed under the **GNU General Public License v3.0 (GPLv3)** — see [`LICENSE.md`](LICENSE.md).
>
> In accordance with **GPLv3 Section 5(a)**, the original hardware/protocol core (`Core`, `ComWrapper`, `RasterConverter`, `SvgConverter`, `CsPotrace`, `Clipper`, `GrblEmulator`) is preserved with minimal `#if LINUX_PORT` compatibility guards, and all modified original files are explicitly documented in [`NOTICE.md`](NOTICE.md).
>
> *Disclaimer: Provided "AS IS" without warranty of any kind (GPLv3 §15–16). Operate laser CNC hardware at your own risk with proper safety eyewear and supervision.*

- **Autor de Theseus GRBL**: **Felipe Denis C.** ([`Denisovich728`](https://github.com/Denisovich728))
- **Proyecto original**: [arkypita/LaserGRBL](https://github.com/arkypita/LaserGRBL) — © 2016–2024 Diego Settimi (`arkypita`)
- **Licencia completa**: [`LICENSE.md`](LICENSE.md) (GNU GPLv3)
- **Registro de modificaciones GPLv3**: [`NOTICE.md`](NOTICE.md)

---

## Qué incluye Theseus GRBL

1. **Núcleo original preservado al 100% (`LaserGRBL.Core`)**
   - Conserva el protocolo serial, buffers, `ComWrapper` (`UsbSerial`, `RJCPSerial`, `Telnet`, `LaserWebESP8266`, `Emulator`), `RasterConverter` (`ImageProcessor`, `Line2Line`, `Dithering`, `Vectorize` con `CsPotrace`, `Centerline`), `SvgConverter`, `Clipper` y tablas CSV de códigos GRBL.
2. **Interfaz nativa multiplataforma (`LaserGRBL.Avalonia` → `TheseusGRBL`)**
   - Corre de forma nativa en **Linux (`linux-x64`)** y **Windows (`win-x64`)** sin Wine ni Mono, usando Avalonia UI y aceleración 2D con SkiaSharp.
   - Visor 2D interactivo con zoom/paneo, cuadrícula adaptativa, área de cama calibrada, alertas visuales de fuera de rango y doble clic para mover el cabezal.
   - Consola G-Code seleccionable/copiable (`Copiar`, `Limpiar`, entrada manual).
3. **Control del cabezal, origen persistente y límites de cama**
   - Jog con flechas del teclado (`↑↓←→`) sin desbordamiento (*anti-runaway*) y paso configurable.
   - Origen **G54 persistente** (`G10 L20 P1 X0 Y0`, `X=0`, `Y=0`, `Ir 0,0`) que se restaura automáticamente tras **Pause / Reset**.
   - Calibración de cama (`BedCalibrationWindow`): captura de 4 esquinas, topes `Tope X aquí` / `Tope Y aquí`, límites suaves estrictos `0..Max X/Y`, `⊕ Centro`, `🔍 Enmarcar` y `✎ Trazar Contorno` con láser guía (`S5`).
4. **Importador Vectorial (SVG / DXF) y Raster (Photo-Vector)**
   - **SVG / DXF**: soporte nativo de corte y grabado DXF/SVG, vista previa vectorial en vivo, rotación/espejo geométrico sin distorsión, escalado exacto en milímetros (`Ancho × Alto`) y conversión directa a grabado raster (`🖼 Grabado Raster...`).
   - **Raster / Photo-Vector**: presets de grabado y corte, `AutoTrim` automático de márgenes al abrir, y filtro **Vector B&N de Alta Fidelidad** (`alphamax = 0`, interpolación `NearestNeighbor`).
5. **Modo en Serie (Step & Repeat) y Telemetría**
   - Repetición en matriz (`Cols × Filas` + espaciado) con cálculo automático de límite máximo según tamaño de la cama.
   - Múltiples pasadas con descenso `Z-Step` y pausas programables de enfriamiento (`M5 S0` + `G4 P5`).
   - Cronómetro por reloj real (`DateTime.UtcNow`) y bloqueo automático de suspensión (`systemd-inhibit`) en Linux durante grabados largos.
6. **Wi-Fi y Servidor SD Autónomo**
   - Aprovisionamiento por USB para **MKS DLC32 / ESP3D**, **FluidNC** y **Ortur / GrblHAL** (detección automática de SSID/contraseña en Linux y escaneo 2.4 GHz `[ESP410]`), subida directa por HTTP a la tarjeta SD e inicio autónomo con desconexión automática del cable USB.

---

## Compilar y Ejecutar

### Requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- En Linux: `systemd-inhibit` (incluido en `systemd`) y `nmcli` (opcional, para detección automática de Wi-Fi).

### Compilación en desarrollo
```bash
dotnet build LaserGRBL.Linux.sln
```

### Publicar binarios autónomos (*Self-Contained*)
```bash
# Linux (x64)
dotnet publish LaserGRBL.Avalonia/LaserGRBL.Avalonia.csproj -c Release -r linux-x64 --self-contained true -o releases/linux-x64

# Windows (x64)
dotnet publish LaserGRBL.Avalonia/LaserGRBL.Avalonia.csproj -c Release -r win-x64 --self-contained true -o releases/win-x64
```

### Ejecución rápida
- **Linux**: `./releases/linux-x64/TheseusGRBL`
- **Windows**: `releases\win-x64\TheseusGRBL.exe`

---

## Releases Automáticos (GitHub Actions)

El repositorio incluye flujos en `.github/workflows/`:
- **`build.yml`**: Compila `LaserGRBL.Linux.sln` en cada `push` o `pull_request` hacia `master`/`main`.
- **`release.yml`**: Genera y publica automáticamente los paquetes `TheseusGRBL_Portable_Linux64.tar.gz`, `TheseusGRBL_Portable_Win64.zip`, `TheseusGRBL_Setup_Win64.exe` y `SHA256SUMS.txt` en GitHub Releases.

Para disparar un release automático, crea y sube un tag con prefijo `v`:
```bash
git tag v1.0.0
git push origin v1.0.0
```
También puedes ejecutarlo manualmente desde la pestaña **Actions → Release → Run workflow** indicando la versión (por ejemplo `1.0.0`).
