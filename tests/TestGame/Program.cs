using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

/// <summary>
/// A stand-in for a game: shows real Direct3D 11 images (drawn by the processor) at a known rate.
/// TestGame.exe RATE [window]
/// </summary>
internal static unsafe class Program
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainDescription
    {
        public uint Width, Height, RefreshNumerator, RefreshDenominator, Format, Scanline, Scaling, Samples, Quality, Usage, Buffers;
        public IntPtr Window;
        public int Windowed;
        public uint SwapEffect, Flags;
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, uint levelCount,
        uint sdk, ref SwapChainDescription description, out IntPtr chain, out IntPtr device, out int level, out IntPtr context);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Present(IntPtr chain, uint interval, uint flags);

    [STAThread]
    private static void Main(string[] args)
    {
        double rate = double.Parse(args[0]);
        bool isWindow = args.Length > 1 && args[1] == "window";
        var screen = Screen.PrimaryScreen.Bounds;
        using (var form = new Form
        {
            Text = "TestGame",
            FormBorderStyle = isWindow ? FormBorderStyle.Sizable : FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = isWindow ? new Rectangle(100, 100, 500, 400) : screen,
        })
        {
            form.Show();
            form.Activate();
            SetForegroundWindow(form.Handle);
            var description = new SwapChainDescription
            {
                Format = 28, Samples = 1, Usage = 0x20, Buffers = 2, Window = form.Handle, Windowed = 1, SwapEffect = 4, // flip, as in recent games
            };
            const int Warp = 5;
            Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(IntPtr.Zero, Warp, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref description,
                out var chain, out _, out _, out _));
            var present = Marshal.GetDelegateForFunctionPointer<Present>((*(IntPtr**)chain)[8]);
            timeBeginPeriod(1);
            var clock = Stopwatch.StartNew();
            for (long frame = 0; !form.IsDisposed && clock.Elapsed.TotalMinutes < 5; frame++)
            {
                Application.DoEvents();
                present(chain, 0, 1); // only a test: must not be counted
                present(chain, 0, 0);
                while (clock.Elapsed.TotalSeconds < frame / rate) Thread.Sleep(1);
            }
        }
    }
}
