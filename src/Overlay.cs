using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace QuickFPS
{
    /// <summary>One of the numbers shown.</summary>
    internal readonly struct Part
    {
        public readonly string Text;
        public readonly Color Color;
        public Part(string text, Color color) { Text = text; Color = color; }
    }

    /// <summary>
    /// The numbers on top of the game: an ordinary transparent Windows window that never takes the focus and lets
    /// clicks through. Its title is the numbers, which is what the automatic tests read.
    /// </summary>
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        public const string TitlePrefix = "QuickFPS overlay ";

        private bool _visible;
        private string _drawn;

        public Overlay()
        {
            const int OnTop = 0x8, Transparent = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoActivate = 0x8000000;
            CreateHandle(new CreateParams
            {
                Caption = TitlePrefix,
                Style = unchecked((int)0x80000000), // popup
                ExStyle = OnTop | Transparent | ToolWindow | Layered | NoActivate,
            });
        }

        /// <param name="behind">The game when another program is in front: the number then stays just above the game, under
        /// the windows that cover it. Zero to be in front of everything.</param>
        public void Show(Part[] parts, Rectangle area, float scale, Settings settings, IntPtr behind = default)
        {
            string text = string.Join(" ", parts.Select(p => p.Text));
            // Redrawn only when something has changed.
            string wanted = string.Join("|", text, area, scale, settings.Size, string.Join(",", parts.Select(p => p.Color.ToArgb())), settings.Corner);
            if (wanted != _drawn)
            {
                using (var picture = Render(parts, settings.Size * scale))
                {
                    Draw(picture, Place(picture.Size, area, (int)Math.Round(6 * scale), settings.Corner));
                }
                Native.SetWindowText(Handle, TitlePrefix + text);
                _drawn = wanted;
            }
            // Every time: a game that has just gone full screen puts itself on top.
            if (behind == IntPtr.Zero) MoveAfter(TopMost);
            else PutJustAbove(behind);
            _visible = true;
        }

        private static readonly IntPtr TopMost = new IntPtr(-1), NotTopMost = new IntPtr(-2);

        private void MoveAfter(IntPtr window)
        {
            const uint NoSize = 1, NoMove = 2, NoActivate = 0x10, ShowWindow = 0x40;
            Native.SetWindowPos(Handle, window, 0, 0, 0, 0, NoSize | NoMove | NoActivate | ShowWindow);
        }

        private void PutJustAbove(IntPtr game)
        {
            const int Previous = 3;
            if (IsTopMost(game)) { MoveAfter(TopMost); return; }

            // The first visible window above the game.
            IntPtr above = Native.GetWindow(game, Previous);
            while (above != IntPtr.Zero && above != Handle && !Native.IsWindowVisible(above)) above = Native.GetWindow(above, Previous);
            if (above == Handle && _visible && !IsTopMost(Handle)) return; // already there

            if (IsTopMost(Handle) || above == Handle) MoveAfter(NotTopMost);
            // Found again: the number itself has just moved.
            above = Native.GetWindow(game, Previous);
            if (above == Handle) return;
            if (above != IntPtr.Zero && !IsTopMost(above)) MoveAfter(above);
            else
            {
                // Nothing but "always on top" windows above the game: to the top of the ordinary ones. Windows only allows
                // it to a program in the background by way of "always on top".
                MoveAfter(TopMost);
                MoveAfter(NotTopMost);
            }
        }

        private static bool IsTopMost(IntPtr window) => (Native.GetWindowLong(window, -20) & 0x8) != 0;

        public void Hide()
        {
            if (!_visible) return;
            Native.ShowWindow(Handle, 0);
            Native.SetWindowText(Handle, TitlePrefix);
            _visible = false;
            _drawn = null;
        }

        internal static Point Place(Size size, Rectangle area, int margin, Corner corner)
        {
            bool left = corner == Corner.TopLeft || corner == Corner.BottomLeft;
            bool right = corner == Corner.TopRight || corner == Corner.BottomRight;
            bool top = corner == Corner.TopLeft || corner == Corner.TopCenter || corner == Corner.TopRight;
            return new Point(
                left ? area.Left + margin : right ? area.Right - margin - size.Width : area.Left + (area.Width - size.Width) / 2,
                top ? area.Top + margin : area.Bottom - margin - size.Height);
        }

        /// <summary>The numbers with a thin dark outline, readable on snow as well as at night.</summary>
        internal static Bitmap Render(Part[] parts, float height)
        {
            float outline = Math.Max(2f, height / 6f), gap = height * 0.8f;
            var paths = parts.Select(p => new GraphicsPath()).ToArray();
            try
            {
                float right = outline / 2 + 1;
                using (var family = new FontFamily("Segoe UI"))
                    for (int i = 0; i < parts.Length; i++)
                    {
                        paths[i].AddString(parts[i].Text, family, (int)FontStyle.Bold, height * 1.4f, PointF.Empty, StringFormat.GenericTypographic); // digits are 0.7 em high
                        var bounds = paths[i].GetBounds();
                        using (var move = new Matrix())
                        {
                            move.Translate(right + (i == 0 ? 0 : gap) - bounds.X, 0);
                            paths[i].Transform(move);
                        }
                        right += (i == 0 ? 0 : gap) + bounds.Width;
                    }
                // All on the same line: moved up together.
                float top = paths.Min(p => p.GetBounds().Top);
                using (var move = new Matrix())
                {
                    move.Translate(0, outline / 2 + 1 - top);
                    foreach (var path in paths) path.Transform(move);
                }
                float bottom = paths.Max(p => p.GetBounds().Bottom);

                var picture = new Bitmap((int)Math.Ceiling(right + outline / 2) + 1, (int)Math.Ceiling(bottom + outline / 2) + 1, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(picture))
                using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), outline) { LineJoin = LineJoin.Round })
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        g.DrawPath(pen, paths[i]);
                        using (var brush = new SolidBrush(parts[i].Color)) g.FillPath(brush, paths[i]);
                    }
                }
                return picture;
            }
            finally { foreach (var path in paths) path.Dispose(); }
        }

        private void Draw(Bitmap picture, Point position)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), memory = Native.CreateCompatibleDC(screen);
            IntPtr bitmap = picture.GetHbitmap(Color.FromArgb(0)), previous = Native.SelectObject(memory, bitmap);
            try
            {
                var size = picture.Size;
                var origin = Point.Empty;
                var blend = new Native.BlendFunction { SourceConstantAlpha = 230, AlphaFormat = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref origin, 0, ref blend, 2);
            }
            finally
            {
                Native.SelectObject(memory, previous);
                Native.DeleteObject(bitmap);
                Native.DeleteDC(memory);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        public void Dispose() => DestroyHandle();
    }
}
