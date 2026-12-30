using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace QuickFPS
{
    /// <summary>
    /// Installs into Program Files and starts with Windows through a scheduled task with administrator rights,
    /// so that Windows only asks once. The folder must not be writable by normal programs: they could otherwise
    /// replace the exe and get administrator rights.
    /// </summary>
    internal static class Installer
    {
        private const string Name = "QuickFPS";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;

        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);
        private static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Name + ".lnk");

        public static readonly string InstalledExe = Path.Combine(Folder, Name + ".exe");
        public static readonly string CurrentExe = Assembly.GetExecutingAssembly().Location;

        /// <summary>The limit of FPS. LenovoPowerSwitch looks at it too, to leave the limiter to QuickFPS.</summary>
        public static readonly string FpsLimit = Path.Combine(Folder, "fps-limit.txt");
        public static readonly string OldFpsLimit = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LenovoPowerSwitch", "fps-limit.txt");

        public static bool IsInstalledCopy => string.Equals(CurrentExe, InstalledExe, StringComparison.OrdinalIgnoreCase);

        public static void Install()
        {
            StopRunningInstance();
            Directory.CreateDirectory(Folder);
            if (!IsInstalledCopy) CopyWithRetry();
            CreateTask();
            CreateShortcut();
            using (var key = Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", Name);
                key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                key.SetValue("Publisher", "BinaryRulez");
                key.SetValue("DisplayIcon", InstalledExe);
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
            if (!StartTask()) throw new InvalidOperationException(Texts.T("La tâche planifiée n'a pas démarré.", "The scheduled task did not start."));
        }

        public static void Uninstall()
        {
            StopRunningInstance();
            try
            {
                if (File.Exists(FpsLimit)) new FpsLimiter(new RtssFrameLimit(), FpsLimit, _ => false, () => DateTime.UtcNow).Remove();
            }
            catch (InvalidOperationException) { } // the limiter is not there any more
            RunSchtasks("/delete /f /tn " + Name);
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);
            Registry.CurrentUser.DeleteSubKeyTree(Settings.KeyPath, false);
            File.Delete(Shortcut);
            // A running exe cannot be deleted, but it can be moved.
            if (IsInstalledCopy) File.Move(CurrentExe, Path.Combine(Path.GetTempPath(), Name + "-" + Guid.NewGuid().ToString("N") + ".tmp"));
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        /// <summary>Starts the installed copy with administrator rights, without any question from Windows.</summary>
        public static bool StartTask() => RunSchtasks("/run /tn " + Name) == 0;

        private static void StopRunningInstance()
        {
            MessageWindow.AskToQuit();
            int self = Process.GetCurrentProcess().Id;
            foreach (var process in Process.GetProcessesByName(Name))
                using (process)
                {
                    if (process.Id == self) continue;
                    try
                    {
                        if (process.WaitForExit(4000)) continue;
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } // already gone
                }
        }

        private static void CopyWithRetry()
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Copy(CurrentExe, InstalledExe, true);
                    return;
                }
                catch (IOException) when (attempt < 20) { Thread.Sleep(250); } // the old exe may take a moment to be released
                catch (UnauthorizedAccessException) when (attempt < 20) { Thread.Sleep(250); }
            }
        }

        internal static string TaskXml(string user, string exe) => $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId></LogonTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>5</Priority>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--tray</Arguments></Exec></Actions>
</Task>";

        private static void CreateTask()
        {
            string file = Path.Combine(Folder, "task.xml"); // not in the temp folder, which other programs can write to
            using (var identity = WindowsIdentity.GetCurrent())
                File.WriteAllText(file, TaskXml(identity.User.Value, InstalledExe), Encoding.Unicode);
            try
            {
                if (RunSchtasks("/create /f /tn " + Name + " /xml \"" + file + "\"") != 0)
                    throw new InvalidOperationException(Texts.T("Windows a refusé la tâche de démarrage automatique.", "Windows refused the automatic start task."));
            }
            finally { File.Delete(file); }
        }

        private static int RunSchtasks(string arguments)
        {
            string exe = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            using (var process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true }))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static void CreateShortcut()
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Shortcut });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { InstalledExe });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception) { } // only a convenience: the tray icon gives access to everything
        }
    }
}
