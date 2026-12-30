using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using static QuickFPS.Texts;

namespace QuickFPS
{
    /// <summary>The window opened by a left click on the icon: everything the menu of the right click can do.</summary>
    internal sealed class SettingsForm : Form
    {
        private const int Margins = 12, Column = 342, Inside = 12;

        private readonly TrayApplication _app;
        private readonly float _scale;
        private readonly List<Font> _fonts = new List<Font>();
        private readonly Font _normal, _strong;
        private readonly ToolTip _help = new ToolTip { AutoPopDelay = 15000 };
        private readonly List<Action> _refresh = new List<Action>();
        private readonly Timer _settle = new Timer { Interval = 1200 }; // a number being typed is applied once it is complete
        private NumericUpDown _limit;
        private ToggleSwitch _limitOn;
        private bool _isShowing;

        public float Scaling => _scale;

        public SettingsForm(TrayApplication app, float scale)
        {
            _app = app;
            _scale = scale;
            _normal = NewFont(9);
            _strong = NewFont(11, true);
            SuspendLayout();
            Text = "QuickFPS";
            AutoScaleMode = AutoScaleMode.None; // sizes are scaled by hand
            BackColor = Look.Background;
            ForeColor = Color.White;
            Font = _normal;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Icon = Icon.ExtractAssociatedIcon(Installer.CurrentExe);

            const int Left = Margins, Right = 2 * Margins + Column, Top = 76;
            AddHeader(Card(Left, Margins, 2 * Column + Margins, 52));
            AddLimit(Card(Left, Top, Column, 78));
            AddDisplay(Card(Left, Top + 90, Column, 306));
            AddTemperatures(Card(Right, Top, Column, 130));
            AddGame(Card(Right, Top + 142, Column, 84));
            AddProgram(Card(Right, Top + 238, Column, 158));
            ClientSize = new Size(Px(3 * Margins + 2 * Column), Px(Top + 396 + Margins));
            ResumeLayout();
            ShowSettings();
        }

        // ------------------------------------------------------------------ parts

        private void AddHeader(Panel card)
        {
            var status = AddLabel(card, "", _strong, 12, 0, 330, 52);
            var install = AddButton(card, "", 346, 11, 214, 30, _app.Updates.Install);
            install.IsChosen = true;
            var pause = AddButton(card, "", 568, 11, 116, 30, _app.TogglePause);
            _refresh.Add(() =>
            {
                SetText(status, _app.Status());
                SetText(pause, _app.IsPaused ? T("Reprendre", "Resume") : T("Mettre en pause", "Pause"));
                var version = _app.Updates.Available;
                install.Visible = version != null;
                install.Enabled = !_app.Updates.Installing;
                if (version != null) SetText(install, T("Installer la mise à jour ", "Install update ") + version);
            });
        }

        private void AddLimit(Panel card)
        {
            string title = T("Limite de FPS", "FPS limit");
            _limitOn = AddSwitch(card, title, 12, _strong, AskLimit, 180);
            _limit = new NumericUpDown
            {
                AccessibleName = T("Nombre de FPS", "Number of FPS"), Minimum = FpsLimiter.Lowest, Maximum = FpsLimiter.Highest, Value = 60, Font = _strong,
                TextAlign = HorizontalAlignment.Center, BackColor = Look.Background, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Bounds = Area(252, 10, 78, 28),
            };
            card.Controls.Add(_limit);
            var note = AddLabel(card, "", _normal, 12, 46, 318, 24);
            _help.SetToolTip(note, T("Pour tous les jeux, même en cours de partie. C'est RTSS, le limiteur de MSI Afterburner, qui l'applique : il doit rester ouvert.",
                "For every game, even while playing. It is applied by RTSS, the limiter of MSI Afterburner, which must stay open."));
            // A click selects the number: the next digits replace it.
            _limit.Enter += (s, e) => BeginInvoke((Action)(() => _limit.Select(0, _limit.Text.Length)));
            _limit.TextChanged += (s, e) =>
            {
                if (_isShowing) return;
                _settle.Stop();
                _settle.Start();
            };
            _limit.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true; // no sound
                AskLimit();
            };
            _settle.Tick += (s, e) => AskLimit();
            _refresh.Add(() =>
            {
                var limit = _app.Limit;
                SetText(note, Lists.Describe(limit, out bool isWarning));
                note.ForeColor = isWarning ? Look.Warning : Look.Muted;
                if (_settle.Enabled) return; // a number is being typed
                _limitOn.Checked = limit.On;
                if (_limit.Value != limit.Fps) _limit.Value = limit.Fps;
            });
        }

        private void AskLimit()
        {
            _isShowing = true;
            int fps = (int)_limit.Value; // also reads what is typed
            _isShowing = false;
            _settle.Stop();
            _app.SetLimit(_limitOn.Checked, fps);
        }

        /// <summary>Ready to type another limit.</summary>
        public void FocusLimit() => _limit.Focus();

        private void AddDisplay(Panel card)
        {
            var settings = _app.Settings;
            AddLabel(card, T("Affichage", "Display"), _strong, 12, 8, 318, 24);
            AddLabel(card, T("Taille", "Size"), _normal, 12, 34, 318, 20).ForeColor = Look.Muted;
            AddChoices(card, 56, Lists.Sizes, i => _app.Change(() => settings.Size = Settings.Sizes[i]), () => Array.IndexOf(Settings.Sizes, settings.Size));

            AddLabel(card, T("Emplacement : clique où tu le veux", "Position: click where you want it"), _normal, 12, 92, 318, 20).ForeColor = Look.Muted;
            var screen = new ScreenPicker(_scale) { AccessibleName = T("Emplacement", "Position"), Bounds = Area(12, 114, 318, 122) };
            screen.Chosen += corner => _app.Change(() => settings.Corner = corner);
            card.Controls.Add(screen);
            _refresh.Add(() => screen.ShowSettings(settings, _app.SampleParts()));

            AddColors(card, T("Couleur des FPS", "FPS colour"), 254, 118, () => settings.Color, c => settings.Color = c, () => true);
        }

        private void AddTemperatures(Panel card)
        {
            var settings = _app.Settings;
            ToggleSwitch on = null;
            on = AddSwitch(card, T("Températures CPU et GPU", "CPU and GPU temperatures"), 12, _strong,
                () => _app.Change(() => settings.ShowTemperatures = on.Checked));
            _refresh.Add(() => on.Checked = settings.ShowTemperatures);
            AddColors(card, T("Couleur CPU", "CPU colour"), 50, 118, () => settings.CpuColor, c => settings.CpuColor = c, () => settings.ShowTemperatures);
            AddColors(card, T("Couleur GPU", "GPU colour"), 88, 118, () => settings.GpuColor, c => settings.GpuColor = c, () => settings.ShowTemperatures);
        }

        private void AddGame(Panel card)
        {
            var shown = AddSwitch(card, "", 12, _normal, () => _app.ToggleProgram());
            var forced = AddSwitch(card, T("Passer devant son plein écran", "Stay in front of its full screen"), 48, _normal, () => _app.ToggleForced());
            var shownText = (Label)shown.Tag;
            _help.SetToolTip((Label)forced.Tag, T("Pour les jeux OpenGL et Vulkan qui cachent le nombre : leur fenêtre est agrandie de 2 pixels, hors de l'écran.",
                "For OpenGL and Vulkan games that hide the number: their window is made 2 pixels larger, off the screen."));
            _refresh.Add(() =>
            {
                string program = _app.LastProgram;
                SetText(shownText, program == null ? T("Aucun jeu lancé pour l'instant", "No game started yet") : T("Afficher dans ", "Show in ") + program);
                shown.Enabled = program != null;
                shown.Checked = program != null && _app.IsLastProgramShown;
                forced.Enabled = program != null && _app.CanForce;
                forced.Checked = program != null && _app.CanForce && _app.IsForced;
                shownText.ForeColor = shown.Enabled ? Color.White : Look.Muted;
                ((Label)forced.Tag).ForeColor = forced.Enabled ? Color.White : Look.Muted;
            });
        }

        private void AddProgram(Panel card)
        {
            var settings = _app.Settings;
            var languages = Lists.Languages;
            AddChoices(card, 12, languages.Select(l => l.Name).ToArray(), i => _app.SetLanguage(languages[i].Code), () => Array.FindIndex(languages, l => l.Code == settings.Language));
            ToggleSwitch daily = null;
            daily = AddSwitch(card, T("Chercher une mise à jour chaque jour", "Check for updates every day"), 50, _normal, () => _app.SetAutoUpdate(daily.Checked));
            _refresh.Add(() => daily.Checked = settings.AutoUpdate);
            AddButton(card, T("Rechercher maintenant", "Check for updates"), 12, 84, 155, 28, async () => await _app.Updates.Search(true));
            AddButton(card, T("Copier un diagnostic", "Copy a diagnosis"), 175, 84, 155, 28, _app.CopyDiagnostic);
            AddButton(card, "QuickFPS " + Updater.Current + T(" sur GitHub", " on GitHub"), 12, 118, 210, 28, _app.OpenSite);
            AddButton(card, T("Quitter", "Quit"), 230, 118, 100, 28, _app.Exit);
        }

        // ------------------------------------------------------------------ pieces

        private int Px(float value) => (int)Math.Round(value * _scale);

        private Rectangle Area(int x, int y, int width, int height) => new Rectangle(Px(x), Px(y), Px(width), Px(height));

        private Font NewFont(float points, bool isStrong = false)
        {
            var font = Look.NewFont(points, _scale, isStrong);
            _fonts.Add(font);
            return font;
        }

        private Panel Card(int x, int y, int width, int height)
        {
            var card = new Panel { BackColor = Look.Card, Bounds = Area(x, y, width, height) };
            Controls.Add(card);
            return card;
        }

        private Label AddLabel(Panel card, string text, Font font, int x, int y, int width, int height)
        {
            var label = new Label { Text = text, Font = font, Bounds = Area(x, y, width, height), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true };
            card.Controls.Add(label);
            return label;
        }

        private FlatButton AddButton(Panel card, string text, int x, int y, int width, int height, Action action)
        {
            var button = new FlatButton { Text = text, Font = _normal, Bounds = Area(x, y, width, height), Cursor = Cursors.Hand };
            button.Click += (s, e) => Do(action);
            card.Controls.Add(button);
            return button;
        }

        /// <summary>A switch and its text, kept in its Tag: a click on the text works too.</summary>
        private ToggleSwitch AddSwitch(Panel card, string text, int y, Font font, Action changed, int width = 262)
        {
            var toggle = new ToggleSwitch { AccessibleName = text, Bounds = Area(12, y, 46, 24), Cursor = Cursors.Hand };
            card.Controls.Add(toggle);
            var label = AddLabel(card, text, font, 68, y - 2, width, 28);
            label.Click += (s, e) => { if (toggle.Enabled) toggle.Checked = !toggle.Checked; };
            toggle.Tag = label;
            toggle.CheckedChanged += (s, e) => { if (!_isShowing) Do(changed); };
            label.TextChanged += (s, e) => toggle.AccessibleName = label.Text;
            return toggle;
        }

        private void AddChoices(Panel card, int y, string[] names, Action<int> choose, Func<int> current)
        {
            const int Gap = 6;
            int width = (318 - Gap * (names.Length - 1)) / names.Length;
            var buttons = names.Select((name, i) => AddButton(card, name, 12 + i * (width + Gap), y, width, 28, () => choose(i))).ToArray();
            _refresh.Add(() => { for (int i = 0; i < buttons.Length; i++) buttons[i].IsChosen = i == current(); });
        }

        private void AddColors(Panel card, string title, int y, int left, Func<Color> current, Action<Color> set, Func<bool> isEnabled)
        {
            var label = AddLabel(card, title, _normal, 12, y, left - 12, 28);
            label.ForeColor = Look.Muted;
            var buttons = new List<ColorButton>();
            foreach (var (name, color) in Lists.Colors.Select(c => (c.Name, (Color?)c.Color)).Concat(new[] { (T("Autre…", "Other…"), (Color?)null) }))
            {
                var button = new ColorButton { Color = color, AccessibleName = title + " : " + name, Bounds = Area(left + buttons.Count * 30, y, 30, 28), Cursor = Cursors.Hand };
                button.Click += (s, e) => Do(() =>
                {
                    if (color.HasValue) _app.Change(() => set(color.Value));
                    else _app.ChooseColor(this, current(), set);
                });
                _help.SetToolTip(button, name);
                buttons.Add(button);
                card.Controls.Add(button);
            }
            _refresh.Add(() =>
            {
                bool isCustom = Lists.IsCustom(current());
                var other = buttons[buttons.Count - 1];
                other.Color = isCustom ? current() : (Color?)null;
                foreach (var button in buttons)
                {
                    button.Enabled = isEnabled();
                    button.IsChosen = isEnabled() && (button == other ? isCustom : button.Color.Value.ToArgb() == current().ToArgb());
                }
            });
        }

        private static void SetText(Control control, string text)
        {
            if (control.Text != text) control.Text = text;
        }

        private void Do(Action action)
        {
            action();
            if (!IsDisposed) ShowSettings(); // it may have closed the window
        }

        /// <summary>To be called after any change, wherever it comes from.</summary>
        public void ShowSettings()
        {
            _isShowing = true;
            foreach (var refresh in _refresh) refresh();
            _isShowing = false;
        }

        // ------------------------------------------------------------------ window

        /// <summary>Shows the window above the notification area, or where it was.</summary>
        public void BringUp(Point? place = null)
        {
            if (!Visible)
            {
                var area = Screen.PrimaryScreen.WorkingArea;
                if (Width > area.Width || Height > area.Height) // a small screen: scroll bars instead of a part out of reach
                {
                    AutoScroll = true;
                    AutoScrollMinSize = ClientSize;
                    Size = new Size(Math.Min(area.Width, Width + SystemInformation.VerticalScrollBarWidth), Math.Min(area.Height, Height));
                }
                Location = place ?? new Point(Math.Max(area.Left, area.Right - Width - Px(12)), Math.Max(area.Top, area.Bottom - Height - Px(12)));
                Show();
            }
            WindowState = FormWindowState.Normal;
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            const int UseImmersiveDarkMode = 20;
            int on = 1;
            Native.DwmSetWindowAttribute(Handle, UseImmersiveDarkMode, ref on, sizeof(int)); // only the colour of the title bar
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys != Keys.Escape) return base.ProcessCmdKey(ref message, keys);
            Close();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_settle.Enabled) AskLimit(); // typed just before
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _settle.Dispose();
                _help.Dispose();
                Icon?.Dispose();
            }
            base.Dispose(disposing);
            if (disposing) foreach (var font in _fonts) font.Dispose();
        }
    }
}
