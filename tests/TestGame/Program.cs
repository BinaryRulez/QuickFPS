using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

/// <summary>
/// A stand-in for a game: shows real Direct3D 11 images (drawn by the processor) at a known rate.
/// TestGame.exe RATE [window] [opengl | plain]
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

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormat
    {
        public ushort Size, Version;
        public uint Flags;
        public byte Type, ColorBits;
        public fixed byte Rest[30];
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormat format);
    [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr dc, int index, ref PixelFormat format);
    [DllImport("gdi32.dll")] private static extern bool SwapBuffers(IntPtr dc);
    [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
    [DllImport("opengl32.dll")] private static extern void glClear(uint mask);

    /// <summary>Returns what shows one image.</summary>
    private static Action StartOpenGl(IntPtr window)
    {
        wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); // OpenGL must be loaded before the pixel format is chosen
        IntPtr dc = GetDC(window);
        var format = new PixelFormat { Size = 40, Version = 1, Flags = 0x25, ColorBits = 32 }; // window, OpenGL, double buffer
        SetPixelFormat(dc, ChoosePixelFormat(dc, ref format), ref format);
        if (!wglMakeCurrent(dc, wglCreateContext(dc))) throw new InvalidOperationException("OpenGL does not start");
        return () => { glClear(0x4000); SwapBuffers(dc); };
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Present(IntPtr chain, uint interval, uint flags);

    private static Action StartDirect3D(IntPtr window, bool isPlain)
    {
        var description = new SwapChainDescription
        {
            Format = 28, Samples = 1, Usage = 0x20, Buffers = 2, Window = window, Windowed = 1, SwapEffect = 4, // flip, as in recent games
        };
        const int Warp = 5;
        Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(IntPtr.Zero, Warp, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref description,
            out var chain, out _, out _, out _));
        var present = Marshal.GetDelegateForFunctionPointer<Present>((*(IntPtr**)chain)[8]);
        return () =>
        {
            if (!isPlain) present(chain, 0, 1); // only a test: must not be counted
            present(chain, 0, 0);
        };
    }

    [STAThread]
    private static void Main(string[] args)
    {
        double rate = double.Parse(args[0]);
        bool isWindow = Array.IndexOf(args, "window") > 0;
        var screen = Screen.PrimaryScreen.Bounds;
        using (var form = new Form
        {
            Text = System.IO.Path.GetFileNameWithoutExtension(Application.ExecutablePath),
            FormBorderStyle = isWindow ? FormBorderStyle.Sizable : FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = isWindow ? new Rectangle(100, 100, 500, 400) : screen,
        })
        {
            form.Show();
            form.Activate();
            SetForegroundWindow(form.Handle);
            var show = Array.IndexOf(args, "opengl") > 0 ? StartOpenGl(form.Handle) : StartDirect3D(form.Handle, Array.IndexOf(args, "plain") > 0);
            timeBeginPeriod(1);
            var clock = Stopwatch.StartNew();
            for (long frame = 0; !form.IsDisposed && clock.Elapsed.TotalMinutes < 5; frame++)
            {
                Application.DoEvents();
                show();
                while (clock.Elapsed.TotalSeconds < frame / rate) Thread.Sleep(1);
            }
        }
    }
}
