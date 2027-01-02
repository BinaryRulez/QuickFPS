using System;
using System.Drawing;

namespace QuickFPS
{
    /// <summary>
    /// With OpenGL, graphics drivers (NVIDIA above all) give the whole screen to a window that covers it exactly, even
    /// "borderless": nothing can be shown in front any more. Two more lines below the edge of the screen are enough to
    /// avoid it, as the Godot engine does. DirectX games do not need it and are left alone. Nothing is changed inside the game.
    /// </summary>
    internal sealed class FullScreenWindow
    {
        private const int Extra = 2;
        private const int Attempts = 5; // some games put their window back: do not fight for ever

        private IntPtr _window;
        private int _attempts;
        private int _process, _since;
        private bool _isCounted;

        /// <summary>To be called at each reading of a game, with what is known of its images.</summary>
        public void Watch(ProgramWindow game, double rate, bool isDirectX)
        {
            if (isDirectX)
            {
                if (_window == game.Window) Restore(); // it was only slow to start
                _process = 0;
                return;
            }
            bool isCounted = rate > 0;
            if (game.Process != _process || isCounted != _isCounted)
            {
                _process = game.Process;
                _isCounted = isCounted;
                _since = Environment.TickCount;
            }
            // Without any image, it is probably still loading: longer wait.
            if (game.FullScreen && Environment.TickCount - _since >= (isCounted ? 2000 : 15000)) Enlarge(game);
        }

        private void Enlarge(ProgramWindow game)
        {
            if (game.Window != _window)
            {
                _window = game.Window;
                _attempts = 0;
            }
            if (game.Outer != game.Screen || _attempts >= Attempts) return;
            _attempts++;
            // Below, unless there is another screen there.
            bool isFree = Native.MonitorFromPoint(new Point(game.Screen.Left + game.Screen.Width / 2, game.Screen.Bottom + 1), 0) == IntPtr.Zero;
            Resize(game.Screen.Width + (isFree ? 0 : Extra), game.Screen.Height + (isFree ? Extra : 0));
        }

        /// <summary>Gives its size back to the last window changed.</summary>
        private void Restore()
        {
            if (_window == IntPtr.Zero || _attempts == 0) return;
            var screen = ProgramWindow.ScreenOf(_window);
            Native.GetWindowRect(_window, out var now); // fails when the game is closed: nothing matches
            bool isOurs = now.Left == screen.Left && now.Top == screen.Top
                && now.Right - screen.Right + (now.Bottom - screen.Bottom) == Extra && now.Right >= screen.Right && now.Bottom >= screen.Bottom;
            if (isOurs) Resize(screen.Width, screen.Height);
            _window = IntPtr.Zero;
        }

        private void Resize(int width, int height)
        {
            const uint NoMove = 2, NoOrder = 4, NoActivate = 0x10, NoOwnerOrder = 0x200, Asynchronous = 0x4000; // never waits for the game
            Native.SetWindowPos(_window, IntPtr.Zero, 0, 0, width, height, NoMove | NoOrder | NoActivate | NoOwnerOrder | Asynchronous);
        }
    }
}
