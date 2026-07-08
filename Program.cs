using System;
using System.Windows.Forms;

namespace MasViewer
{
    internal static class Program
    {
        /// <summary>
        /// Einstiegspunkt. Optionaler Parameter: Pfad zu einer GCode-Datei,
        /// die beim Start direkt geladen wird (z. B. MasViewer.exe C:\Teile\1001.nc).
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Machine.Load();   // gespeicherte Verfahrwege übernehmen

            string startupFile = (args != null && args.Length > 0) ? args[0] : null;
            Application.Run(new MainForm(startupFile));
        }
    }
}
