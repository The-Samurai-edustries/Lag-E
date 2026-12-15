using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LagE
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            int parent;
            if (args.Length == 3 && args[0] == "--count" && int.TryParse(args[2], out parent)) { Counter.Run(args[1], parent); return; }
            bool first;
            using (var one = new Mutex(true, "E-Dustries-Lag-E", out first))
            {
                if (!first) { MessageBox.Show("Lag-E is already open. Look on your taskbar.", "Lag-E"); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "E-Dustries Lag-E");
                var eng = new Engine(new Store(dir));
                if (!eng.Start()) { MessageBox.Show("Lag-E needs that permission to see which program uses the net.\n\nOpen it again and press Yes.", "Lag-E"); return; }
                Application.Run(new MainForm(eng));
            }
        }
    }
}
