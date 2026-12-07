🇩🇪 **Deutsch** | 🇬🇧 [English](README.en.md)

# MasViewer – 3D GCode Simulation (3-Achsen CNC-Fräse)

![GCode Viewer](TopImg.png)

# MasViewer – 3D GCode Simulation (3-Achsen CNC-Fräse)

Windows-Desktop-Anwendung (WinForms, C# / .NET Framework 4.8) zur 3D-Simulation der
Werkzeugwege einer 3-Achsen-CNC-Fräse anhand einer GCode-Datei. Die 3D-Darstellung nutzt
einen eigenen Software-Renderer auf GDI+ – **ohne externe Pakete/NuGet**.

## Download / Installation

Fertige Installer findest du unter **[Releases](../../releases)**. Einfach die aktuelle
`MasViewer.msi` herunterladen und ausführen – kein Kompilieren nötig. Voraussetzung ist
Windows 10/11 mit .NET Framework 4.8 (standardmäßig vorhanden).

Wer selbst kompilieren möchte, folgt dem Abschnitt „Build".

## Build

1. `MasViewer.sln` in Visual Studio öffnen.
2. Konfiguration `Release` / `Any CPU` wählen.
3. Erstellen (F6). Ergebnis: `bin\Release\net48\MasViewer.exe`.

Voraussetzung: .NET-Framework-4.8-Developer-Pack (in Visual Studio über „.NET-Desktop­entwicklung"
enthalten). Zur Laufzeit genügt das auf Windows 10/11 vorhandene .NET Framework 4.8.

## Start

`MasViewer.exe` starten. Optional kann eine GCode-Datei als Parameter übergeben werden, die
direkt geladen wird:

```
MasViewer.exe C:\Teile\1001.nc
```

Ohne Parameter startet die App mit einem Beispielprogramm. Weitere Dateien lassen sich über
„GCode-Datei öffnen …" laden.

## Funktionen

- GCode-Datei laden (Dialog oder Startparameter)
- 3D-Simulation der Werkzeugwege mit farblicher Unterscheidung der Bewegungsart:
  **Eilgang G0 = orange, Vorschub G1 = cyan, Bogen G2/G3 = violett** (Vorschau gedämpft,
  gefahrener Weg kräftig); Legende oben rechts im 3D-Fenster
- Start / Pause / Stop, **Schritt** (ein Segment), **Zeile** (eine GCode-Zeile),
  **Operation** (simuliert vom aktuellen G-Befehl bis zum nächsten G-Befehl)
- Wählbare Geschwindigkeit (0,1×–20×), Fortschritts-Schieber zum Anspringen
- **Frei setzbarer Werkstück-Nullpunkt** (X/Y/Z in mm) relativ zur Tischebene
- Breite des Bedienbereichs per Maus verstellbar (Splitter)
- Live-Anzeige X/Y/Z, aktueller **Vorschub** und **Drehzahl** (S-Wert), aktuelle Zeile/Modus;
  **Min/Max von X, Y, Z** über das gesamte Programm; mitlaufende GCode-Liste
- **Klick auf eine GCode-Zeile** positioniert die Simulation auf diese Zeile; mit Start
  läuft sie von dort weiter
- **GCode bearbeiten und speichern:** „Bearbeiten" schaltet auf ein Textfeld um, „Übernehmen"
  parst den geänderten Code neu; „Speichern" überschreibt die aktuelle Datei, „Speichern
  unter …" legt eine neue Datei an
- Ansicht: linke Maustaste drehen, rechte Maustaste verschieben, Mausrad zoomen

## Maschinen- und Nullpunkt-Konvention

- Verfahrweg X 500 mm · Y 700 mm · Z 300 mm
- Tischebene liegt bei Z = 0, der Verfahrraum reicht nach oben
- **Maschinen-Null (M0):** obere rechte Tischecke, Z = 150 mm über der Ebene
- Die Simulation startet bei X 0, Y 0 und der **maximalen Z-Höhe** (Oberkante des Verfahrraums)
- **Werkstück-Null (GCode):** standardmäßig Tischmitte, Z = 0 auf der Ebene; per Eingabefeld frei setzbar
- Achsrichtungen: +X nach rechts, +Y nach hinten/oben, +Z nach oben
- Achsfarben: X rot · Y grün · Z blau

## Unterstützte GCode-Befehle

- `G0`/`G1` – Eil- und Vorschubbewegungen (linear)
- `G2`/`G3` – Kreisbögen (I/J/K oder R)
- `G17`/`G18`/`G19` – Arbeitsebene (XY / XZ / YZ)
- `G20`/`G21` – Einheiten (Zoll / mm)
- `G90`/`G91` – Absolut- / Inkrementalmaß
- `G53` – zeilenweise Fahrt in Maschinenkoordinaten (z. B. `G53 G0 Z0` = Rückzug auf Maschinen-Null)
- Bohrzyklen `G81`/`G82`/`G83`/`G73` mit `G80` (Abbruch) und `G98`/`G99` (Rückzug auf
  Startniveau bzw. R-Ebene); jede Bohrung ist eine eigene Operation
- `S` – Drehzahl, `F` – Vorschub; Kommentare in `( … )` und nach `;`

## Projektstruktur

| Datei | Inhalt |
|-------|--------|
| `MasViewer.sln` / `MasViewer.csproj` | Projekt (SDK-Style, net48, WinForms) |
| `Program.cs` | Einstiegspunkt, Startparameter |
| `MainForm.cs` | Fenster, Bedienpanel, Simulationssteuerung, Bearbeiten/Speichern |
| `Viewport3D.cs` | GDI+-3D-Ansicht (Kamera, Maus, Zeichnen) |
| `GCodeParser.cs` | GCode-Parser inkl. Bögen und Bohrzyklen |
| `Geometry.cs` | Vektor-/Matrix-Mathematik (Vec3, Mat4) |
| `app.manifest` | High-DPI-Unterstützung, Windows-10/11-Kompatibilität |

## Mehr Info und Projekte

https://masdrive.ch/myprojects
