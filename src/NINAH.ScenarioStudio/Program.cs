using System;
using System.Windows.Forms;

namespace NINAH.ScenarioStudio
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string initialPack = args != null && args.Length > 0 ? args[0] : null;
            Application.Run(new MainForm(initialPack));
        }
    }
}
