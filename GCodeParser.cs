using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MasViewer
{
    /// <summary>Bewegungsart eines Segments.</summary>
    public enum MoveKind { Rapid, Feed, Arc }

    /// <summary>Ein tesselliertes Bewegungssegment (gerade Linie).</summary>
    public struct Move
    {
        public bool Rapid;      // true = Eilgang (G0)
        public MoveKind Kind;   // Rapid (G0) / Feed (G1) / Arc (G2,G3)
        public double Feed;     // mm/min
        public double Spindle;  // Drehzahl (1/min, S-Wert)
        public int Line;        // 0-basierte Quellzeile
        public bool OpStart;    // true = erste Bewegung einer Zeile mit explizitem G0/1/2/3 (Operationsgrenze)
        public Vec3 P0;
        public Vec3 P1;
    }

    /// <summary>Geparstes GCode-Programm.</summary>
    public sealed class GProgram
    {
        public List<Move> Moves = new List<Move>();
        public string[] RawLines = new string[0];
    }

    /// <summary>
    /// GCode-Parser. Unterstützt G0/G1 (linear), G2/G3 (Kreisbögen, I/J/K oder R),
    /// G17/18/19 (Ebenen), G20/G21 (Zoll/mm), G90/G91 (absolut/inkremental).
    /// Portierung des geprüften JavaScript-Parsers aus MasViewer.html.
    /// </summary>
    public static class GCodeParser
    {
        private static readonly Regex WordRe =
            new Regex(@"([A-Za-z])\s*(-?\d*\.?\d+)", RegexOptions.Compiled);
        private static readonly Regex CommentParen = new Regex(@"\([^)]*\)", RegexOptions.Compiled);

        /// <param name="workOffset">
        /// Szenen-Position des Werkstück-Nullpunkts (Standard 0,0,0 = Tischmitte auf der Ebene).
        /// Alle Positionen werden in Szenen-Koordinaten geliefert; G53 nutzt den Maschinen-Nullpunkt.
        /// </param>
        public static GProgram Parse(string text, Vec3 workOffset)
        {
            var prog = new GProgram();
            string[] rawLines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            prog.RawLines = rawLines;

            // Maschinen-Nullpunkt in Szenen-Koordinaten: obere rechte Ecke, Z = ZeroZ
            Vec3 M0 = new Vec3(Machine.MX / 2, Machine.MY / 2, Machine.ZeroZ);

            // Startposition: Werkstück X0/Y0 (= Offset), Z = maximale Z-Höhe (Oberkante Verfahrraum)
            Vec3 pos = new Vec3(workOffset.X, workOffset.Y, Machine.MZ);
            double unit = 1.0;      // Faktor auf mm (G21=1, G20=25.4)
            bool absolute = true;   // G90
            int plane = 17;         // G17 XY
            double feed = 0;
            double spindle = 0;     // Drehzahl (S-Wert, modal)
            int motion = 0;         // aktueller Modalbefehl G0/1/2/3

            // Bohrzyklen (G81/G82/G83/G73), G80 = Abbruch
            int canned = 0;             // 0 = kein Zyklus, sonst 81/82/83/73
            double cycRetract = 0;      // R-Ebene (Szene-Z)
            double cycDepth = 0;        // Bohrtiefe Z (Szene-Z)
            double cycInitialZ = 0;     // Startniveau für G98 (Szene-Z)
            bool retractInitial = true; // G98 = zurück auf Startniveau, G99 = auf R-Ebene

            for (int li = 0; li < rawLines.Length; li++)
            {
                string line = rawLines[li];
                // Kommentare entfernen: ( ... ) und ; ...
                line = CommentParen.Replace(line, " ");
                int sc = line.IndexOf(';');
                if (sc >= 0) line = line.Substring(0, sc);
                line = line.Trim();
                if (line.Length == 0) continue;

                var gCodes = new List<int>();
                var words = new Dictionary<char, double>();
                bool hasWord = false;

                foreach (Match m in WordRe.Matches(line))
                {
                    hasWord = true;
                    char letter = char.ToUpperInvariant(m.Groups[1].Value[0]);
                    double value = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (letter == 'G') gCodes.Add((int)Math.Round(value));
                    else if (letter == 'M') { /* M-Befehle hier nicht benoetigt */ }
                    else words[letter] = value;   // letzter Wert je Buchstabe
                }
                if (!hasWord) continue;

                bool motionDeclared = false;   // wurde in dieser Zeile ein G0/1/2/3 explizit angegeben?
                bool g53 = false;              // G53 = diese Zeile in Maschinenkoordinaten (nicht modal)
                foreach (int gi in gCodes)
                {
                    if (gi == 20) unit = 25.4;
                    else if (gi == 21) unit = 1.0;
                    else if (gi == 90) absolute = true;
                    else if (gi == 91) absolute = false;
                    else if (gi == 17) plane = 17;
                    else if (gi == 18) plane = 18;
                    else if (gi == 19) plane = 19;
                    else if (gi == 53) g53 = true;
                    else if (gi == 98) retractInitial = true;
                    else if (gi == 99) retractInitial = false;
                    else if (gi == 80) canned = 0;   // Bohrzyklus abbrechen
                    else if (gi == 81 || gi == 82 || gi == 83 || gi == 73)
                    {
                        if (canned == 0) cycInitialZ = pos.Z;   // Startniveau beim Aktivieren merken
                        canned = gi;
                        motionDeclared = true;
                    }
                    else if (gi == 0 || gi == 1 || gi == 2 || gi == 3) { motion = gi; motionDeclared = true; }
                }

                if (words.ContainsKey('F')) feed = words['F'] * unit;
                if (words.ContainsKey('S')) spindle = words['S'];

                if (canned != 0)
                {
                    // ----- Bohrzyklus (G81/G82/G83/G73) -----
                    // R- und Z-Parameter (modal) in Szene-Z umrechnen
                    if (words.ContainsKey('R'))
                        cycRetract = absolute ? words['R'] * unit + workOffset.Z : cycInitialZ + words['R'] * unit;
                    if (words.ContainsKey('Z'))
                        cycDepth = absolute ? words['Z'] * unit + workOffset.Z : cycRetract + words['Z'] * unit;

                    // Zyklus wird ausgeführt, wenn eine Position/Definition im Block steht
                    bool doHole = words.ContainsKey('X') || words.ContainsKey('Y') || words.ContainsKey('Z');
                    if (doHole)
                    {
                        double hx = words.ContainsKey('X') ? (absolute ? words['X'] * unit + workOffset.X : pos.X + words['X'] * unit) : pos.X;
                        double hy = words.ContainsKey('Y') ? (absolute ? words['Y'] * unit + workOffset.Y : pos.Y + words['Y'] * unit) : pos.Y;
                        int movesBefore = prog.Moves.Count;
                        double startZ = pos.Z;
                        double retractLevel = retractInitial ? cycInitialZ : cycRetract;

                        AddSeg(prog.Moves, true, MoveKind.Rapid, feed, spindle, li, new Vec3(pos.X, pos.Y, startZ), new Vec3(hx, hy, startZ));      // 1) XY über Loch
                        AddSeg(prog.Moves, true, MoveKind.Rapid, feed, spindle, li, new Vec3(hx, hy, startZ), new Vec3(hx, hy, cycRetract));       // 2) auf R-Ebene
                        AddSeg(prog.Moves, false, MoveKind.Feed, feed, spindle, li, new Vec3(hx, hy, cycRetract), new Vec3(hx, hy, cycDepth));     // 3) bohren
                        AddSeg(prog.Moves, true, MoveKind.Rapid, feed, spindle, li, new Vec3(hx, hy, cycDepth), new Vec3(hx, hy, retractLevel));   // 4) Rückzug

                        // jede Bohrung ist eine eigene Operation
                        Move first = prog.Moves[movesBefore];
                        first.OpStart = true;
                        prog.Moves[movesBefore] = first;

                        pos = new Vec3(hx, hy, retractLevel);
                    }
                }
                else
                {
                    // ----- normale Bewegung (G0/G1/G2/G3, ggf. G53) -----
                    // G53: Wert + Maschinen-Null; sonst absolut: Wert + Werkstück-Offset; inkremental: Position + Wert.
                    Vec3 target = pos;
                    if (words.ContainsKey('X')) target.X = g53 ? words['X'] * unit + M0.X : (absolute ? words['X'] * unit + workOffset.X : pos.X + words['X'] * unit);
                    if (words.ContainsKey('Y')) target.Y = g53 ? words['Y'] * unit + M0.Y : (absolute ? words['Y'] * unit + workOffset.Y : pos.Y + words['Y'] * unit);
                    if (words.ContainsKey('Z')) target.Z = g53 ? words['Z'] * unit + M0.Z : (absolute ? words['Z'] * unit + workOffset.Z : pos.Z + words['Z'] * unit);

                    bool isMotion = words.ContainsKey('X') || words.ContainsKey('Y') || words.ContainsKey('Z')
                                 || words.ContainsKey('I') || words.ContainsKey('J') || words.ContainsKey('K')
                                 || words.ContainsKey('R');

                    if (isMotion)
                    {
                        int movesBefore = prog.Moves.Count;
                        if (motion == 0 || motion == 1)
                        {
                            prog.Moves.Add(new Move
                            {
                                Rapid = (motion == 0),
                                Kind = (motion == 0) ? MoveKind.Rapid : MoveKind.Feed,
                                Feed = feed,
                                Spindle = spindle,
                                Line = li,
                                P0 = pos,
                                P1 = target
                            });
                        }
                        else if (motion == 2 || motion == 3)
                        {
                            ArcToSegments(pos, target, words, plane, motion == 2, unit, feed, spindle, li, prog.Moves);
                        }
                        if (motionDeclared && prog.Moves.Count > movesBefore)
                        {
                            Move first = prog.Moves[movesBefore];
                            first.OpStart = true;
                            prog.Moves[movesBefore] = first;
                        }
                        pos = target;
                    }
                }
            }

            return prog;
        }

        private static void AddSeg(List<Move> moves, bool rapid, MoveKind kind, double feed, double spindle, int line, Vec3 p0, Vec3 p1)
        {
            moves.Add(new Move { Rapid = rapid, Kind = kind, Feed = feed, Spindle = spindle, Line = line, P0 = p0, P1 = p1 });
        }

        // (Hilfsfunktionen unten)
        private static double Coord(Vec3 v, int axis)
        {
            return axis == 0 ? v.X : (axis == 1 ? v.Y : v.Z);
        }

        private static void SetCoord(ref Vec3 v, int axis, double value)
        {
            if (axis == 0) v.X = value; else if (axis == 1) v.Y = value; else v.Z = value;
        }

        private static double Word(Dictionary<char, double> w, char k, double def = 0)
        {
            return w.ContainsKey(k) ? w[k] : def;
        }

        /// <summary>Kreisbogen G2 (CW) / G3 (CCW) in kurze Liniensegmente zerlegen.</summary>
        private static void ArcToSegments(Vec3 start, Vec3 end, Dictionary<char, double> w,
            int plane, bool cw, double unit, double feed, double spindle, int li, List<Move> moves)
        {
            // Achszuordnung je Ebene: a,b = Bogenebene, c = Normalenachse (linear)
            int a, b, c; char oi, oj;
            if (plane == 17) { a = 0; b = 1; c = 2; oi = 'I'; oj = 'J'; }
            else if (plane == 18) { a = 2; b = 0; c = 1; oi = 'K'; oj = 'I'; }
            else { a = 1; b = 2; c = 0; oi = 'J'; oj = 'K'; }

            double sa_a = Coord(start, a), sa_b = Coord(start, b);
            double ea_a = Coord(end, a), ea_b = Coord(end, b);

            double cx, cy;
            if (w.ContainsKey('R'))
            {
                double r = w['R'] * unit;
                double dx = ea_a - sa_a, dy = ea_b - sa_b;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 1e-9)
                {
                    moves.Add(new Move { Rapid = false, Kind = MoveKind.Arc, Feed = feed, Spindle = spindle, Line = li, P0 = start, P1 = end });
                    return;
                }
                double h2 = r * r - (d * d) / 4.0;
                if (h2 < 0) h2 = 0;
                double h = Math.Sqrt(h2);
                double mx = (sa_a + ea_a) / 2.0, my = (sa_b + ea_b) / 2.0;
                double sign = (cw ? 1 : -1) * (r < 0 ? -1 : 1);
                cx = mx - sign * h * (dy / d);
                cy = my + sign * h * (dx / d);
            }
            else
            {
                cx = sa_a + Word(w, oi) * unit;
                cy = sa_b + Word(w, oj) * unit;
            }

            double saAng = Math.Atan2(sa_b - cy, sa_a - cx);
            double eaAng = Math.Atan2(ea_b - cy, ea_a - cx);
            double radius = Math.Sqrt((sa_a - cx) * (sa_a - cx) + (sa_b - cy) * (sa_b - cy));

            double sweep = eaAng - saAng;
            if (cw) { if (sweep >= 0) sweep -= 2 * Math.PI; }
            else { if (sweep <= 0) sweep += 2 * Math.PI; }
            if (Math.Abs(sweep) < 1e-9) sweep = cw ? -2 * Math.PI : 2 * Math.PI;

            double arcLen = Math.Abs(sweep) * radius;
            int steps = Math.Max(2, (int)Math.Ceiling(arcLen / 1.0)); // ~1 mm pro Segment

            double cStart = Coord(start, c);
            double cDelta = Coord(end, c) - cStart;

            Vec3 prev = start;
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                double ang = saAng + sweep * t;
                Vec3 p = new Vec3();
                SetCoord(ref p, a, cx + radius * Math.Cos(ang));
                SetCoord(ref p, b, cy + radius * Math.Sin(ang));
                SetCoord(ref p, c, cStart + cDelta * t);
                moves.Add(new Move { Rapid = false, Kind = MoveKind.Arc, Feed = feed, Spindle = spindle, Line = li, P0 = prev, P1 = p });
                prev = p;
            }
        }
    }
}
