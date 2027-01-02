using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace QuickFPS
{
    internal static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string title);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool PostThreadMessage(int thread, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ChangeWindowMessageFilter(int message, int flag);

        [DllImport("kernel32.dll")]
        public static extern int GetCurrentProcessId();

        [DllImport("kernel32.dll")]
        public static extern IntPtr OpenProcess(int access, bool inherit, int process);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int process);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        public static extern int GetWindowThreadProcessId(IntPtr window, out int process);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr window, WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr window, int relation);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        public delegate void EventCallback(IntPtr hook, uint code, IntPtr window, int item, int child, uint thread, uint time);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, int process, int thread, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr window, out Rect rectangle);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr window, out Rect rectangle);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr window, ref Point point);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(Point point, int flags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetWindowText(IntPtr window, string text);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point position, ref Size size, IntPtr source, ref Point origin, int key, ref BlendFunction blend, int flags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr window, IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr item);

        public delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MonitorInfo { public int Size; public Rect Screen, WorkArea; public int Flags; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BlendFunction { public byte Operation, Flags, SourceConstantAlpha, AlphaFormat; }
    }

    /// <summary>
    /// Hidden window through which another copy of the exe asks the running one to show itself or to quit.
    /// The running one has administrator rights: Windows drops messages from normal programs unless they are allowed here.
    /// </summary>
    internal sealed class MessageWindow : NativeWindow, IDisposable
    {
        private const string Title = "QuickFPS.Messages";
        private static readonly int ShowMessage = Native.RegisterWindowMessage("QuickFPS.Show");
        private static readonly int OpenMessage = Native.RegisterWindowMessage("QuickFPS.Open");
        private static readonly int QuitMessage = Native.RegisterWindowMessage("QuickFPS.Quit");

        /// <summary>ShowRequested: say that the program is running. OpenRequested: open its window.</summary>
        public event Action ShowRequested, OpenRequested, QuitRequested;

        public MessageWindow()
        {
            const int Add = 1;
            Native.ChangeWindowMessageFilter(ShowMessage, Add);
            Native.ChangeWindowMessageFilter(OpenMessage, Add);
            // Lets the tray icon come back when Explorer restarts, or starts after this program.
            Native.ChangeWindowMessageFilter(Native.RegisterWindowMessage("TaskbarCreated"), Add);
            CreateHandle(new CreateParams { Caption = Title });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == ShowMessage) ShowRequested?.Invoke();
            else if (m.Msg == OpenMessage) OpenRequested?.Invoke();
            else if (m.Msg == QuitMessage) QuitRequested?.Invoke();
            else base.WndProc(ref m);
        }

        /// <returns>False when the program is not running.</returns>
        public static bool AskToShow() => Send(ShowMessage);

        public static bool AskToOpen()
        {
            const int AnyProcess = -1;
            Native.AllowSetForegroundWindow(AnyProcess); // this copy was started by a click: the other one may come to the front
            return Send(OpenMessage);
        }

        public static bool AskToQuit() => Send(QuitMessage);

        private static bool Send(int message)
        {
            IntPtr window = Native.FindWindow(null, Title);
            return window != IntPtr.Zero && Native.PostMessage(window, message, IntPtr.Zero, IntPtr.Zero);
        }

        public void Dispose() => DestroyHandle();
    }
}
