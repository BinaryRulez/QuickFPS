using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using Microsoft.Win32;

namespace QuickFPS
{
    /// <summary>The window the user is in, and the program it belongs to.</summary>
    internal sealed class Foreground
    {
        public IntPtr Window;
        public int Process;
        public string Path;
        public Rectangle Client;   // inside of the window, the part on the screen
        public Rectangle Outer, Screen;
        public bool FullScreen;
        public float Scale;        // display scaling: 1.5 for 150 %

        public string Name => System.IO.Path.GetFileName(Path);

        private static int _lastProcess;
        private static string _lastPath;

        /// <returns>Null when there is none, or when it is this program.</returns>
        public static Foreground Read()
        {
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero || Native.IsIconic(window)) return null;
            Native.GetWindowThreadProcessId(window, out int process);
            string path = PathOf(process);
            if (path == null) return null;
            if (path.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                // Microsoft Store apps live inside a frame that belongs to Windows.
                int inner = 0;
                Native.EnumChildWindows(window, (child, _) =>
                {
                    Native.GetWindowThreadProcessId(child, out int owner);
                    if (owner != process) inner = owner;
                    return inner == 0;
                }, IntPtr.Zero);
                if (inner == 0 || (path = PathOf(inner)) == null) return null;
                process = inner;
            }
            if (process == Native.GetCurrentProcessId()) return null;

            Native.GetWindowRect(window, out var outer);
            Native.GetClientRect(window, out var client);
            var origin = new Point(0, 0);
            Native.ClientToScreen(window, ref origin);
            IntPtr monitor = Native.MonitorFromWindow(window, 2);
            var screen = ScreenOf(window);
            const int Style = -16, Caption = 0xC00000;
            return new Foreground
            {
                Window = window,
                Process = process,
                Path = path,
                Client = Rectangle.Intersect(new Rectangle(origin, new Size(client.Right, client.Bottom)), screen),
                Outer = Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, outer.Bottom),
                Screen = screen,
                FullScreen = outer.Left <= screen.Left && outer.Top <= screen.Top && outer.Right >= screen.Right && outer.Bottom >= screen.Bottom
                    && (Native.GetWindowLong(window, Style) & Caption) != Caption,
                Scale = ScaleOf(monitor),
            };
        }

        public static Rectangle ScreenOf(IntPtr window)
        {
            var info = new Native.MonitorInfo { Size = 40 };
            Native.GetMonitorInfo(Native.MonitorFromWindow(window, 2), ref info);
            return Rectangle.FromLTRB(info.Screen.Left, info.Screen.Top, info.Screen.Right, info.Screen.Bottom);
        }

        public static float ScaleOf(IntPtr monitor) => Native.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96f : 1;

        private static string PathOf(int process)
        {
            if (process == _lastProcess && _lastPath != null) return _lastPath;
            // The least intrusive right there is: enough for the path, accepted by anti-cheat programs.
            IntPtr handle = Native.OpenProcess(0x1000, false, process);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(1024);
                int length = path.Capacity;
                if (!Native.QueryFullProcessImageName(handle, 0, path, ref length)) return null;
                _lastProcess = process;
                return _lastPath = path.ToString();
            }
            finally { Native.CloseHandle(handle); }
        }
    }

    /// <summary>The games Windows has recognised itself, for its Game Bar.</summary>
    internal static class WindowsGames
    {
        private static readonly Dictionary<string, bool> Known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static int _readAt;

        public static bool Contains(string path)
        {
            if (Known.TryGetValue(path, out bool known) && Environment.TickCount - _readAt < 30000) return known;
            Known.Clear();
            _readAt = Environment.TickCount;
            using (var children = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                if (children != null)
                    foreach (string name in children.GetSubKeyNames())
                        using (var game = children.OpenSubKey(name))
                            if (game?.GetValue("MatchedExeFullPath") is string exe) Known[exe] = true;
            if (!Known.ContainsKey(path)) Known[path] = false;
            return Known[path];
        }
    }
}
