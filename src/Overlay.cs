using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickFPS
{
    /// <summary>
    /// The number on top of the game: an ordinary transparent Windows window that never takes the focus and lets
    /// clicks through. Its title is the number, which is what the automatic tests read.
    /// </summary>
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        public const string TitlePrefix = "QuickFPS overlay ";

        private bool _visible;
        private string _drawn;

        public Overlay()
        {
            const int TopMost = 0x8, Transparent = 0x20, ToolWindow = 0x80, Layered = 0x80000, NoActivate = 0x8000000;
            CreateHandle(new CreateParams
            {
                Caption = TitlePrefix,
                Style = unchecked((int)0x80000000), // popup
                ExStyle = TopMost | Transparent | ToolWindow | Layered | NoActivate,
            });
        }

        public void Show(string text, Rectangle area, float scale, Settings settings)
        {
            // Redrawn only when something has changed.
            string wanted = string.Join("|", text, area, scale, settings.Size, settings.Color.ToArgb(), settings.Corner);
            if (wanted != _drawn)
            {
                using (var picture = Render(text, settings.Size * scale, settings.Color))
                {
                    Draw(picture, Place(picture.Size, area, (int)Math.Round(6 * scale), settings.Corner));
                }
                Native.SetWindowText(Handle, TitlePrefix + text);
                _drawn = wanted;
            }
            // Every time: a game that has just gone full screen puts itself on top.
            const uint NoSize = 1, NoMove = 2, NoActivate = 0x10, ShowWindow = 0x40;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, NoSize | NoMove | NoActivate | ShowWindow);
            _visible = true;
        }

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

        /// <summary>The number with a thin dark outline, readable on snow as well as at night.</summary>
        internal static Bitmap Render(string text, float height, Color color)
        {
            using (var family = new FontFamily("Segoe UI"))
            using (var path = new GraphicsPath())
            {
                path.AddString(text, family, (int)FontStyle.Bold, height * 1.4f, PointF.Empty, StringFormat.GenericTypographic); // digits are 0.7 em high
                float outline = Math.Max(2f, height / 6f);
                var bounds = path.GetBounds();
                using (var move = new Matrix())
                {
                    move.Translate(outline / 2 + 1 - bounds.X, outline / 2 + 1 - bounds.Y);
                    path.Transform(move);
                }
                var picture = new Bitmap((int)Math.Ceiling(bounds.Width + outline) + 2, (int)Math.Ceiling(bounds.Height + outline) + 2, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(picture))
                using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), outline) { LineJoin = LineJoin.Round })
                using (var brush = new SolidBrush(color))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawPath(pen, path);
                    g.FillPath(brush, path);
                }
                return picture;
            }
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
