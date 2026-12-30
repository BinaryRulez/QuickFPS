using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickFPS
{
    internal static class Look
    {
        public static readonly Color Background = Color.FromArgb(24, 27, 36), Card = Color.FromArgb(38, 43, 56), Neutral = Color.FromArgb(60, 67, 86),
            Hover = Color.FromArgb(76, 84, 106), Muted = Color.FromArgb(170, 176, 190), Warning = Color.FromArgb(255, 190, 110), Accent = Color.FromArgb(46, 160, 67);

        public static Font NewFont(float points, float scale, bool isStrong = false) =>
            new Font(isStrong ? "Segoe UI Semibold" : "Segoe UI", points * scale * 96 / 72, GraphicsUnit.Pixel);

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>A flat button; also one of several choices, filled when it is the current one.</summary>
    internal class FlatButton : Button
    {
        private bool _isHover, _isChosen;

        public FlatButton() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

        public bool IsChosen
        {
            get => _isChosen;
            set
            {
                if (_isChosen == value) return;
                _isChosen = value;
                AccessibleDescription = value ? Texts.T("Choisi", "Selected") : "";
                Invalidate();
            }
        }

        protected bool IsHover => _isHover && Enabled;

        protected override void OnMouseEnter(EventArgs e) { _isHover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Look.Rounded(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Height / 5f))
            using (var brush = new SolidBrush(IsChosen ? Look.Accent : IsHover ? Look.Hover : Look.Neutral))
            {
                g.FillPath(brush, path);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Color.White, 2)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? Color.White : Look.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>A colour to choose: a disc, with a ring around the current one.</summary>
    internal sealed class ColorButton : FlatButton
    {
        private Color? _color;

        /// <summary>Null for "another colour", when none is chosen.</summary>
        public Color? Color
        {
            get => _color;
            set
            {
                if (_color == value) return;
                _color = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float unit = Height / 28f, side = Height - 2 * unit, left = (Width - side) / 2;
            var ring = new RectangleF(left, unit, side, side);
            var disc = RectangleF.Inflate(ring, -4 * unit, -4 * unit);
            if (IsChosen || IsHover || (Focused && ShowFocusCues))
                using (var pen = new Pen(IsChosen || Focused ? System.Drawing.Color.White : Look.Hover, 2 * unit)) g.DrawEllipse(pen, ring);
            using (var brush = new SolidBrush(System.Drawing.Color.FromArgb(Enabled ? 255 : 70, _color ?? Look.Neutral))) g.FillEllipse(brush, disc);
            if (_color != null) return;
            float x = disc.X + disc.Width / 2, y = disc.Y + disc.Height / 2, arm = 4 * unit;
            using (var pen = new Pen(Enabled ? System.Drawing.Color.White : Look.Hover, 1.6f * unit))
            {
                g.DrawLine(pen, x - arm, y, x + arm, y);
                g.DrawLine(pen, x, y - arm, x, y + arm);
            }
        }
    }

    /// <summary>A check box drawn as a switch.</summary>
    internal sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float gap = Height / 8f, knob = Height - 1 - 2 * gap;
            using (var path = Look.Rounded(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), (Height - 2) / 2f))
            using (var brush = new SolidBrush(Checked && Enabled ? Look.Accent : Look.Neutral))
            {
                g.FillPath(brush, path);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Color.White, gap / 2)) g.DrawPath(pen, path);
            }
            using (var brush = new SolidBrush(Enabled ? Color.White : Look.Muted)) g.FillEllipse(brush, Checked ? Width - 1 - gap - knob : gap, gap, knob, knob);
        }
    }

    /// <summary>A small screen: a click in one of its six parts puts the number there. It is drawn as in a game.</summary>
    internal sealed class ScreenPicker : Control
    {
        private readonly float _scale;
        private Part[] _parts = new Part[0];
        private int _size;
        private string _drawn;
        private int _hover = -1;

        public Corner Corner { get; private set; }
        public event Action<Corner> Chosen;

        public ScreenPicker(float scale)
        {
            _scale = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public void ShowSettings(Settings settings, Part[] parts)
        {
            string wanted = string.Join("|", settings.Corner, settings.Size, string.Join(",", Array.ConvertAll(parts, p => p.Text + p.Color.ToArgb())), Enabled);
            if (wanted == _drawn) return;
            _drawn = wanted;
            Corner = settings.Corner;
            _parts = parts;
            _size = Array.IndexOf(Settings.Sizes, settings.Size);
            AccessibleDescription = Lists.Corners[(int)Corner];
            Invalidate();
        }

        private Rectangle Zone(int corner) => new Rectangle(corner % 3 * Width / 3, corner / 3 * Height / 2, Width / 3, Height / 2);

        private int At(Point point) => Math.Max(0, Math.Min(2, point.X * 3 / Width)) + (point.Y * 2 / Height > 0 ? 3 : 0);

        private void Hover(int corner)
        {
            if (_hover == corner) return;
            _hover = corner;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Hover(At(e.Location)); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover(-1); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left) Chosen?.Invoke((Corner)At(e.Location));
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys key) => key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int column = (int)Corner % 3, row = (int)Corner / 3;
            if (e.KeyCode == Keys.Left) column--;
            else if (e.KeyCode == Keys.Right) column++;
            else if (e.KeyCode == Keys.Up) row--;
            else if (e.KeyCode == Keys.Down) row++;
            else { base.OnKeyDown(e); return; }
            e.Handled = true;
            if (column >= 0 && column < 3 && row >= 0 && row < 2) Chosen?.Invoke((Corner)(row * 3 + column));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var area = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var path = Look.Rounded(area, 6 * _scale))
            using (var brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(38, 70, 110), Color.FromArgb(24, 34, 52), 90f))
            using (var pen = new Pen(Focused && ShowFocusCues ? Color.White : Look.Hover, 2 * _scale))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            for (int i = 0; i < 6; i++)
            {
                if (i == (int)Corner) continue;
                var zone = Zone(i);
                float width = 26 * _scale, height = 10 * _scale;
                var spot = Overlay.Place(new Size((int)width, (int)height), ClientRectangle, (int)(10 * _scale), (Corner)i);
                using (var path = Look.Rounded(new RectangleF(spot.X, spot.Y, width, height), 3 * _scale))
                using (var brush = new SolidBrush(Color.FromArgb(i == _hover ? 150 : 45, 255, 255, 255))) g.FillPath(brush, path);
            }
            if (_parts.Length == 0) return;
            float[] heights = { 9, 12, 15, 20 }; // smaller than in a game, like the screen
            using (var picture = Overlay.Render(_parts, heights[Math.Max(0, _size)] * _scale))
                g.DrawImageUnscaled(picture, Overlay.Place(picture.Size, ClientRectangle, (int)(8 * _scale), Corner));
        }
    }
}
