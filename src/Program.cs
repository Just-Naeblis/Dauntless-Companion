using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DauntlessCompanion
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                using (Process me = Process.GetCurrentProcess())
                    foreach (Process p in Process.GetProcessesByName(me.ProcessName))
                    {
                        try { if (p.Id != me.Id) { p.Kill(); p.WaitForExit(2000); } } catch { }
                        p.Dispose();
                    }
            }
            catch { }

            try
            {
                Dpi.Init();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs te) { Diag.Fail("the overlay", te.Exception); };
                new App(Options.Parse(args)).Run();
                return 0;
            }
            catch (Exception e)
            {
                try
                {
                    string log = Path.Combine(ModPaths.Data(), "healthbar-overlay.log");
                    File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  ERROR: the overlay stopped: " + e + "\r\n");
                }
                catch { }
                return 1;
            }
        }
    }
}
