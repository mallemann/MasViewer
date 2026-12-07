🇩🇪 [Deutsch](README.md) | 🇬🇧 **English**

# MasViewer – 3D G-code Simulation (3-Axis CNC Router)

![GCode Viewer](TopImg.png)

# MasViewer – 3D G-code Simulation (3-Axis CNC Router)

Windows desktop application (WinForms, C# / .NET Framework 4.8) for the 3D simulation of the
tool paths of a 3-axis CNC router from a G-code file. The 3D view uses its own software
renderer on GDI+ – **without external packages/NuGet**.

The user interface is in German.

## Download / Installation

Ready-made installers are available under **[Releases](../../releases)**. Simply download and run
the latest `MasViewer.msi` – no compiling needed. Requirement is Windows 10/11 with
.NET Framework 4.8 (present by default).

If you want to compile it yourself, follow the "Build" section.

## Build

1. Open `MasViewer.sln` in Visual Studio.
2. Select the configuration `Release` / `Any CPU`.
3. Build (F6). Result: `bin\Release\net48\MasViewer.exe`.

Requirement: .NET Framework 4.8 Developer Pack (included in Visual Studio with ".NET desktop
development"). At runtime the .NET Framework 4.8 present on Windows 10/11 is sufficient.

## Start

Start `MasViewer.exe`. Optionally, a G-code file can be passed as a parameter, which is
loaded directly:

```
MasViewer.exe C:\Teile\1001.nc
```

Without a parameter the app starts with a sample program. Further files can be loaded via
„GCode-Datei öffnen …" (open G-code file).

## Features

- Load a G-code file (dialog or start parameter)
- 3D simulation of the tool paths, colored by type of motion:
  **rapid G0 = orange, feed G1 = cyan, arc G2/G3 = violet** (preview dimmed,
  path already traveled bright); legend at the top right of the 3D window
- Start / Pause / Stop, **Step** (one segment), **Line** (one G-code line),
  **Operation** (simulates from the current G command to the next G command)
- Selectable speed (0.1×–20×), progress slider to jump to any position
- **Freely settable workpiece zero** (X/Y/Z in mm) relative to the table surface
- Width of the control panel adjustable with the mouse (splitter)
- Live display of X/Y/Z, current **feed rate** and **spindle speed** (S value), current line/mode;
  **min/max of X, Y, Z** over the whole program; G-code list that scrolls along
- **Clicking a G-code line** positions the simulation on that line; with Start
  it continues from there
- **Edit and save G-code:** „Bearbeiten" (edit) switches to a text field, „Übernehmen" (apply)
  parses the changed code again; „Speichern" (save) overwrites the current file, „Speichern
  unter …" (save as) creates a new file
- View: left mouse button rotates, right mouse button pans, mouse wheel zooms

## Machine and zero point convention

- Travel X 500 mm · Y 700 mm · Z 300 mm
- The table surface is at Z = 0, the working space extends upwards
- **Machine zero (M0):** upper right corner of the table, Z = 150 mm above the surface
- The simulation starts at X 0, Y 0 and the **maximum Z height** (top of the working space)
- **Workpiece zero (G-code):** by default the center of the table, Z = 0 on the surface; freely settable via input field
- Axis directions: +X to the right, +Y to the back/up, +Z upwards
- Axis colors: X red · Y green · Z blue

## Supported G-code commands

- `G0`/`G1` – rapid and feed moves (linear)
- `G2`/`G3` – circular arcs (I/J/K or R)
- `G17`/`G18`/`G19` – working plane (XY / XZ / YZ)
- `G20`/`G21` – units (inch / mm)
- `G90`/`G91` – absolute / incremental positioning
- `G53` – move in machine coordinates for that line (e.g. `G53 G0 Z0` = retract to machine zero)
- Drilling cycles `G81`/`G82`/`G83`/`G73` with `G80` (cancel) and `G98`/`G99` (retract to
  initial level or R plane); every hole is an operation of its own
- `S` – spindle speed, `F` – feed rate; comments in `( … )` and after `;`

## Project structure

| File | Contents |
|-------|--------|
| `MasViewer.sln` / `MasViewer.csproj` | Project (SDK style, net48, WinForms) |
| `Program.cs` | Entry point, start parameters |
| `MainForm.cs` | Window, control panel, simulation control, edit/save |
| `Viewport3D.cs` | GDI+ 3D view (camera, mouse, drawing) |
| `GCodeParser.cs` | G-code parser incl. arcs and drilling cycles |
| `Geometry.cs` | Vector/matrix math (Vec3, Mat4) |
| `app.manifest` | High-DPI support, Windows 10/11 compatibility |

## More info and projects

https://masdrive.ch/myprojects
