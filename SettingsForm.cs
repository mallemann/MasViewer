using System;
using System.Drawing;
using System.Windows.Forms;

namespace MasViewer
{
    /// <summary>Dialog zur Eingabe der maximalen Verfahrwege (Tisch-/Boxgröße).</summary>
    public sealed class SettingsForm : Form
    {
        private static readonly Color CBg = Color.FromArgb(0x1b, 0x21, 0x2b);
        private static readonly Color CField = Color.FromArgb(0x0e, 0x12, 0x18);
        private static readonly Color CText = Color.FromArgb(0xe7, 0xed, 0xf5);
        private static readonly Color CMuted = Color.FromArgb(0x9a, 0xa7, 0xb8);
        private static readonly Color CLine = Color.FromArgb(0x31, 0x3b, 0x49);

        private readonly NumericUpDown _nx, _ny, _nz;

        public double TravelX { get { return (double)_nx.Value; } }
        public double TravelY { get { return (double)_ny.Value; } }
        public double TravelZ { get { return (double)_nz.Value; } }

        public SettingsForm(double x, double y, double z)
        {
            Text = "Einstellungen – Verfahrwege";
            BackColor = CBg;
            ForeColor = CText;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(320, 210);

            var lblInfo = new Label
            {
                Text = "Maximale Verfahrwege (mm). Bestimmen Tisch- und Boxgröße im Simulationsfenster.",
                ForeColor = CMuted, Left = 16, Top = 14, Width = 288, Height = 40, AutoSize = false
            };
            Controls.Add(lblInfo);

            _nx = MakeRow("X-Verfahrweg", 64, x);
            _ny = MakeRow("Y-Verfahrweg", 98, y);
            _nz = MakeRow("Z-Verfahrweg", 132, z);

            var ok = new Button
            {
                Text = "OK", DialogResult = DialogResult.OK, Left = 132, Top = 168, Width = 84, Height = 30,
                FlatStyle = FlatStyle.Flat, ForeColor = CText, BackColor = Color.FromArgb(0x1e, 0x4d, 0x7a),
                UseVisualStyleBackColor = false
            };
            ok.FlatAppearance.BorderColor = Color.FromArgb(0x2f, 0x6d, 0xa8);
            var cancel = new Button
            {
                Text = "Abbrechen", DialogResult = DialogResult.Cancel, Left = 222, Top = 168, Width = 84, Height = 30,
                FlatStyle = FlatStyle.Flat, ForeColor = CText, BackColor = Color.FromArgb(0x23, 0x2b, 0x37),
                UseVisualStyleBackColor = false
            };
            cancel.FlatAppearance.BorderColor = CLine;
            Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        private NumericUpDown MakeRow(string caption, int top, double value)
        {
            Controls.Add(new Label { Text = caption, ForeColor = CText, Left = 16, Top = top + 4, Width = 130, AutoSize = false });
            var num = new NumericUpDown
            {
                Left = 150, Top = top, Width = 110, Minimum = 10, Maximum = 5000, DecimalPlaces = 0, Increment = 10m,
                Value = (decimal)Math.Max(10, Math.Min(5000, value)),
                BackColor = CField, ForeColor = CText, BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Right
            };
            var unit = new Label { Text = "mm", ForeColor = CMuted, Left = 266, Top = top + 4, AutoSize = true };
            Controls.Add(num); Controls.Add(unit);
            return num;
        }
    }
}
