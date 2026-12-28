using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace QuickFPS
{
    /// <summary>What was seen of the last programs in front, kept in memory only, for the user to copy into a message.</summary>
    internal sealed class Diagnostic
    {
        private const int Lines = 60;
        private readonly Queue<string> _lines = new Queue<string>();
        private string _last;

        /// <summary>The part of Windows that assembles the screen: it rests when a game has the whole screen for itself.</summary>
        public static readonly int WindowsCompositor = FindCompositor();

        public void Add(ProgramWindow front, double rate, bool isDirectX, bool isGame, double compositorRate)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0} | {1} | window {2},{3} {4}x{5} | screen {6}x{7} | full screen {8} | scale {9}",
                front.Name, isGame ? "shown" : "not shown", front.Outer.X, front.Outer.Y, front.Outer.Width, front.Outer.Height,
                front.Screen.Width, front.Screen.Height, front.FullScreen, front.Scale);
            // Rates change all the time: one line for each change of the rest, plus one from time to time.
            string kind = rate <= 0 ? "no image" : isDirectX ? "DirectX" : "other";
            if (line + kind == _last && DateTime.Now.Second % 10 != 0) return;
            _last = line + kind;
            _lines.Enqueue(DateTime.Now.ToString("HH:mm:ss ", CultureInfo.InvariantCulture) + line
                + string.Format(CultureInfo.InvariantCulture, " | {0} {1:0} | compositor {2:0}", kind, rate, compositorRate));
            while (_lines.Count > Lines) _lines.Dequeue();
        }

        public override string ToString()
        {
            var text = new StringBuilder("QuickFPS " + Updater.Current + ", " + Environment.OSVersion.VersionString).AppendLine();
            foreach (string line in _lines) text.AppendLine(line);
            return text.ToString();
        }

        private static int FindCompositor()
        {
            int session = Process.GetCurrentProcess().SessionId, found = 0;
            foreach (var process in Process.GetProcessesByName("dwm"))
                using (process) if (process.SessionId == session) found = process.Id;
            return found;
        }
    }
}
