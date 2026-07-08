using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace MasViewer
{
    /// <summary>Maschinenmaße (Verfahrwege in mm). Werden in %AppData%\MasViewer gespeichert.</summary>
    public static class Machine
    {
        // Verfahrwege (zur Laufzeit über Einstellungen änderbar) – definieren Tisch/Box
        public static double MX = 500;   // X-Verfahrweg
        public static double MY = 700;   // Y-Verfahrweg
        public static double MZ = 300;   // Z-Verfahrweg

        // Maschinen-Nullpunkt / Startposition in Z (mm über Tisch), begrenzt auf den Z-Verfahrweg
        public static double ZeroZ { get { return Math.Min(150.0, MZ); } }

        private static double Clamp(double v) { return Math.Max(10, Math.Min(5000, v)); }

        private static string SettingsPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasViewer");
            return Path.Combine(dir, "machine.cfg");
        }

        /// <summary>Gespeicherte Verfahrwege laden (falls vorhanden).</summary>
        public static void Load()
        {
            try
            {
                string p = SettingsPath();
                if (!File.Exists(p)) return;
                foreach (string line in File.ReadAllLines(p))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                    double v;
                    if (!double.TryParse(line.Substring(eq + 1).Trim(),
                            NumberStyles.Any, CultureInfo.InvariantCulture, out v)) continue;
                    if (key == "MX") MX = Clamp(v);
                    else if (key == "MY") MY = Clamp(v);
                    else if (key == "MZ") MZ = Clamp(v);
                }
            }
            catch { }
        }

        /// <summary>Aktuelle Verfahrwege dauerhaft speichern.</summary>
        public static void Save()
        {
            try
            {
                string p = SettingsPath();
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllText(p,
                    "MX=" + MX.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                    "MY=" + MY.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                    "MZ=" + MZ.ToString(CultureInfo.InvariantCulture) + "\r\n");
            }
            catch { }
        }
    }

    /// <summary>
    /// Software-3D-Ansicht (GDI+). Zeichnet Tisch (Ebene bei Z=0), Verfahrraum,
    /// Werkstück-Nullpunkt (Achsen) und den Werkzeugweg.
    /// Maus: links = drehen, rechts = verschieben, Rad = zoom.
    ///
    /// Scene-Konvention: Tischebene bei Z=0, Verfahrraum nach oben (Z 0..MZ).
    /// +X rechts, +Y hinten/oben, +Z oben. Maschinen-Null oben rechts oben (MX/2,MY/2,MZ).
    /// Der GCode-Nullpunkt liegt bei WorkOffset (Standard 0,0,0 = Tischmitte auf der Ebene).
    /// </summary>
    public sealed class Viewport3D : Control
    {
        private GProgram _program;
        public int SimIndex;
        public double SimFrac;
        public Vec3 ToolPos;                 // in GCode-Koordinaten
        private Vec3 _workOffset = new Vec3(0, 0, 0);

        // Kamera
        private double _yaw = 0.0;
        private double _pitch = 0.62;
        private double _dist = 1600;
        private Vec3 _target = new Vec3(0, 0, Machine.ZeroZ / 2);

        private Point _lastMouse;
        private bool _dragOrbit, _dragPan;

        private Vec3 _bbMin, _bbMax;

        private readonly Color _bg = Color.FromArgb(0x0e, 0x12, 0x18);
        private readonly Pen _penBox = new Pen(Color.FromArgb(0x3a, 0x46, 0x58));
        private readonly Pen _penGrid = new Pen(Color.FromArgb(0x24, 0x2c, 0x38));
        private readonly Pen _penX = new Pen(Color.FromArgb(0xff, 0x4d, 0x4d), 2f);
        private readonly Pen _penY = new Pen(Color.FromArgb(0x38, 0xd6, 0x6b), 2f);
        private readonly Pen _penZ = new Pen(Color.FromArgb(0x4d, 0xa3, 0xff), 2f);
        // Bewegungsfarben: Eilgang=orange, Vorschub=cyan, Bogen=violett
        private static readonly Color ColRapid = Color.FromArgb(0xff, 0x90, 0x22);
        private static readonly Color ColFeed = Color.FromArgb(0x22, 0xd3, 0xee);
        private static readonly Color ColArc = Color.FromArgb(0xc0, 0x78, 0xff);
        private readonly Pen _penRapidPrev = new Pen(Color.FromArgb(110, ColRapid));
        private readonly Pen _penFeedPrev = new Pen(Color.FromArgb(110, ColFeed));
        private readonly Pen _penArcPrev = new Pen(Color.FromArgb(110, ColArc));
        private readonly Pen _penRapidTrav = new Pen(ColRapid, 2.4f);
        private readonly Pen _penFeedTrav = new Pen(ColFeed, 2.4f);
        private readonly Pen _penArcTrav = new Pen(ColArc, 2.4f);
        private readonly Pen _penCross = new Pen(Color.FromArgb(0xff, 0xd2, 0x00), 1.4f);
        private readonly Pen _penTool = new Pen(Color.FromArgb(0xff, 0x6a, 0x1a), 2f);
        private readonly Pen _penDrop = new Pen(Color.FromArgb(0x55, 0x61, 0x73));
        private readonly Brush _brZero = new SolidBrush(Color.White);
        private readonly Brush _brDot = new SolidBrush(Color.FromArgb(0xff, 0xd2, 0x00));
        private readonly Brush _brMZero = new SolidBrush(Color.FromArgb(0xb8, 0xc4, 0xd4));
        private readonly Font _axisFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Font _tagFont = new Font("Segoe UI", 8f, FontStyle.Bold);

        public Viewport3D()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = _bg;
            ComputeBounds();
        }

        public GProgram Program => _program;
        public Vec3 WorkOffset => _workOffset;

        public void SetProgram(GProgram p, bool refit = true)
        {
            _program = p;
            ComputeBounds();
            if (refit) FrameView();
            Invalidate();
        }

        // Szenen-Position des Werkstück-Nullpunkts (nur für Fadenkreuz/Achsen)
        public void SetWorkOffset(Vec3 o)
        {
            _workOffset = o;
            Invalidate();
        }

        public void ResetView()
        {
            _yaw = 0.0; _pitch = 0.62;
            FrameView();
            Invalidate();
        }

        // Positionen liegen bereits in Szenen-Koordinaten (Offset wurde beim Parsen berücksichtigt).
        private Vec3 S(Vec3 g) => g;

        private void ComputeBounds()
        {
            _bbMin = new Vec3(-Machine.MX / 2, -Machine.MY / 2, 0);
            _bbMax = new Vec3(Machine.MX / 2, Machine.MY / 2, Machine.MZ);
            if (_program == null || _program.Moves.Count == 0) return;
            foreach (var m in _program.Moves)
            {
                Grow(S(m.P0)); Grow(S(m.P1));
            }
        }

        private void Grow(Vec3 p)
        {
            if (p.X < _bbMin.X) _bbMin.X = p.X; if (p.X > _bbMax.X) _bbMax.X = p.X;
            if (p.Y < _bbMin.Y) _bbMin.Y = p.Y; if (p.Y > _bbMax.Y) _bbMax.Y = p.Y;
            if (p.Z < _bbMin.Z) _bbMin.Z = p.Z; if (p.Z > _bbMax.Z) _bbMax.Z = p.Z;
        }

        private void FrameView()
        {
            _target = new Vec3(
                (_bbMin.X + _bbMax.X) / 2,
                (_bbMin.Y + _bbMax.Y) / 2,
                (_bbMin.Z + _bbMax.Z) / 2);
            double sx = _bbMax.X - _bbMin.X, sy = _bbMax.Y - _bbMin.Y, sz = _bbMax.Z - _bbMin.Z;
            double radius = 0.5 * Math.Sqrt(sx * sx + sy * sy + sz * sz);
            if (radius < 1) radius = Machine.MY;
            double fov = 45.0 * Math.PI / 180.0;
            _dist = (radius / Math.Sin(fov / 2.0)) * 1.15;
        }

        private Vec3 EyeDir()
        {
            return new Vec3(
                Math.Sin(_yaw) * Math.Cos(_pitch),
                -Math.Cos(_yaw) * Math.Cos(_pitch),
                Math.Sin(_pitch));
        }

        // ---------------- Maus ----------------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _lastMouse = e.Location;
            if (e.Button == MouseButtons.Left) _dragOrbit = true;
            else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle) _dragPan = true;
            Focus();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragOrbit = _dragPan = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int dx = e.X - _lastMouse.X, dy = e.Y - _lastMouse.Y;
            _lastMouse = e.Location;

            if (_dragOrbit)
            {
                _yaw += dx * 0.01;
                _pitch += dy * 0.01;
                if (_pitch > 1.5) _pitch = 1.5;
                if (_pitch < -1.5) _pitch = -1.5;
                Invalidate();
            }
            else if (_dragPan)
            {
                Vec3 dir = EyeDir();
                Vec3 eye = _target + dir * _dist;
                Vec3 forward = (_target - eye).Normalized();
                Vec3 up = new Vec3(0, 0, 1);
                Vec3 right = Vec3.Cross(forward, up).Normalized();
                Vec3 camUp = Vec3.Cross(right, forward).Normalized();
                double scale = _dist * 0.0016;
                _target = _target - right * (dx * scale) + camUp * (dy * scale);
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            double factor = e.Delta > 0 ? 0.9 : 1.1;
            _dist *= factor;
            if (_dist < 20) _dist = 20;
            if (_dist > 20000) _dist = 20000;
            Invalidate();
        }

        // ---------------- Zeichnen ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_bg);
            int w = Math.Max(1, Width), h = Math.Max(1, Height);

            Vec3 dir = EyeDir();
            Vec3 eye = _target + dir * _dist;
            Vec3 up = new Vec3(0, 0, 1);
            Mat4 view = Mat4.LookAt(eye, _target, up);
            Mat4 proj = Mat4.Perspective(45.0 * Math.PI / 180.0, (double)w / h, 1.0, 40000.0);
            Mat4 vp = Mat4.Multiply(proj, view);

            g.SmoothingMode = SmoothingMode.HighSpeed;
            DrawGrid(g, vp, w, h);
            DrawBox(g, vp, w, h);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawMachineZero(g, vp, w, h);
            DrawWorkZero(g, vp, w, h);

            if (_program != null && _program.Moves.Count > 0)
            {
                g.SmoothingMode = SmoothingMode.HighSpeed;
                DrawToolpathPreview(g, vp, w, h);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawTraveled(g, vp, w, h);
                DrawTool(g, vp, w, h);
            }

            DrawLegend(g, w, h);
        }

        private void DrawLegend(Graphics g, int w, int h)
        {
            string[] labels = { "Eilgang (G0)", "Vorschub (G1)", "Bogen (G2/G3)" };
            Pen[] pens = { _penRapidTrav, _penFeedTrav, _penArcTrav };
            int rowH = 18, pad = 8, sw = 22, bw = 154;
            int bh = pad * 2 + rowH * labels.Length;
            int x = w - bw - 12, y = 12;
            if (x < 0) return;

            using (var bg = new SolidBrush(Color.FromArgb(200, 0x14, 0x19, 0x20)))
                g.FillRectangle(bg, x, y, bw, bh);
            using (var bp = new Pen(Color.FromArgb(0x31, 0x3b, 0x49)))
                g.DrawRectangle(bp, x, y, bw, bh);

            for (int i = 0; i < labels.Length; i++)
            {
                int ry = y + pad + i * rowH + rowH / 2;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLine(pens[i], x + pad, ry, x + pad + sw, ry);
                TextRenderer.DrawText(g, labels[i], _tagFont,
                    new Point(x + pad + sw + 6, y + pad + i * rowH + 2), Color.FromArgb(0xc8, 0xd3, 0xe0));
            }
        }

        private bool Project(Mat4 vp, Vec3 p, int w, int h, out PointF s)
        {
            double x, y, z, wc;
            vp.TransformPoint(p, out x, out y, out z, out wc);
            if (wc <= 1e-6) { s = PointF.Empty; return false; }
            double nx = x / wc, ny = y / wc;
            s = new PointF((float)((nx * 0.5 + 0.5) * w), (float)((1.0 - (ny * 0.5 + 0.5)) * h));
            return true;
        }

        private void Line3D(Graphics g, Pen pen, Mat4 vp, Vec3 a, Vec3 b, int w, int h)
        {
            PointF pa, pb;
            if (Project(vp, a, w, h, out pa) && Project(vp, b, w, h, out pb))
                g.DrawLine(pen, pa, pb);
        }

        private void DrawGrid(Graphics g, Mat4 vp, int w, int h)
        {
            double x0 = -Machine.MX / 2, x1 = Machine.MX / 2;
            double y0 = -Machine.MY / 2, y1 = Machine.MY / 2;
            for (double x = x0; x <= x1 + 0.5; x += 50)
                Line3D(g, _penGrid, vp, new Vec3(x, y0, 0), new Vec3(x, y1, 0), w, h);
            for (double y = y0; y <= y1 + 0.5; y += 50)
                Line3D(g, _penGrid, vp, new Vec3(x0, y, 0), new Vec3(x1, y, 0), w, h);
        }

        private void DrawBox(Graphics g, Mat4 vp, int w, int h)
        {
            double x0 = -Machine.MX / 2, x1 = Machine.MX / 2;
            double y0 = -Machine.MY / 2, y1 = Machine.MY / 2;
            double z0 = 0, z1 = Machine.MZ;
            Vec3[] c =
            {
                new Vec3(x0,y0,z0), new Vec3(x1,y0,z0), new Vec3(x1,y1,z0), new Vec3(x0,y1,z0),
                new Vec3(x0,y0,z1), new Vec3(x1,y0,z1), new Vec3(x1,y1,z1), new Vec3(x0,y1,z1)
            };
            int[,] edges = { {0,1},{1,2},{2,3},{3,0}, {4,5},{5,6},{6,7},{7,4}, {0,4},{1,5},{2,6},{3,7} };
            for (int i = 0; i < edges.GetLength(0); i++)
                Line3D(g, _penBox, vp, c[edges[i, 0]], c[edges[i, 1]], w, h);
        }

        private void DrawMachineZero(Graphics g, Mat4 vp, int w, int h)
        {
            // Maschinen-Null: obere rechte Tischecke, Z = ZeroZ (mm über Tisch)
            Vec3 m0 = new Vec3(Machine.MX / 2, Machine.MY / 2, Machine.ZeroZ);
            PointF s;
            if (Project(vp, m0, w, h, out s))
            {
                g.FillEllipse(_brMZero, s.X - 3, s.Y - 3, 6, 6);
                g.DrawString("M0", _tagFont, _brMZero, s.X + 5, s.Y - 6);
            }
        }

        private void DrawWorkZero(Graphics g, Mat4 vp, int w, int h)
        {
            Vec3 o = _workOffset;                       // GCode-Nullpunkt in Scene
            Vec3 onPlane = new Vec3(o.X, o.Y, 0);
            // Lotlinie auf die Ebene (falls Z-Offset != 0)
            Line3D(g, _penDrop, vp, o, onPlane, w, h);
            // Fadenkreuz am Nullpunkt
            Line3D(g, _penCross, vp, o + new Vec3(-25, 0, 0), o + new Vec3(25, 0, 0), w, h);
            Line3D(g, _penCross, vp, o + new Vec3(0, -25, 0), o + new Vec3(0, 25, 0), w, h);
            PointF s;
            if (Project(vp, o, w, h, out s))
                g.FillEllipse(_brDot, s.X - 3, s.Y - 3, 6, 6);

            // Achsen am Werkstück-Nullpunkt: +X rechts, +Y hinten/oben, +Z oben
            const double L = 150;
            DrawAxis(g, vp, o, o + new Vec3(L, 0, 0), _penX, "X", w, h);
            DrawAxis(g, vp, o, o + new Vec3(0, L, 0), _penY, "Y", w, h);
            DrawAxis(g, vp, o, o + new Vec3(0, 0, L), _penZ, "Z", w, h);
        }

        private void DrawAxis(Graphics g, Mat4 vp, Vec3 origin, Vec3 end, Pen pen, string label, int w, int h)
        {
            Line3D(g, pen, vp, origin, end, w, h);
            Vec3 lbl = origin + (end - origin) * 1.12;
            PointF s;
            if (Project(vp, lbl, w, h, out s))
                using (var br = new SolidBrush(pen.Color))
                    g.DrawString(label, _axisFont, br, s.X - 6, s.Y - 8);
        }

        private Pen PreviewPen(MoveKind k)
        {
            return k == MoveKind.Rapid ? _penRapidPrev : (k == MoveKind.Arc ? _penArcPrev : _penFeedPrev);
        }

        private Pen TravPen(MoveKind k)
        {
            return k == MoveKind.Rapid ? _penRapidTrav : (k == MoveKind.Arc ? _penArcTrav : _penFeedTrav);
        }

        private void DrawToolpathPreview(Graphics g, Mat4 vp, int w, int h)
        {
            var moves = _program.Moves;
            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                Line3D(g, PreviewPen(m.Kind), vp, S(m.P0), S(m.P1), w, h);
            }
        }

        private void DrawTraveled(Graphics g, Mat4 vp, int w, int h)
        {
            var moves = _program.Moves;
            int last = Math.Min(SimIndex, moves.Count);
            for (int i = 0; i < last; i++)
                Line3D(g, TravPen(moves[i].Kind), vp, S(moves[i].P0), S(moves[i].P1), w, h);
            if (SimIndex < moves.Count && SimFrac > 0)
                Line3D(g, TravPen(moves[SimIndex].Kind), vp, S(moves[SimIndex].P0), S(ToolPos), w, h);
        }

        private void DrawTool(Graphics g, Mat4 vp, int w, int h)
        {
            Vec3 tip = S(ToolPos);
            Vec3 topShaft = tip + new Vec3(0, 0, 45);
            Line3D(g, _penTool, vp, tip, topShaft, w, h);
            PointF s;
            if (Project(vp, tip, w, h, out s))
                g.FillEllipse(_penTool.Brush, s.X - 4, s.Y - 4, 8, 8);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _penBox.Dispose(); _penGrid.Dispose(); _penX.Dispose(); _penY.Dispose(); _penZ.Dispose();
                _penRapidPrev.Dispose(); _penFeedPrev.Dispose(); _penArcPrev.Dispose();
                _penRapidTrav.Dispose(); _penFeedTrav.Dispose(); _penArcTrav.Dispose();
                _penCross.Dispose(); _penTool.Dispose(); _penDrop.Dispose();
                _brZero.Dispose(); _brDot.Dispose(); _brMZero.Dispose();
                _axisFont.Dispose(); _tagFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
