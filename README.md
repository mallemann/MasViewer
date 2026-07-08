# MasViewer – WinForms Desktop-Version (C# / .NET Framework 4.8)

Vollwertige Windows-Desktop-Anwendung zur 3D-Simulation der Werkzeugwege einer
3-Achsen-CNC-Fräse. Gleiche Funktion wie die Web-Version, aber reine .NET-Technologie
mit eigenem Software-3D-Renderer auf GDI+ – **keine externen Pakete/NuGet**, damit
sich das Projekt sauber kompilieren und als MSI paketieren lässt.

## Projekt öffnen und kompilieren (Visual Studio 2026)

1. `MasViewer.sln` in Visual Studio öffnen.
2. Konfiguration `Release` / `Any CPU` wählen.
3. Erstellen → Projektmappe erstellen (bzw. F6). Ergebnis: `bin\Release\net48\MasViewer.exe`.

Voraussetzung: die .NET-Framework-4.8-Developer-Pack-Komponente (in VS über den
Installer unter „.NET-Desktopentwicklung" enthalten). Zur Laufzeit genügt das
.NET Framework 4.8, das auf Windows 10/11 bereits vorhanden ist.

## Aufruf mit Datei-Parameter

Die EXE nimmt optional den Pfad einer GCode-Datei entgegen und lädt sie direkt:

```
MasViewer.exe C:\Teile\1001.nc
```

Ohne Parameter startet die App mit einem Beispielprogramm. Dateien lassen sich außerdem
jederzeit über „GCode-Datei öffnen …" laden.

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
- Ansicht: linke Maustaste drehen, rechte Maustaste verschieben, Mausrad zoomen
- Tischebene bei Z = 0, Verfahrraum nach oben; Werkstück-Null standardmäßig Tischmitte auf
  der Ebene; Maschinen-Null (M0) oben rechts. Achsen X rot / Y grün / Z blau
- Unterstützte Befehle: G0/G1, G2/G3 (I/J/K oder R), G17/18/19, G20/G21, G90/G91,
  **G53** (zeilenweise Fahrt in Maschinenkoordinaten, z. B. `G53 G0 Z0` = Rückzug auf
  Maschinen-Null 150 mm über der Ebene), **Bohrzyklen G81/G82/G83/G73** mit **G80**
  (Abbruch) und **G98/G99** (Rückzug auf Startniveau bzw. R-Ebene). Bohrzyklen werden als
  Anfahren → R-Ebene → Bohren → Rückzug dargestellt; jede Bohrung ist eine eigene Operation.

## Maschinenkonvention

- Verfahrweg X 500 mm · Y 700 mm · Z 300 mm
- X/Y-Nullpunkt in der Tischmitte (Fadenkreuz), Z-Null 300 mm über dem Tisch
- Arbeitsraum: X ±250, Y ±350, Z 0..−300

## Dateien

| Datei | Inhalt |
|-------|--------|
| `MasViewer.sln` / `MasViewer.csproj` | Projekt (SDK-Style, net48, WinForms) |
| `Program.cs` | Einstiegspunkt, Startparameter |
| `MainForm.cs` | Fenster, Bedienpanel, Simulationssteuerung |
| `Viewport3D.cs` | GDI+-3D-Ansicht (Kamera, Maus, Zeichnen) |
| `GCodeParser.cs` | GCode-Parser inkl. Bogen-Tessellierung |
| `Geometry.cs` | Vektor-/Matrix-Mathematik (Vec3, Mat4) |
| `app.manifest` | High-DPI-Unterstützung, Windows-10/11-Kompatibilität |

## MSI erstellen

Empfohlen: das kostenlose **WiX Toolset** (v4/v5) oder die VS-Erweiterung
„Microsoft Visual Studio Installer Projects" (Setup-Projekt). Grundschritte für ein
Setup-Projekt:

1. Erweiterung installieren, dann „Neues Projekt → Setup Project" zur Projektmappe hinzufügen.
2. Unter „Application Folder" die Projektausgabe von MasViewer hinzufügen
   (Add → Project Output → Primary Output).
3. Optional Verknüpfungen (Startmenü/Desktop) anlegen.
4. Setup-Projekt in `Release` erstellen → `.msi`.

Da die App keine externen Abhängigkeiten hat, genügt es, `MasViewer.exe`
(und optional Beispieldateien) einzubetten.

## Hinweis

Dieses Projekt wurde in einer Linux-Umgebung ohne .NET-Compiler erstellt und daher nicht
vorkompiliert. Der GCode-Parser ist eine 1:1-Portierung der bereits getesteten Logik aus
der Web-Version. Beim ersten Build in Visual Studio bitte auf eventuelle Compiler-Hinweise
achten – melde sie mir, dann korrigiere ich sie gezielt.
