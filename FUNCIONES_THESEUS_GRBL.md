# Lista de Funciones — Theseus GRBL

Controlador Láser CNC nativo multiplataforma (**Linux x64** y **Windows x64**), desarrollado sobre **.NET 10 + Avalonia UI + SkiaSharp**.  
Obra derivada bajo **GNU GPLv3** de [arkypita/LaserGRBL](https://github.com/arkypita/LaserGRBL) — Autor: **Felipe Denis C. (`Denisovich728`)**.

---

## 1. Núcleo CNC y Compatibilidad de Hardware
- **Lógica primaria preservada al 100%** (`LaserGRBL.Core`): buffers de envío, planificación de comandos, parsing G-Code, `GrblFile`, `GrblCommand`, `StateBuilder` y tablas CSV oficiales de errores/alarmas/ajustes.
- **Todos los protocolos de comunicación (`ComWrapper`)**: `UsbSerial`, `RJCPSerial`, `Telnet`, `LaserWebESP8266` y `Emulator`.
- **Firmwares soportados**: `Grbl`, `Marlin`, `Smoothie`, `Vigo`.
- **Consola G-Code interactiva**: seleccionable y copiable (`Copiar`, `Limpiar`), con envío manual de comandos preservando mayúsculas/minúsculas.
- **Editor de configuración GRBL (`$$`)**: lectura asíncrona en vivo de parámetros de la placa (compatible con MKS DLC32 / Grbl_ESP32) y escritura directa en EEPROM.

---

## 2. Control del Cabezal, Origen y Límites de Seguridad
- **Jog con teclado (`↑ ↓ ← →`) anti-desbordamiento**: ignora auto-repetición del SO, avanza paso a paso solo cuando la máquina está en `Idle` y detiene inmediatamente al soltar la tecla (`ContinuousJogAbort`).
- **Paso de Jog configurable y persistente** (botones rápidos `0.1`, `0.5`, `1`, `2`, `5`, `10`, `25`, `50` mm o control deslizante).
- **Origen G54 persistente**: `Fijar 0,0 aquí` (`G10 L20 P1 X0 Y0`), `X=0`, `Y=0` y `Ir 0,0`.
- **Pausa / Reset sin perder coordenadas**: al reiniciar tras una pausa o detención (`OnReset`), aplica `FeedHold`, guarda la posición de trabajo (`WPos`) y restaura el origen G54 al reconectar.
- **Límites suaves estrictos (`0 .. Techo X / Techo Y`)**: bloqueo absoluto para no forzar motores ni chocar contra el marco, con botones rápidos **`Tope X aquí`** y **`Tope Y aquí`**.
- **Atajos de posicionamiento y guía láser**: **`⊕ Centro`** (centro exacto de la cama calibrada), **`🔍 Enmarcar`** (recorrido rectangular con láser guía `S5`) y **`✎ Trazar Contorno`**.

---

## 3. Calibración de Cama y Visor 2D (SkiaSharp)
- **Ventana de calibración de cama (`BedCalibrationWindow`)**:
  - Captura de las 4 esquinas del área útil.
  - Sondeo opcional de paredes con finales de carrera (*Limit Switches*, `ALARM:1`).
  - Lectura/escritura de `$130` y `$131` en GRBL.
  - Persistencia automática en `~/.config/LaserGRBL/machine_bed.json` (Linux) / `AppData` (Windows).
- **Visor 2D acelerado por hardware (SkiaSharp)**:
  - Zoom con rueda del ratón, paneo, cuadrícula adaptativa, ejes, marco de cama con cruz central y punto en tiempo real del cabezal.
  - Doble clic en el visor para mover el cabezal (`G0`).
  - **Alerta visual de fuera de límites**: resalta en rojo y muestra banner de advertencia cuando un diseño excede el área de la cama.

---

## 4. Importador Vectorial Puro (SVG y DXF)
- **Soporte nativo de corte y grabado para `.svg` y `.dxf`** (`LINE`, `LWPOLYLINE`, `POLYLINE`, `CIRCLE`, `ARC`, `ELLIPSE`).
- **Vista previa vectorial en vivo** sin rasterizar ni distorsionar trazos.
- **Edición geométrica pura**: rotación (`↺ 90°`, `↻ 90°`), espejo (`⇄ Flip H`, `⇅ Flip V`), botón **`1:1 Original`** y `↺ Reset`.
- **Escalado exacto en milímetros** (`Ancho × Alto`) con bloqueo de proporción estricto (`uniformAspect`) para no deformar figuras.
- **Múltiples pasadas con descenso `Z-Step`** y presets rápidos de grabado y corte (cartón, madera 3mm, acrílico/MDF).
- **Puente directo a grabado raster** (`🖼 Grabado Raster...`) renderizando el SVG en alta resolución con `Svg.Skia`.
- **Exportación directa a `.nc` / `.gcode`**.

---

## 5. Importador Raster / Photo-Vector Integrado
- **Algoritmos originales completos**: `Line2Line`, `Dithering` (`FloydSteinberg`, `Jarvis`, etc.), `Vectorize` (`CsPotrace`) y `Centerline` (`Autotrace`).
- **`AutoTrim` automático al abrir** (recorte exacto de márgenes vacíos hasta los puntos negros, configurable y persistente).
- **Filtro Vector B&N de Alta Fidelidad**: preset `⚡ Alta Fidelidad B&N (Formas Geométricas / Logos)` con **Esquinas vivas** (`alphamax = 0`), sin optimización que redondee rectas, interpolación `NearestNeighbor` sin halos, resolución adaptativa alta, filtro de ruido (`SpotRemoval`) y relleno vectorial opcional.
- **Botón `← Volver a Vector (SVG)`** cuando proviene de un SVG.

---

## 6. Modo en Serie (Step & Repeat) y Descansos
- Disponible tanto en importación SVG/DXF/Raster como desde la barra principal (**`▦ En Serie`**) conservando la pieza base.
- **Matriz `Cols (X) × Filas (Y)`** con espaciado independiente en X/Y.
- **Límite automático según cama**: calcula el máximo de copias que caben en tu cama calibrada y ofrece botón **`⚡ Llenar Cama`**.
- **Descansos programables de enfriamiento**: pausa automática cada *N* piezas durante *X* segundos con láser apagado (`M5 S0` + bloques `G4 P5`).

---

## 7. Telemetría y Protección Anti-Suspensión
- **Contador por reloj real (`DateTime.UtcNow`)** dibujado directamente sobre la barra de progreso (`elapsed`, restante estimado y porcentaje), inmune a congelamientos si se suspende la laptop.
- **Bloqueo automático de suspensión en Linux** mediante `/usr/bin/systemd-inhibit --what=idle:sleep` mientras hay un grabado en ejecución.

---

## 8. Wi-Fi y Servidor SD Autónomo
- **Aprovisionamiento Wi-Fi por USB** compatible con **MKS DLC32 / ESP3D**, **FluidNC** y **Ortur / GrblHAL**.
- **Autodetección en Linux** del SSID y contraseña actuales mediante `nmcli`.
- **Escaneo 2.4 GHz desde la placa** (`📶 Ver redes 2.4GHz` → `[ESP410]`) y envío secuencial con pausa para guardado seguro en flash NVS.
- **Subida HTTP directa a tarjeta SD (`POST /upload`)**, arranque autónomo en SD, desconexión automática del cable USB para liberar la PC y acceso directo a la interfaz web de monitoreo.

---

## 9. Distribución y Licencia (GPLv3)
- **Linux (`linux-x64`)**: binario autónomo (`releases/linux-x64/TheseusGRBL`), paquete portable `.tar.gz` y lanzador KDE con icono `theseus.svg`.
- **Windows (`win-x64`)**: paquete portable `.zip` y **Instalador nativo (`TheseusGRBL_Setup_Win64.exe`)** para `C:\Program Files\Theseus GRBL` con accesos directos y desinstalador.
- **Documentación legal completa**: [`LICENSE.md`](LICENSE.md), [`NOTICE.md`](NOTICE.md) y [`README.md`](README.md) acreditando al proyecto original `arkypita/LaserGRBL`.
