using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickFPS
{
    /// <summary>
    /// Processor and graphics card temperatures. Lenovo gaming laptops: the manufacturer's sensors, through WMI, as
    /// Lenovo Vantage does. Other PCs: NVIDIA cards only, as Windows has no reliable processor temperature.
    /// Read from its own thread, so that a slow answer never delays the frame rate.
    /// </summary>
    internal sealed class Temperatures : IDisposable
    {
        private const int PeriodMs = 2000;

        private sealed class Reading
        {
            public readonly int? Cpu, Gpu;
            public readonly int Time = Environment.TickCount;
            public Reading(int? cpu, int? gpu) { Cpu = cpu; Gpu = gpu; }
        }

        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private volatile Reading _last;
        private volatile bool _stop;

        /// <summary>Degrees Celsius; null when unknown.</summary>
        public int? Cpu => Fresh?.Cpu;
        public int? Gpu => Fresh?.Gpu;

        private Reading Fresh
        {
            get { var last = _last; return last != null && Environment.TickCount - last.Time < 4 * PeriodMs ? last : null; }
        }

        public Temperatures() => new Thread(Run) { IsBackground = true, Name = "Temperatures" }.Start();

        /// <summary>To be called as long as the temperatures are on screen: nothing is read otherwise.</summary>
        public void Need()
        {
            var last = _last;
            if (last == null || Environment.TickCount - last.Time >= PeriodMs) _wake.Set();
        }

        private void Run()
        {
            Lenovo lenovo = null;
            Nvidia nvidia = null;
            bool isReady = false;
            while (true)
            {
                _wake.WaitOne();
                if (_stop) break;
                if (!isReady)
                {
                    lenovo = Lenovo.Open();
                    nvidia = Nvidia.Open();
                    isReady = true;
                }
                _last = new Reading(lenovo?.Cpu(), lenovo?.Gpu() ?? nvidia?.Gpu());
                _wake.Reset(); // asked for again while it was being read
            }
            lenovo?.Dispose();
            nvidia?.Dispose();
        }

        public void Dispose()
        {
            _stop = true;
            _wake.Set();
        }

        private static int? Plausible(long degrees) => degrees > 0 && degrees < 130 ? (int)degrees : (int?)null;

        /// <summary>Legion, LOQ, IdeaPad Gaming. Needs administrator rights.</summary>
        private sealed class Lenovo : IDisposable
        {
            // Checked on a Legion Pro 5 16ARX8, where GetCPUTemp and GetGPUTemp always answer 0. Older models only have those two.
            private const uint CpuTemperature = 0x05040000, GpuTemperature = 0x05050000;
            private readonly ManagementObject _gameZone, _other;

            private Lenovo(ManagementObject gameZone, ManagementObject other) { _gameZone = gameZone; _other = other; }

            public static Lenovo Open()
            {
                var gameZone = Find("LENOVO_GAMEZONE_DATA");
                return gameZone == null ? null : new Lenovo(gameZone, Find("LENOVO_OTHER_METHOD"));
            }

            public int? Cpu() => Feature(CpuTemperature) ?? Old("GetCPUTemp");
            public int? Gpu() => Feature(GpuTemperature) ?? Old("GetGPUTemp");

            private static ManagementObject Find(string name)
            {
                try
                {
                    using (var type = new ManagementClass(@"root\WMI", name, null))
                    using (var instances = type.GetInstances())
                        return instances.Cast<ManagementObject>().FirstOrDefault();
                }
                catch (Exception ex) when (IsWmiError(ex)) { return null; } // not a Lenovo gaming laptop
            }

            private int? Feature(uint id)
            {
                if (_other == null) return null;
                try
                {
                    using (var input = _other.GetMethodParameters("GetFeatureValue"))
                    {
                        input["IDs"] = id;
                        using (var answer = _other.InvokeMethod("GetFeatureValue", input, null)) return Plausible(Convert.ToInt64(answer["Value"]));
                    }
                }
                catch (Exception ex) when (IsWmiError(ex)) { return null; } // not supported by this model
            }

            private int? Old(string method)
            {
                try
                {
                    using (var answer = _gameZone.InvokeMethod(method, null, null)) return Plausible(Convert.ToInt64(answer["Data"]));
                }
                catch (Exception ex) when (IsWmiError(ex)) { return null; }
            }

            private static bool IsWmiError(Exception ex) =>
                ex is ManagementException || ex is UnauthorizedAccessException || ex is COMException;

            public void Dispose()
            {
                _gameZone.Dispose();
                _other?.Dispose();
            }
        }

        /// <summary>First NVIDIA card, through the library that comes with its driver.</summary>
        private sealed class Nvidia : IDisposable
        {
            private readonly IntPtr _device;

            private Nvidia(IntPtr device) => _device = device;

            public static Nvidia Open()
            {
                try
                {
                    if (nvmlInit_v2() != 0) return null;
                    if (nvmlDeviceGetHandleByIndex_v2(0, out IntPtr device) == 0) return new Nvidia(device);
                    nvmlShutdown();
                }
                catch (DllNotFoundException) { } // no NVIDIA driver
                catch (EntryPointNotFoundException) { }
                return null;
            }

            public int? Gpu() => nvmlDeviceGetTemperature(_device, 0, out uint degrees) == 0 ? Plausible(degrees) : null;

            public void Dispose() => nvmlShutdown();

            [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            private static extern int nvmlInit_v2();

            [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            private static extern int nvmlShutdown();

            [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

            [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint celsius);
        }
    }
}
