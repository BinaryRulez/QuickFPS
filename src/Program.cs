using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace QuickFPS
{
    /// <summary>
    /// Without options: installs itself, or says that it is running when it is the installed copy.
    /// --tray: the program itself (started by the scheduled task). --install, --uninstall: with administrator rights.
    /// --quiet: no message box.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Texts.Use("auto");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool quiet = args.Contains("--quiet"); // no message box
            string option = args.FirstOrDefault(a => a != "--quiet") ?? "";
            try
            {
                if (option == "")
                {
                    if (!Installer.IsInstalledCopy) option = "--install";
                    else
                    {
                        if (MessageWindow.AskToOpen()) return 0;
                        if (Installer.StartTask()) return WhenReady(MessageWindow.AskToOpen);
                        option = "--tray"; // the task was removed or disabled
                    }
                }
                if (!IsAdministrator())
                {
                    Process.Start(new ProcessStartInfo(Installer.CurrentExe, quiet ? option + " --quiet" : option) { UseShellExecute = true, Verb = "runas" })?.Dispose();
                    return 0;
                }
                switch (option)
                {
                    case "--install":
                        Installer.Install();
                        return WhenReady(MessageWindow.AskToShow);
                    case "--uninstall":
                        Installer.Uninstall();
                        if (!quiet) MessageBox.Show(Texts.T("QuickFPS est désinstallé.", "QuickFPS is uninstalled."), "QuickFPS", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return 0;
                    case "--tray":
                        using (new Mutex(true, "QuickFPS.Running", out bool first))
                        {
                            if (!first) return 0;
                            using (var application = new TrayApplication()) Application.Run(application);
                        }
                        return 0;
                    default:
                        throw new ArgumentException("Unknown option: " + option);
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1; } // the user refused the administrator rights
            catch (Exception ex)
            {
                if (quiet) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message, "QuickFPS", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>Waits for the copy that was just started, then sends it a request.</summary>
        private static int WhenReady(Func<bool> ask)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                if (ask()) return 0;
                Thread.Sleep(200);
            }
            return 1;
        }

        private static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
