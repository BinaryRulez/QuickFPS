using System;
using System.Collections.Generic;

namespace QuickFPS
{
    /// <summary>Counts the images each program shows, from the times Windows gives for each of them (100 ns units).</summary>
    internal sealed class FrameCounter
    {
        private const long Second = 10000000;
        private const long Window = Second;          // the number shown is an average over one second
        private const long Silence = 2 * Second;     // after that, the program is considered to show nothing

        private readonly struct Source : IEquatable<Source>
        {
            private readonly bool _kernel;
            private readonly ulong _chain;
            public readonly int Process;
            public bool Kernel => _kernel;
            public Source(int process, bool kernel, ulong chain) { Process = process; _kernel = kernel; _chain = chain; }
            public bool Equals(Source o) => Process == o.Process && _kernel == o._kernel && _chain == o._chain;
            public override bool Equals(object o) => o is Source s && Equals(s);
            public override int GetHashCode() => (Process * 397) ^ _chain.GetHashCode() ^ (_kernel ? 1 : 0);
        }

        private readonly Dictionary<Source, Queue<long>> _frames = new Dictionary<Source, Queue<long>>();

        /// <param name="kernel">Seen by the Windows graphics kernel (any game) rather than by DirectX itself.</param>
        /// <param name="chain">The surface the image goes to: a program can have several.</param>
        public void Add(int process, bool kernel, ulong chain, long time)
        {
            var source = new Source(process, kernel, chain);
            lock (_frames)
            {
                if (!_frames.TryGetValue(source, out var times)) _frames[source] = times = new Queue<long>();
                times.Enqueue(time);
                while (times.Peek() < time - Window) times.Dequeue();
            }
        }

        /// <returns>Images per second, 0 when the program shows nothing.</returns>
        public double Read(int process, long now) => Read(process, now, out _);

        /// <param name="isDirectX">False for Vulkan and OpenGL, or when nothing is shown.</param>
        public double Read(int process, long now, out bool isDirectX)
        {
            double directX = 0, kernel = 0;
            lock (_frames)
            {
                foreach (var pair in _frames)
                {
                    if (pair.Key.Process != process) continue;
                    double rate = Rate(pair.Value, now);
                    if (pair.Key.Kernel) kernel = Math.Max(kernel, rate);
                    else directX = Math.Max(directX, rate);
                }
            }
            // The kernel sees DirectX images too, sometimes twice on laptops with two graphics chips. Its count is only
            // for Vulkan and OpenGL games, which may still show a few DirectX images (a launcher, a video).
            isDirectX = directX > 0 && kernel <= directX * 4;
            return isDirectX ? directX : kernel;
        }

        private static double Rate(Queue<long> times, long now)
        {
            if (times.Count < 2) return 0;
            long first = times.Peek(), last = first;
            foreach (long time in times) last = time;
            return now - last > Silence || last <= first ? 0 : (times.Count - 1) * (double)Second / (last - first);
        }

        /// <summary>The programs that show images.</summary>
        public HashSet<int> Processes()
        {
            lock (_frames)
            {
                var processes = new HashSet<int>();
                foreach (var source in _frames.Keys) processes.Add(source.Process);
                return processes;
            }
        }

        /// <summary>Forgets the programs that no longer show anything.</summary>
        public void Prune(long now)
        {
            lock (_frames)
            {
                var old = new List<Source>();
                foreach (var pair in _frames)
                {
                    long last = 0;
                    foreach (long time in pair.Value) last = time;
                    if (now - last > Silence) old.Add(pair.Key);
                }
                foreach (var source in old) _frames.Remove(source);
            }
        }

        public void Clear() { lock (_frames) _frames.Clear(); }
    }
}
