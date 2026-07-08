using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MasViewer
{
    public sealed class MainForm : Form
    {
        // Farben (dunkles Thema)
        private static readonly Color CBg = Color.FromArgb(0x12, 0x16, 0x1c);
        private static readonly Color CPanel = Color.FromArgb(0x1b, 0x21, 0x2b);
        private static readonly Color CPanel2 = Color.FromArgb(0x23, 0x2b, 0x37);
        private static readonly Color CLine = Color.FromArgb(0x31, 0x3b, 0x49);
        private static readonly Color CText = Color.FromArgb(0xe7, 0xed, 0xf5);
        private static readonly Color CMuted = Color.FromArgb(0x9a, 0xa7, 0xb8);
        private static readonly Color CX = Color.FromArgb(0xff, 0x4d, 0x4d);
        private static readonly Color CY = Color.FromArgb(0x38, 0xd6, 0x6b);
        private static readonly Color CZ = Color.FromArgb(0x4d, 0xa3, 0xff);

        private SplitContainer _split;
        private Viewport3D _viewport;
        private TableLayoutPanel _tlp;
        private Button _btnStart, _btnPause, _btnStop, _btnStep, _btnLine, _btnOp;
        private TrackBar _tbSpeed, _tbProgress;
        private Label _lblSpeed, _lblProg, _lblX, _lblY, _lblZ, _lblStat1, _lblStat2;
        private NumericUpDown _numX, _numY, _numZ;
        private Label _lblFeedVal, _lblRpm, _lblRangeX, _lblRangeY, _lblRangeZ;
        private ListBox _lstGcode;
        private TextBox _txtEdit;
        private Button _btnEdit, _btnSave, _btnSaveAs;
        private bool _editing;
        private string _currentPath;   // Pfad der aktuellen Datei (null = keine/Beispiel)

        // Min/Max des gesamten Programms (Werkstückkoordinaten)
        private Vec3 _extMin, _extMax;
        private bool _hasExt;
        private bool _suppressOffset;   // unterdrückt ApplyWorkOffset bei programmatischer Feldänderung

        // Simulation
        private GProgram _program;
        private string _rawText;                 // Roh-GCode (für Neu-Parsen bei Offset-Änderung)
        private Vec3 _workOffset = new Vec3(0, 0, 0);
        private double[] _cumLen = new double[0];
        private double _totalLen;
        private int _simIndex;
        private double _simFrac;
        private bool _playing;
        private int _playTarget = int.MaxValue;   // Ziel-Move-Index (für Operation); MaxValue = bis Ende
        private double _speedMul = 3.0;
        private Vec3 _toolPos;
        private const double RapidFeed = 6000;

        // Hervorhebung in der GCode-Liste
        private int _curLine = -1;       // aktuell simulierte Zeile
        private int _opLineFrom = -1;    // erste Zeile der aktuellen Operation
        private int _opLineTo = -1;      // letzte Zeile der aktuellen Operation
        private int _lastCurLine = -2;

        private readonly System.Windows.Forms.Timer _timer;
        private readonly Stopwatch _sw = new Stopwatch();
        private long _lastMs;
        private bool _updatingProgress;

        public MainForm(string startupFile)
        {
            Text = "MasViewer – 3D GCode Simulation (3-Achsen CNC)";
            BackColor = CBg;
            ForeColor = CText;
            Width = 1240; Height = 800;
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Maximized;   // maximiert starten
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            MinimumSize = new Size(900, 600);

            BuildUi();

            _timer = new System.Windows.Forms.Timer { Interval = 25 };
            _timer.Tick += Timer_Tick;
            _sw.Start();
            _lastMs = _sw.ElapsedMilliseconds;
            _timer.Start();

            Shown += (s, e) =>
            {
                try
                {
                    int wsplit = _split.Width;
                    int dist = 400;
                    if (dist > wsplit - 300) dist = Math.Max(340, wsplit - 300);
                    _split.SplitterDistance = dist;   // zuerst gültige Distanz
                    _split.Panel1MinSize = 340;       // dann Mindestgrößen
                    _split.Panel2MinSize = 300;
                }
                catch { }
                bool loaded = false;
                if (!string.IsNullOrEmpty(startupFile))
                {
                    try
                    {
                        if (File.Exists(startupFile))
                        {
                            LoadProgram(File.ReadAllText(startupFile), Path.GetFileName(startupFile));
                            _currentPath = startupFile;
                            loaded = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Datei konnte nicht geladen werden:\n" + ex.Message,
                            "MasViewer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                if (!loaded) LoadProgram(SampleGCode, "Beispiel");
            };
        }

        // ---------------- UI-Aufbau ----------------
        private void BuildUi()
        {
            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 6,
                FixedPanel = FixedPanel.Panel1,
                BackColor = CLine
            };
            // Panel1MinSize/Panel2MinSize/SplitterDistance werden erst in Shown gesetzt,
            // wenn der SplitContainer seine echte Breite hat (sonst InvalidOperationException).
            Controls.Add(_split);
            _split.Panel1.BackColor = CPanel;
            _split.Panel2.BackColor = CBg;

            // rechts: Viewport
            _viewport = new Viewport3D { Dock = DockStyle.Fill };
            _split.Panel2.Controls.Add(_viewport);
            var hint = new Label
            {
                Text = "Maus: Drehen · Rechte Maus: Verschieben · Rad: Zoom",
                ForeColor = CMuted, BackColor = Color.FromArgb(0x0e, 0x12, 0x18), AutoSize = true,
                Left = 12, Top = 8
            };
            _viewport.Controls.Add(hint);

            // links: 2-zeiliges Raster – oben Bedienung (AutoSize), unten GCode-Liste (füllt).
            // So überlappen sich die Bereiche nie (kein verstecktes Scrollen hinter Buttons).
            var panelRoot = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = CPanel
            };
            panelRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            panelRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panelRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _split.Panel1.Controls.Add(panelRoot);

            _tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(10, 10, 12, 6),
                BackColor = CPanel,
                Margin = new Padding(0)
            };
            _tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            panelRoot.Controls.Add(_tlp, 0, 0);

            _lstGcode = new ListBox
            {
                Dock = DockStyle.Fill, Margin = new Padding(0),
                BackColor = Color.FromArgb(0x0e, 0x12, 0x18), ForeColor = CText,
                BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9f),
                IntegralHeight = false, SelectionMode = SelectionMode.None,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 16
            };
            _lstGcode.DrawItem += GcodeDrawItem;
            _lstGcode.ItemHeight = Math.Max(16, _lstGcode.Font.Height + 3);
            _lstGcode.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                int i = _lstGcode.IndexFromPoint(e.Location);
                if (i >= 0 && i < _lstGcode.Items.Count) JumpToLine(i);
            };
            panelRoot.Controls.Add(_lstGcode, 0, 1);

            // Editier-Textfeld (liegt über der Liste, anfangs versteckt)
            _txtEdit = new TextBox
            {
                Dock = DockStyle.Fill, Margin = new Padding(0), Visible = false,
                Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both, AcceptsTab = true,
                BackColor = Color.FromArgb(0x0e, 0x12, 0x18), ForeColor = CText,
                BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9f)
            };
            panelRoot.Controls.Add(_txtEdit, 0, 1);

            // Titel
            AddFull(new Label { Text = "MasViewer", ForeColor = CText, Font = new Font("Segoe UI", 14f, FontStyle.Bold), AutoSize = true }, 0);
            AddFull(new Label { Text = "3D GCode Simulation · 3-Achsen CNC", ForeColor = CMuted, AutoSize = true }, 0);

            var btnOpen = MakeButton("GCode-Datei öffnen …", true);
            btnOpen.Click += (s, e) => OpenFile();
            AddFull(btnOpen, 10);

            var btnSettings = MakeButton("⚙  Verfahrwege / Einstellungen", false);
            btnSettings.Click += (s, e) => OpenSettings();
            AddFull(btnSettings, 4);

            AddSectionLabel("STEUERUNG");
            _btnStart = MakeButton("▶ Start", true);
            _btnPause = MakeButton("⏸ Pause", false);
            _btnStop = MakeButton("⏹ Stop", false);
            _btnStart.Click += (s, e) => Play();
            _btnPause.Click += (s, e) => { _playing = false; };
            _btnStop.Click += (s, e) => ResetSim();
            AddFull(MakeButtonRow(_btnStart, _btnPause, _btnStop), 4);

            _btnStep = MakeButton("Schritt", false);
            _btnLine = MakeButton("Zeile", false);
            _btnOp = MakeButton("Operation", false);
            _btnStep.Click += (s, e) => StepSegment();
            _btnLine.Click += (s, e) => StepLine();
            _btnOp.Click += (s, e) => StepOperation();
            AddFull(MakeButtonRow(_btnStep, _btnLine, _btnOp), 4);

            // Geschwindigkeit
            _lblSpeed = new Label { Text = "3.0×", ForeColor = CText, AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight };
            _tbSpeed = new TrackBar { Minimum = 1, Maximum = 200, Value = 30, TickStyle = TickStyle.None, Dock = DockStyle.Fill };
            _tbSpeed.Scroll += (s, e) => { _speedMul = _tbSpeed.Value / 10.0; _lblSpeed.Text = _speedMul.ToString("0.0") + "×"; };
            AddFull(MakeSliderRow("Geschwindigkeit", _tbSpeed, _lblSpeed), 8);

            // Fortschritt
            _lblProg = new Label { Text = "0 %", ForeColor = CText, AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight };
            _tbProgress = new TrackBar { Minimum = 0, Maximum = 1000, Value = 0, TickStyle = TickStyle.None, Dock = DockStyle.Fill };
            _tbProgress.Scroll += (s, e) => { if (!_updatingProgress) SeekToFraction(_tbProgress.Value / 1000.0); };
            AddFull(MakeSliderRow("Fortschritt", _tbProgress, _lblProg), 2);

            // Werkstück-Nullpunkt
            AddSectionLabel("GCODE-NULLPUNKT REL. MASCHINE – MM");
            var offRow = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            for (int i = 0; i < 3; i++) offRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
            _numX = MakeOffsetCell(offRow, 0, "X", CX, (decimal)(-Machine.MX / 2.0));
            _numY = MakeOffsetCell(offRow, 1, "Y", CY, (decimal)(-Machine.MY / 2.0));
            _numZ = MakeOffsetCell(offRow, 2, "Z", CZ, 0);
            AddFull(offRow, 2);

            // Werkzeugposition
            AddSectionLabel("WERKZEUGPOSITION – MM");
            var posRow = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            for (int i = 0; i < 3; i++) posRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
            _lblX = MakeCoordCell(posRow, 0, "X", CX);
            _lblY = MakeCoordCell(posRow, 1, "Y", CY);
            _lblZ = MakeCoordCell(posRow, 2, "Z", CZ);
            AddFull(posRow, 2);

            // Vorschub / Drehzahl
            AddSectionLabel("VORSCHUB / DREHZAHL");
            _lblFeedVal = new Label { Text = "Vorschub:  –", ForeColor = CText, AutoSize = true };
            AddFull(_lblFeedVal, 2);
            _lblRpm = new Label { Text = "Drehzahl:  –", ForeColor = CText, AutoSize = true };
            AddFull(_lblRpm, 0);

            // Min/Max über das gesamte Programm
            AddSectionLabel("BEREICH  MIN … MAX (MM)");
            _lblRangeX = new Label { Text = "X:  –", ForeColor = CX, AutoSize = true, Font = new Font("Consolas", 9f) };
            _lblRangeY = new Label { Text = "Y:  –", ForeColor = CY, AutoSize = true, Font = new Font("Consolas", 9f) };
            _lblRangeZ = new Label { Text = "Z:  –", ForeColor = CZ, AutoSize = true, Font = new Font("Consolas", 9f) };
            AddFull(_lblRangeX, 2); AddFull(_lblRangeY, 0); AddFull(_lblRangeZ, 0);

            _lblStat1 = new Label { Text = "Zeile: –", ForeColor = CMuted, AutoSize = true };
            AddFull(_lblStat1, 8);
            _lblStat2 = new Label { Text = "Modus: –", ForeColor = CMuted, AutoSize = true };
            AddFull(_lblStat2, 0);

            AddSectionLabel("GCODE");
            _btnEdit = MakeButton("Bearbeiten", false);
            _btnSave = MakeButton("Speichern", false);
            _btnEdit.Click += (s, e) => ToggleEdit();
            _btnSave.Click += (s, e) => SaveCurrent();
            AddFull(MakeButtonRow(_btnEdit, _btnSave), 2);
            _btnSaveAs = MakeButton("Speichern unter …", false);
            _btnSaveAs.Click += (s, e) => SaveAs();
            AddFull(_btnSaveAs, 4);
        }

        private void AddFull(Control c, int topMargin)
        {
            int r = _tlp.RowCount;
            _tlp.RowCount = r + 1;
            _tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(0, topMargin, 0, 0);
            _tlp.Controls.Add(c, 0, r);
        }

        private void AddSectionLabel(string text)
        {
            AddFull(new Label { Text = text, ForeColor = CMuted, AutoSize = true, Font = new Font("Segoe UI", 8f, FontStyle.Bold) }, 10);
        }

        private Button MakeButton(string text, bool primary)
        {
            var b = new Button
            {
                Text = text, AutoSize = false, Height = 32,
                MinimumSize = new Size(0, 32),
                FlatStyle = FlatStyle.Flat, ForeColor = CText,
                BackColor = primary ? Color.FromArgb(0x1e, 0x4d, 0x7a) : CPanel2,
                UseVisualStyleBackColor = false, Margin = new Padding(3)
            };
            b.FlatAppearance.BorderColor = primary ? Color.FromArgb(0x2f, 0x6d, 0xa8) : CLine;
            return b;
        }

        private TableLayoutPanel MakeButtonRow(params Button[] btns)
        {
            var row = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = btns.Length, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0)
            };
            float pct = 100f / btns.Length;
            for (int i = 0; i < btns.Length; i++)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, pct));
                btns[i].Dock = DockStyle.Fill;
                row.Controls.Add(btns[i], i, 0);
            }
            return row;
        }

        private TableLayoutPanel MakeSliderRow(string caption, TrackBar bar, Label value)
        {
            var row = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52f));
            var cap = new Label { Text = caption, ForeColor = CMuted, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            row.Controls.Add(cap, 0, 0);
            row.Controls.Add(bar, 1, 0);
            value.Dock = DockStyle.Fill;
            row.Controls.Add(value, 2, 0);
            return row;
        }

        private Label MakeCoordCell(TableLayoutPanel parent, int col, string axis, Color color)
        {
            var box = new Panel { Height = 62, Margin = new Padding(3), Dock = DockStyle.Fill, BackColor = CPanel2, MinimumSize = new Size(0, 62) };
            box.Paint += (s, e) => { using (var p = new Pen(color, 3f)) e.Graphics.DrawLine(p, 0, 1, box.Width, 1); };
            var cap = new Label { Text = axis, ForeColor = color, Dock = DockStyle.Top, Height = 18, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 8f) };
            var val = new Label { Text = "0.0", ForeColor = CText, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 13f, FontStyle.Bold) };
            box.Controls.Add(val); box.Controls.Add(cap);
            parent.Controls.Add(box, col, 0);
            return val;
        }

        private NumericUpDown MakeOffsetCell(TableLayoutPanel parent, int col, string axis, Color color, decimal def)
        {
            var box = new Panel { Height = 50, Margin = new Padding(3), Dock = DockStyle.Fill, BackColor = CPanel2, MinimumSize = new Size(0, 50) };
            var cap = new Label { Text = axis, ForeColor = color, Dock = DockStyle.Top, Height = 16, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 8f) };
            var num = new NumericUpDown
            {
                Dock = DockStyle.Bottom, Minimum = -6000, Maximum = 6000, DecimalPlaces = 1, Increment = 1m,
                Value = Math.Max(-6000m, Math.Min(6000m, def)),
                BackColor = Color.FromArgb(0x0e, 0x12, 0x18), ForeColor = CText,
                BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center
            };
            num.ValueChanged += (s, e) => ApplyWorkOffset();
            box.Controls.Add(num); box.Controls.Add(cap);
            parent.Controls.Add(box, col, 0);
            return num;
        }

        // Nullpunktfelder sind maschinenbezogen: X von der Ecke (Mitte = -MX/2), Y = -MY/2, Z ab Ebene.
        // Szenen-Offset = Feldwert + halbe Tischgröße (X/Y), Z unverändert.
        private Vec3 WorkOffsetFromFields()
        {
            return new Vec3((double)_numX.Value + Machine.MX / 2.0,
                            (double)_numY.Value + Machine.MY / 2.0,
                            (double)_numZ.Value);
        }

        private void ApplyWorkOffset()
        {
            if (_viewport == null || _suppressOffset) return;
            _workOffset = WorkOffsetFromFields();
            _viewport.SetWorkOffset(_workOffset);   // Fadenkreuz/Achsen
            if (_rawText != null)
            {
                // Neu parsen, damit Werkstückkoordinaten (und G53) korrekt bleiben
                _program = GCodeParser.Parse(_rawText, _workOffset);
                RebuildCumLen();
                if (_simIndex > _program.Moves.Count) _simIndex = _program.Moves.Count;
                _viewport.SetProgram(_program, false);   // Kamera beibehalten
                UpdateToolAndHud();
            }
        }

        private void OpenSettings()
        {
            using (var dlg = new SettingsForm(Machine.MX, Machine.MY, Machine.MZ))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    Machine.MX = dlg.TravelX;
                    Machine.MY = dlg.TravelY;
                    Machine.MZ = dlg.TravelZ;
                    Machine.Save();        // Verfahrwege dauerhaft speichern

                    // Nullpunktfelder auf neue Tischmitte setzen (X/Y), Z beibehalten
                    _suppressOffset = true;
                    _numX.Value = Math.Max(_numX.Minimum, Math.Min(_numX.Maximum, (decimal)(-Machine.MX / 2.0)));
                    _numY.Value = Math.Max(_numY.Minimum, Math.Min(_numY.Maximum, (decimal)(-Machine.MY / 2.0)));
                    _suppressOffset = false;

                    _workOffset = WorkOffsetFromFields();
                    ReloadProgram(true);   // Tisch/Box + G53/Startposition neu, Kamera einpassen
                }
            }
        }

        // Programm mit aktuellem Rohtext und Offset neu aufbauen
        private void ReloadProgram(bool refit)
        {
            if (_rawText != null)
            {
                _program = GCodeParser.Parse(_rawText, _workOffset);
                RebuildCumLen();
                if (_simIndex > _program.Moves.Count) _simIndex = _program.Moves.Count;
            }
            _viewport.SetWorkOffset(_workOffset);
            _viewport.SetProgram(_program, refit);
            UpdateToolAndHud();
        }

        private void RebuildCumLen()
        {
            int n = _program.Moves.Count;
            _cumLen = new double[n];
            _totalLen = 0;
            for (int i = 0; i < n; i++)
            {
                _totalLen += Vec3.Distance(_program.Moves[i].P0, _program.Moves[i].P1);
                _cumLen[i] = _totalLen;
            }
            ComputeExtents();
            UpdateRangeLabels();
        }

        private void ComputeExtents()
        {
            var moves = _program != null ? _program.Moves : null;
            if (moves == null || moves.Count == 0) { _hasExt = false; return; }
            double xn = double.MaxValue, yn = double.MaxValue, zn = double.MaxValue;
            double xx = double.MinValue, yx = double.MinValue, zx = double.MinValue;
            foreach (var m in moves)
            {
                GrowExt(m.P0, ref xn, ref yn, ref zn, ref xx, ref yx, ref zx);
                GrowExt(m.P1, ref xn, ref yn, ref zn, ref xx, ref yx, ref zx);
            }
            _extMin = new Vec3(xn, yn, zn) - _workOffset;
            _extMax = new Vec3(xx, yx, zx) - _workOffset;
            _hasExt = true;
        }

        private static void GrowExt(Vec3 p, ref double xn, ref double yn, ref double zn,
                                    ref double xx, ref double yx, ref double zx)
        {
            if (p.X < xn) xn = p.X; if (p.X > xx) xx = p.X;
            if (p.Y < yn) yn = p.Y; if (p.Y > yx) yx = p.Y;
            if (p.Z < zn) zn = p.Z; if (p.Z > zx) zx = p.Z;
        }

        private void UpdateRangeLabels()
        {
            if (_lblRangeX == null) return;
            if (!_hasExt)
            {
                _lblRangeX.Text = "X:  –"; _lblRangeY.Text = "Y:  –"; _lblRangeZ.Text = "Z:  –";
                return;
            }
            _lblRangeX.Text = "X: " + Fmt(_extMin.X) + " …" + Fmt(_extMax.X);
            _lblRangeY.Text = "Y: " + Fmt(_extMin.Y) + " …" + Fmt(_extMax.Y);
            _lblRangeZ.Text = "Z: " + Fmt(_extMin.Z) + " …" + Fmt(_extMax.Z);
        }

        private static string Fmt(double v)
        {
            return v.ToString("0.0").PadLeft(8);
        }

        // ---------------- Laden ----------------
        private void OpenFile()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "GCode-Dateien (*.gcode;*.nc;*.tap;*.ngc;*.g;*.txt)|*.gcode;*.nc;*.tap;*.ngc;*.g;*.txt|Alle Dateien (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        LoadProgram(File.ReadAllText(dlg.FileName), Path.GetFileName(dlg.FileName));
                        _currentPath = dlg.FileName;
                        if (_editing) ApplyEdit();   // Editiermodus beenden
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Datei konnte nicht geladen werden:\n" + ex.Message,
                            "MasViewer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        // ---------------- Bearbeiten / Speichern ----------------
        private void ToggleEdit()
        {
            if (!_editing)
            {
                _editing = true;
                _playing = false;
                _txtEdit.Text = _rawText ?? "";
                _txtEdit.Visible = true;
                _txtEdit.BringToFront();
                _lstGcode.Visible = false;
                _btnEdit.Text = "Übernehmen";
            }
            else
            {
                ApplyEdit();
            }
        }

        private void ApplyEdit()
        {
            if (!_editing) return;
            _editing = false;
            string text = _txtEdit.Text;
            _txtEdit.Visible = false;
            _lstGcode.Visible = true;
            _btnEdit.Text = "Bearbeiten";
            string name = _currentPath != null ? Path.GetFileName(_currentPath) : "Bearbeitet";
            LoadProgram(text, name);
        }

        private void SaveCurrent()
        {
            if (_currentPath != null) SaveToPath(_currentPath);
            else SaveAs();
        }

        private void SaveAs()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "GCode-Dateien (*.nc;*.gcode;*.tap;*.ngc;*.g;*.txt)|*.nc;*.gcode;*.tap;*.ngc;*.g;*.txt|Alle Dateien (*.*)|*.*";
                dlg.FileName = _currentPath != null ? Path.GetFileName(_currentPath) : "programm.nc";
                if (dlg.ShowDialog(this) == DialogResult.OK) SaveToPath(dlg.FileName);
            }
        }

        private void SaveToPath(string path)
        {
            string text = _editing ? _txtEdit.Text : (_rawText ?? "");
            try { File.WriteAllText(path, text); }
            catch (Exception ex)
            {
                MessageBox.Show("Speichern fehlgeschlagen:\n" + ex.Message,
                    "MasViewer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _currentPath = path;
            if (_editing)
            {
                // Simulation mit gespeichertem Stand synchronisieren (Liste im Hintergrund)
                LoadProgram(text, Path.GetFileName(path));
            }
            else
            {
                _rawText = text;
                Text = "MasViewer – " + Path.GetFileName(path);
            }
        }

        private void LoadProgram(string text, string name)
        {
            _rawText = text;
            _workOffset = WorkOffsetFromFields();
            _program = GCodeParser.Parse(text, _workOffset);
            RebuildCumLen();

            _lstGcode.BeginUpdate();
            _lstGcode.Items.Clear();
            for (int i = 0; i < _program.RawLines.Length; i++)
                _lstGcode.Items.Add((i + 1).ToString().PadLeft(4) + "  " + _program.RawLines[i]);
            _lstGcode.EndUpdate();

            _viewport.SetWorkOffset(_workOffset);
            _viewport.SetProgram(_program, true);   // Kamera einpassen
            _curLine = -1; _opLineFrom = -1; _opLineTo = -1; _lastCurLine = -2;
            Text = "MasViewer – " + name;

            if (_program.Moves.Count == 0)
                MessageBox.Show("Keine auswertbaren Bewegungsbefehle (G0–G3) gefunden.",
                    "MasViewer", MessageBoxButtons.OK, MessageBoxIcon.Information);

            ResetSim();
        }

        // ---------------- Simulation ----------------
        private void Play()
        {
            if (_program == null || _program.Moves.Count == 0) return;
            if (_simIndex >= _program.Moves.Count) ResetSim();
            _playTarget = _program.Moves.Count;
            _playing = true;
            _lastMs = _sw.ElapsedMilliseconds;
        }

        private void ResetSim()
        {
            _simIndex = 0; _simFrac = 0; _playing = false;
            _playTarget = int.MaxValue;
            UpdateToolAndHud();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (!_playing || _program == null || _program.Moves.Count == 0) { _lastMs = _sw.ElapsedMilliseconds; return; }

            long now = _sw.ElapsedMilliseconds;
            double dt = (now - _lastMs) / 1000.0;
            _lastMs = now;
            if (dt > 0.1) dt = 0.1;

            var moves = _program.Moves;
            int limit = Math.Min(_playTarget, moves.Count);
            double budget = dt * _speedMul * 30.0;

            while (budget > 0 && _simIndex < limit)
            {
                var m = moves[_simIndex];
                double segLen = Math.Max(Vec3.Distance(m.P0, m.P1), 1e-6);
                double feedPerSec = (m.Rapid ? RapidFeed : (m.Feed > 0 ? m.Feed : 800)) / 60.0;
                double advanceMM = budget * (feedPerSec / 50.0);
                double remainMM = segLen * (1 - _simFrac);
                if (advanceMM >= remainMM)
                {
                    budget -= remainMM / (feedPerSec / 50.0);
                    _simIndex++; _simFrac = 0;
                    if (_simIndex >= limit) break;
                }
                else
                {
                    _simFrac += advanceMM / segLen;
                    budget = 0;
                }
            }
            if (_simIndex >= limit) { _simIndex = limit; _simFrac = 0; _playing = false; }
            UpdateToolAndHud();
        }

        private void StepSegment()
        {
            if (_program == null || _program.Moves.Count == 0) return;
            _playing = false;
            if (_simFrac > 0) { _simFrac = 0; _simIndex++; }
            else _simIndex++;
            if (_simIndex > _program.Moves.Count) _simIndex = _program.Moves.Count;
            _simFrac = 0;
            UpdateToolAndHud();
        }

        private void StepLine()
        {
            if (_program == null || _program.Moves.Count == 0) return;
            _playing = false;
            var moves = _program.Moves;
            if (_simIndex >= moves.Count) return;
            int curLine = moves[Math.Min(_simIndex, moves.Count - 1)].Line;
            _simFrac = 0;
            while (_simIndex < moves.Count && moves[_simIndex].Line == curLine) _simIndex++;
            _simFrac = 0;
            UpdateToolAndHud();
        }

        // Simuliert vom aktuellen G-Befehl bis zum nächsten G-Befehl (Operationsgrenze)
        private void StepOperation()
        {
            if (_program == null || _program.Moves.Count == 0) return;
            var moves = _program.Moves;
            if (_simIndex >= moves.Count) return;
            int j = _simIndex + 1;
            while (j < moves.Count && !moves[j].OpStart) j++;
            _playTarget = j;
            _playing = true;
            _lastMs = _sw.ElapsedMilliseconds;
        }

        // Klick in die GCode-Liste: Simulation auf diese Zeile setzen und von dort fortsetzen
        private void JumpToLine(int line)
        {
            if (_program == null || _program.Moves.Count == 0) return;
            var moves = _program.Moves;
            int idx = moves.Count;   // Standard: keine Bewegung an/nach dieser Zeile -> Ende
            for (int i = 0; i < moves.Count; i++)
            {
                if (moves[i].Line >= line) { idx = i; break; }
            }
            _simIndex = idx;
            _simFrac = 0;
            _lastCurLine = -2;                 // Hervorhebung neu zeichnen erzwingen
            _playing = false;                  // nur positionieren; Fortsetzen per Start
            UpdateToolAndHud();
        }

        private void SeekToFraction(double f)
        {
            if (_program == null || _totalLen <= 0) return;
            _playing = false;
            double targetLen = f * _totalLen;
            int i = 0;
            while (i < _cumLen.Length && _cumLen[i] < targetLen) i++;
            if (i >= _program.Moves.Count) { _simIndex = _program.Moves.Count; _simFrac = 0; }
            else
            {
                double segStart = i > 0 ? _cumLen[i - 1] : 0;
                double segLen = _cumLen[i] - segStart;
                _simIndex = i;
                _simFrac = segLen > 0 ? (targetLen - segStart) / segLen : 0;
            }
            UpdateToolAndHud();
        }

        private void UpdateToolAndHud()
        {
            var moves = _program != null ? _program.Moves : null;
            if (moves == null || moves.Count == 0) _toolPos = new Vec3(_workOffset.X, _workOffset.Y, Machine.MZ);
            else if (_simIndex >= moves.Count) _toolPos = moves[moves.Count - 1].P1;
            else _toolPos = Vec3.Lerp(moves[_simIndex].P0, moves[_simIndex].P1, _simFrac);

            _viewport.SimIndex = _simIndex;
            _viewport.SimFrac = _simFrac;
            _viewport.ToolPos = _toolPos;
            _viewport.Invalidate();

            // Anzeige in Werkstückkoordinaten (Szene minus Nullpunkt-Offset)
            Vec3 disp = _toolPos - _workOffset;
            _lblX.Text = disp.X.ToString("0.0");
            _lblY.Text = disp.Y.ToString("0.0");
            _lblZ.Text = disp.Z.ToString("0.0");

            if (moves != null && moves.Count > 0)
            {
                int idx = Math.Min(_simIndex, moves.Count - 1);
                var cur = moves[idx];
                _lblStat1.Text = "Zeile: " + (cur.Line + 1);
                _lblFeedVal.Text = "Vorschub:  " + (cur.Feed > 0 ? Math.Round(cur.Feed) + " mm/min" : "–");
                _lblRpm.Text = "Drehzahl:  " + (cur.Spindle > 0 ? Math.Round(cur.Spindle) + " 1/min" : "–");
                string modus = cur.Kind == MoveKind.Rapid ? "G0 Eilgang"
                             : cur.Kind == MoveKind.Arc ? "G2/G3 Bogen" : "G1 Vorschub";
                _lblStat2.Text = "Modus: " + modus;

                // Bereich der aktuellen Operation bestimmen (OpStart-Grenzen)
                int opStart = idx; while (opStart > 0 && !moves[opStart].OpStart) opStart--;
                int opEnd = opStart + 1; while (opEnd < moves.Count && !moves[opEnd].OpStart) opEnd++;
                opEnd = Math.Min(opEnd - 1, moves.Count - 1);
                _curLine = cur.Line;
                _opLineFrom = moves[opStart].Line;
                _opLineTo = moves[opEnd].Line;

                if (_curLine != _lastCurLine)
                {
                    _lastCurLine = _curLine;
                    if (_curLine >= 0 && _curLine < _lstGcode.Items.Count)
                    {
                        int top = _curLine - 6; if (top < 0) top = 0;
                        _lstGcode.TopIndex = top;
                    }
                    _lstGcode.Invalidate();
                }
            }

            double frac = 0;
            if (_totalLen > 0 && moves != null)
            {
                double done = (_simIndex > 0 ? _cumLen[Math.Min(_simIndex - 1, _cumLen.Length - 1)] : 0)
                            + (_simIndex < moves.Count ? Vec3.Distance(moves[_simIndex].P0, _toolPos) : 0);
                frac = Math.Min(1.0, done / _totalLen);
            }
            _updatingProgress = true;
            int pv = (int)Math.Round(frac * 1000);
            if (pv < _tbProgress.Minimum) pv = _tbProgress.Minimum;
            if (pv > _tbProgress.Maximum) pv = _tbProgress.Maximum;
            _tbProgress.Value = pv;
            _updatingProgress = false;
            _lblProg.Text = (int)Math.Round(frac * 100) + " %";
        }

        // Eigenzeichnung der GCode-Liste: aktuelle Operation + aktuelle Zeile hervorheben
        private void GcodeDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _lstGcode.Items.Count) return;

            bool inOp = _opLineFrom >= 0 && e.Index >= _opLineFrom && e.Index <= _opLineTo;
            Color bg;
            if (e.Index == _curLine) bg = Color.FromArgb(0x27, 0x46, 0x74);   // aktuelle Zeile
            else if (inOp) bg = Color.FromArgb(0x1a, 0x2c, 0x46);             // aktuelle Operation
            else bg = Color.FromArgb(0x0e, 0x12, 0x18);                       // normal
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);

            string text = _lstGcode.Items[e.Index].ToString();
            Color fg = (e.Index == _curLine || inOp) ? Color.White : Color.FromArgb(0xc8, 0xd3, 0xe0);
            TextRenderer.DrawText(e.Graphics, text, _lstGcode.Font,
                new Point(e.Bounds.Left + 2, e.Bounds.Top + 1), fg);
        }

        // ---------------- Beispielprogramm ----------------
        private const string SampleGCode =
            "; MasViewer Beispiel - Nullpunkt in Tischmitte\r\n" +
            "; Arbeitsraum X +-250, Y +-350, Z 0..-300\r\n" +
            "G21 G90 G17\r\n" +
            "S12000 M3\r\n" +
            "G0 Z5\r\n" +
            "G0 X-150 Y-100\r\n" +
            "G1 Z-5 F300\r\n" +
            "G1 X150 Y-100 F1200\r\n" +
            "G1 X150 Y100\r\n" +
            "G1 X-150 Y100\r\n" +
            "G1 X-150 Y-100\r\n" +
            "G0 Z5\r\n" +
            "G0 X50 Y200\r\n" +
            "G1 Z-4 F300\r\n" +
            "G2 X50 Y200 I-50 J0 F1000\r\n" +
            "G0 Z5\r\n" +
            "G0 X-100 Y-200\r\n" +
            "G1 Z-3 F300\r\n" +
            "G3 X100 Y-200 I100 J0 F900\r\n" +
            "G0 Z5\r\n" +
            "; Bohrbild mit Bohrzyklus G81 (Rueckzug G98 auf Startniveau)\r\n" +
            "G98 G81 X-200 Y300 Z-8 R2 F200\r\n" +
            "X200 Y300\r\n" +
            "X200 Y-300\r\n" +
            "X-200 Y-300\r\n" +
            "G80\r\n" +
            "G53 G0 Z0\r\n" +      // Rückzug auf Maschinen-Null (150 mm über Ebene)
            "G90\r\n" +
            "G0 X0 Y0\r\n" +
            "M30\r\n";
    }
}
