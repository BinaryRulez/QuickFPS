using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickFPS
{
    /// <summary>
    /// Listens to the messages Windows itself emits each time a program shows an image (Event Tracing for Windows, as
    /// PresentMon does). Nothing is loaded into the game and its memory is never read. Needs administrator rights.
    /// </summary>
    internal sealed unsafe class EtwSession : IDisposable
    {
        private const string Name = "QuickFPS";

        private static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        private static readonly Guid Direct3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        private static readonly Guid GraphicsKernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        private const ushort DxgiPresent = 42, DxgiPresentOverlay = 55, Direct3D9Present = 1, KernelPresent = 184;

        private readonly FrameCounter _counter;
        private readonly EventCallback _callback; // kept here: Windows holds a pointer to it
        private readonly Thread _thread;
        private readonly ulong _trace;
        private ulong _session;

        /// <summary>False when another program has stopped the session.</summary>
        public bool IsRunning => _thread.IsAlive;

        public EtwSession(FrameCounter counter)
        {
            _counter = counter;
            _callback = OnEvent;
            StopLeftover();
            using (var properties = new Properties())
            {
                Check(StartTrace(out _session, Name, properties.Pointer));
            }
            try
            {
                Enable(Dxgi, 0x2, DxgiPresent, DxgiPresentOverlay);
                Enable(Direct3D9, 0x2, Direct3D9Present);
                // Without the "Performance" keyword, which slows games down on some versions of Windows.
                Enable(GraphicsKernel, 0x1, KernelPresent);

                // EVENT_TRACE_LOGFILEW, 64 bits
                byte* file = stackalloc byte[448];
                for (int i = 0; i < 448; i++) file[i] = 0;
                fixed (char* name = Name)
                {
                    *(char**)(file + 8) = name;
                    *(uint*)(file + 28) = 0x10000100; // real time, event records
                    *(IntPtr*)(file + 424) = Marshal.GetFunctionPointerForDelegate(_callback);
                    _trace = OpenTrace(file);
                }
                if (_trace == ulong.MaxValue) throw new Win32Exception();
            }
            catch
            {
                Control(Stop);
                throw;
            }
            _thread = new Thread(() => { ulong trace = _trace; ProcessTrace(&trace, 1, null, null); GC.KeepAlive(_callback); })
            { IsBackground = true, Name = "ETW", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        /// <summary>Asks Windows to deliver the pending messages now rather than when a buffer is full.</summary>
        public void Flush() => Control(FlushBuffers);

        public void Dispose()
        {
            Control(Stop);
            CloseTrace(_trace);
            _thread.Join(3000);
        }

        /// <summary>A session outlives a program that was killed.</summary>
        private static void StopLeftover()
        {
            using (var properties = new Properties()) ControlTrace(0, Name, properties.Pointer, Stop);
        }

        private void Control(uint code)
        {
            using (var properties = new Properties()) ControlTrace(_session, null, properties.Pointer, code);
        }

        private void Enable(Guid provider, ulong keyword, params ushort[] events)
        {
            // EVENT_FILTER_EVENT_ID: only these events are emitted, so the cost for the game is negligible.
            byte* ids = stackalloc byte[4 + 2 * events.Length];
            ids[0] = 1;
            ids[1] = 0;
            *(ushort*)(ids + 2) = (ushort)events.Length;
            for (int i = 0; i < events.Length; i++) ((ushort*)(ids + 4))[i] = events[i];
            var filter = new FilterDescriptor { Data = (ulong)ids, Size = (uint)(4 + 2 * events.Length), Type = 0x80000200 };
            var parameters = new EnableParameters { Version = 2, Filters = &filter, FilterCount = 1 };
            Check(EnableTraceEx2(_session, &provider, 1, 0, keyword, 0, 0, &parameters));
        }

        private void OnEvent(byte* record)
        {
            // EVENT_RECORD, 64 bits
            ushort flags = *(ushort*)(record + 4);
            int process = *(int*)(record + 12);
            long time = *(long*)(record + 16);
            Guid provider = *(Guid*)(record + 24);
            ushort id = *(ushort*)(record + 40);
            int length = *(ushort*)(record + 86);
            byte* data = *(byte**)(record + 96);

            if (provider == GraphicsKernel)
            {
                if (id == KernelPresent) _counter.Add(process, true, 0, time);
                return;
            }
            bool isDxgi = provider == Dxgi && (id == DxgiPresent || id == DxgiPresentOverlay);
            if (!isDxgi && !(provider == Direct3D9 && id == Direct3D9Present)) return;

            // Both start with the address of the swap chain (4 bytes in a 32-bit game), then the flags.
            int pointer = (flags & 0x20) != 0 ? 4 : 8;
            if (length < pointer + 4) return;
            ulong chain = pointer == 4 ? *(uint*)data : *(ulong*)data;
            const uint PresentTest = 1; // the game only asks whether it is visible: no image
            if (isDxgi && (*(uint*)(data + pointer) & PresentTest) != 0) return;
            _counter.Add(process, false, chain, time);
        }

        private static void Check(int error) { if (error != 0) throw new Win32Exception(error); }

        /// <summary>EVENT_TRACE_PROPERTIES followed by room for the name.</summary>
        private sealed class Properties : IDisposable
        {
            private const int Structure = 120, Size = Structure + 2 * 260 * 2;
            public readonly byte* Pointer = (byte*)Marshal.AllocHGlobal(Size);

            public Properties()
            {
                for (int i = 0; i < Size; i++) Pointer[i] = 0;
                *(uint*)Pointer = Size;
                *(uint*)(Pointer + 40) = 1;               // precise clock
                *(uint*)(Pointer + 44) = 0x20000;         // WNODE_FLAG_TRACED_GUID
                *(uint*)(Pointer + 48) = 64;              // buffers of 64 KB
                *(uint*)(Pointer + 64) = 0x100;           // real time, nothing on disk
                *(uint*)(Pointer + 68) = 1;               // delivered every second at worst
                *(uint*)(Pointer + 112) = Structure + 2 * 260;
                *(uint*)(Pointer + 116) = Structure;
            }

            public void Dispose() => Marshal.FreeHGlobal((IntPtr)Pointer);
        }

        private const uint Stop = 1, FlushBuffers = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct FilterDescriptor { public ulong Data; public uint Size, Type; }

        [StructLayout(LayoutKind.Sequential)]
        private struct EnableParameters { public uint Version, Property, ControlFlags; public Guid Source; public FilterDescriptor* Filters; public uint FilterCount; }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void EventCallback(byte* record);

        [DllImport("advapi32.dll", EntryPoint = "StartTraceW", CharSet = CharSet.Unicode)]
        private static extern int StartTrace(out ulong session, string name, byte* properties);

        [DllImport("advapi32.dll", EntryPoint = "ControlTraceW", CharSet = CharSet.Unicode)]
        private static extern int ControlTrace(ulong session, string name, byte* properties, uint code);

        [DllImport("advapi32.dll")]
        private static extern int EnableTraceEx2(ulong session, Guid* provider, uint code, byte level, ulong any, ulong all, uint timeout, EnableParameters* parameters);

        [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
        private static extern ulong OpenTrace(byte* file);

        [DllImport("advapi32.dll")]
        private static extern int ProcessTrace(ulong* traces, uint count, long* start, long* end);

        [DllImport("advapi32.dll")]
        private static extern int CloseTrace(ulong trace);
    }
}
