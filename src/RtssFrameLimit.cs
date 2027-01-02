using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using static QuickFPS.Texts;

namespace QuickFPS
{
    /// <summary>
    /// The limit of RTSS (RivaTuner Statistics Server), the limiter of MSI Afterburner. It acts at once in a running game,
    /// and lets the graphics card rest between two images. RTSS does it by loading its own library into the games.
    /// Its global profile is changed through the functions it offers to other programs, as in its SDK.
    /// </summary>
    internal sealed class RtssFrameLimit : IFrameLimit
    {
        private const int LimiterDisabled = 4;

        // Version 7.3.7. The address on the Guru3D mirror and the hash are the ones of the winget package Guru3D.RTSS, of Microsoft.
        private const string Setup = "https://ftp.nluug.nl/pub/games/PC/guru3d/afterburner/%5BGuru3D%5D-RTSSSetup737Build28314.zip",
            SetupExe = "RTSSSetup737.exe", SetupHash = "9B084A8CB3E53EC1A673894D0B66E22B16C9FD8785636B020B2D422F3F2A820E";

        private IntPtr _library;

        /// <summary>The program, or null. Only from Program Files: with administrator rights, nothing that others can replace may be loaded.</summary>
        private static string Folder
        {
            get
            {
                string found = null;
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (var key = root.OpenSubKey(@"Software\Unwinder\RTSS"))
                    found = key?.GetValue("InstallDir") as string ?? key?.GetValue("InstallPath") as string;
                if (found != null && found.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) found = Path.GetDirectoryName(found);
                var safe = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(Environment.GetFolderPath).Where(f => f != "").ToArray();
                return new[] { found, Path.Combine(safe[0], "RivaTuner Statistics Server") }.Where(f => !string.IsNullOrEmpty(f)).Select(Path.GetFullPath)
                    .FirstOrDefault(f => safe.Any(s => f.StartsWith(s + "\\", StringComparison.OrdinalIgnoreCase)) && File.Exists(Path.Combine(f, "RTSS.exe")) && File.Exists(Path.Combine(f, "RTSSHooks64.dll")));
            }
        }

        public bool IsRunning
        {
            get
            {
                var found = Process.GetProcessesByName("RTSS");
                foreach (var process in found) process.Dispose();
                return found.Length > 0;
            }
        }

        public void Run()
        {
            string folder = Folder;
            if (folder == null || IsRunning) return;
            Process.Start(new ProcessStartInfo(Path.Combine(folder, "RTSS.exe")) { WorkingDirectory = folder, WindowStyle = ProcessWindowStyle.Minimized })?.Dispose();
        }

        public Task Close() => Task.Run(() =>
        {
            Thread.Sleep(700); // the running games must first hear that the limit is gone
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            foreach (var process in Process.GetProcessesByName("RTSS"))
                using (process)
                {
                    try
                    {
                        if (process.SessionId != session) continue;
                        // Its window only hides in the notification area when it is closed: its main loop is asked to end.
                        const int Quit = 0x12;
                        foreach (ProcessThread thread in process.Threads) Native.PostThreadMessage(thread.Id, Quit, IntPtr.Zero, IntPtr.Zero);
                        if (process.WaitForExit(4000)) continue;
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } // already gone
                }
        });

        public Task Install() => Task.Run(() =>
        {
            // In the folder of the program: others cannot change the file there before it runs as administrator.
            string folder = Path.Combine(Installer.Folder, "rtss-setup"), zip = Path.Combine(folder, "setup.zip"), exe = Path.Combine(folder, SetupExe);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                try
                {
                    using (var client = new WebClient()) client.DownloadFile(Setup, zip);
                }
                catch (WebException ex) when (ex.Response is HttpWebResponse answer && (int)answer.StatusCode < 500)
                {
                    throw new InvalidOperationException(T("Son fichier n'est plus à l'adresse prévue.", "Its file is no longer at the expected address.")); // trying again would not help
                }
                if (!string.Equals(Updater.Hash(zip), SetupHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(T("Le fichier téléchargé n'est pas celui attendu.", "The downloaded file is not the expected one."));
                using (var archive = ZipFile.OpenRead(zip))
                    (archive.GetEntry(SetupExe) ?? throw new InvalidDataException(T("L'installateur est introuvable.", "The installer is missing."))).ExtractToFile(exe);
                using (var setup = Process.Start(new ProcessStartInfo(exe, "/S") { UseShellExecute = false, WorkingDirectory = folder }))
                {
                    var clock = Stopwatch.StartNew();
                    while (!setup.WaitForExit(100) | HideDirectXSetup())
                        if (clock.Elapsed.TotalMinutes > 5)
                        {
                            if (setup.HasExited) break; // RTSS itself is installed
                            throw new InvalidOperationException(T("Son installation ne se termine pas.", "Its installation does not end."));
                        }
                    if (setup.ExitCode != 0) throw new InvalidOperationException(T("Son installation a échoué", "Its installation has failed") + " (code " + setup.ExitCode + ").");
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } // next time
            }
        });

        /// <summary>
        /// On a PC that lacks them, the setup of RTSS also starts the one of the old DirectX files, of Microsoft, which shows
        /// its progress even when asked to be quiet. RTSS complains when it is started before the end of it.
        /// </summary>
        /// <returns>True while it runs.</returns>
        private static bool HideDirectXSetup()
        {
            var found = Process.GetProcessesByName("dxwsetup").Concat(Process.GetProcessesByName("dxwebsetup")).ToArray();
            var ids = found.Select(p => p.Id).ToArray();
            foreach (var process in found) process.Dispose();
            if (ids.Length == 0) return false;
            Native.EnumWindows((window, parameter) =>
            {
                Native.GetWindowThreadProcessId(window, out int owner);
                if (ids.Contains(owner) && Native.IsWindowVisible(window)) Native.ShowWindow(window, 0);
                return true;
            }, IntPtr.Zero);
            return true;
        }

        public int Read()
        {
            Open();
            Get<OnProfile>("LoadProfile")("");
            var value = new byte[4];
            Check(Get<OnProperty>("GetProfileProperty")("FramerateLimit", value, 4));
            return BitConverter.ToInt32(value, 0);
        }

        public void Write(int fps)
        {
            Open();
            Get<OnProfile>("LoadProfile")(""); // the global one, for every game
            var set = Get<OnProperty>("SetProfileProperty");
            Check(set("FramerateLimit", BitConverter.GetBytes(fps), 4));
            set("FramerateLimitDenominator", BitConverter.GetBytes(1), 4); // unknown to old versions
            Get<OnProfile>("SaveProfile")("");
            Get<NoArgument>("UpdateProfiles")(); // the running games follow
            if (fps > 0 && GetProcAddress(_library, "SetFlags") != IntPtr.Zero) Get<OnFlags>("SetFlags")(~LimiterDisabled, 0);
        }

        private void Open()
        {
            if (_library != IntPtr.Zero) return;
            string folder = Folder;
            if (folder == null) throw new InvalidOperationException(T("RTSS n'est pas installé.", "RTSS is not installed."));
            const uint OwnFolderAndSystem = 0x100 | 0x800;
            _library = LoadLibraryEx(Path.Combine(folder, "RTSSHooks64.dll"), IntPtr.Zero, OwnFolderAndSystem);
            if (_library == IntPtr.Zero) throw new InvalidOperationException(T("RTSS ne répond pas", "RTSS does not answer") + " (code " + Marshal.GetLastWin32Error() + ").");
        }

        private static void Check(bool done)
        {
            if (!done) throw new InvalidOperationException(T("RTSS refuse la limite de FPS. Installe sa dernière version.", "RTSS refuses the FPS limit. Install its latest version."));
        }

        private TFunction Get<TFunction>(string name) where TFunction : Delegate
        {
            IntPtr function = GetProcAddress(_library, name);
            if (function == IntPtr.Zero) throw new InvalidOperationException(T("Cette version de RTSS est trop ancienne. Installe la dernière.", "This version of RTSS is too old. Install the latest one."));
            return Marshal.GetDelegateForFunctionPointer<TFunction>(function);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void NoArgument();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private delegate void OnProfile(string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private delegate bool OnProperty(string name, [In, Out] byte[] value, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int OnFlags(int keep, int change);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr library, string name);
    }
}
