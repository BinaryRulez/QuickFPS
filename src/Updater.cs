using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;

namespace QuickFPS
{
    /// <summary>Looks for a newer version on GitHub and installs it.</summary>
    internal static class Updater
    {
        public const string Site = "https://github.com/BinaryRulez/QuickFPS";
        private const string FilePrefix = "QuickFPS-update-";

        public static Version Current
        {
            get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, v.Build); }
        }

        /// <returns>The newer version, or null.</returns>
        public static Version Check()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Site + "/releases/latest");
            request.AllowAutoRedirect = false; // the address it leads to ends with the version
            request.UserAgent = "QuickFPS";
            request.Timeout = 20000;
            using (var response = request.GetResponse())
            {
                string address = response.Headers["Location"] ?? "";
                if (address.EndsWith("/releases", StringComparison.Ordinal)) return null; // nothing is published
                if (!Version.TryParse(address.Substring(address.LastIndexOf('/') + 1).TrimStart('v'), out var latest))
                    throw new InvalidDataException(Texts.T("Réponse inattendue de GitHub.", "Unexpected answer from GitHub."));
                return latest > Current ? latest : null;
            }
        }

        /// <summary>Downloads, checks and starts the new version, which replaces this one.</summary>
        public static void Install(Version version)
        {
            // Next to the installed exe: ordinary programs cannot change the file there before it runs as administrator.
            string file = Path.Combine(Installer.Folder, FilePrefix + version + ".exe");
            string address = Site + "/releases/download/v" + version + "/";
            using (var client = new WebClient())
            {
                client.DownloadFile(address + "QuickFPS.exe", file);
                string expected = client.DownloadString(address + "SHA256SUMS.txt").Split('\n')
                    .Select(l => l.Trim()).First(l => l.EndsWith("  QuickFPS.exe", StringComparison.Ordinal)).Split(' ')[0];
                if (!string.Equals(expected, Hash(file), StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                    throw new InvalidDataException(Texts.T("Le fichier téléchargé est abîmé.", "The downloaded file is damaged."));
                }
            }
            Process.Start(new ProcessStartInfo(file, "--install --quiet") { UseShellExecute = false })?.Dispose();
        }

        /// <summary>Removes what the last update left behind.</summary>
        public static void CleanUp()
        {
            try { foreach (string file in Directory.GetFiles(Installer.Folder, FilePrefix + "*.exe")) File.Delete(file); }
            catch (IOException) { }                 // still running: next time
            catch (UnauthorizedAccessException) { }
        }

        internal static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }
    }
}
