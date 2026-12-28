using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static QuickFPS.Texts;

namespace QuickFPS
{
    internal sealed class TrayApplication : ApplicationContext
    {
        private const int PeriodMs = 500;

        private readonly Settings _settings = Settings.Load();
        private readonly FrameCounter _counter = new FrameCounter();
        private readonly Overlay _overlay = new Overlay();
        private readonly Temperatures _temperatures = new Temperatures();
        private readonly FullScreenWindow _fullScreen = new FullScreenWindow();
        private readonly Diagnostic _diagnostic = new Diagnostic();
        private readonly MessageWindow _messages = new MessageWindow();
        private readonly Icon _active = LoadIcon("active.ico"), _paused = LoadIcon("paused.ico");
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly Timer _timer = new Timer { Interval = PeriodMs };

        private EtwSession _session;
        private string _error;              // why the session could not start
        private int _retryAt;
        private bool _isPaused;
        private Foreground _game;           // the one the number is shown on, null if none
        private int _gameProcess;           // last program recognised as a game
        private double _rate;
        private string _lastProgram;        // last one seen that shows images, for the "show in" menu
        private bool _lastProgramShown;
        private bool _canForce;             // whether that program may be hiding the number
        private int _previewUntil;
        private bool _isPreviewing;
        private Version _newVersion;
        private int _nextUpdateCheck = Environment.TickCount + 60000;
        private bool _balloonIsUpdate;

        public TrayApplication()
        {
            Use(_settings.Language);
            Updater.CleanUp();
            _tray.ContextMenuStrip = _menu;
            _menu.Items.Add("…"); // an empty menu never opens
            _menu.Opening += (s, e) => { FillMenu(); e.Cancel = false; };
            _tray.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) OpenMenu(); };
            _tray.BalloonTipClicked += (s, e) => { if (_balloonIsUpdate && _newVersion != null) InstallUpdate(); };
            ShowState();
            _tray.Visible = true;

            _messages.ShowRequested += () => Notify(
                T("QuickFPS est actif", "QuickFPS is running"),
                T("Le nombre d'images par seconde s'affiche tout seul dans tes jeux. Clic droit sur l'icône pour les réglages.",
                  "The frame rate appears by itself in your games. Right-click the icon for settings."));
            _messages.QuitRequested += Exit;
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            Tick();
        }

        // ------------------------------------------------------------------ measuring

        private void Tick()
        {
            int clock = Environment.TickCount;
            if (_settings.AutoUpdate && clock - _nextUpdateCheck > 0) CheckForUpdate(false);

            if (!_isPaused && (_session == null || !_session.IsRunning) && clock - _retryAt >= 0) StartSession();
            _game = null;
            if (!_isPaused && _session != null)
            {
                long now = DateTime.UtcNow.ToFileTimeUtc();
                _counter.Prune(now);
                Look(now);
                _session.Flush(); // for the next reading
            }

            if (_isPreviewing && clock - _previewUntil >= 0) _isPreviewing = false;
            if (_game != null) _overlay.Show(Parts(_rate, false), _game.Client, _game.Scale, _settings);
            else if (_isPreviewing) ShowPreview();
            else _overlay.Hide();
            ShowState();
        }

        /// <param name="isPreview">With made-up temperatures when the real ones are not known (yet).</param>
        private Part[] Parts(double rate, bool isPreview)
        {
            var parts = new List<Part> { new Part(Math.Round(rate).ToString(CultureInfo.InvariantCulture), _settings.Color) };
            if (_settings.ShowTemperatures)
            {
                _temperatures.Need();
                int? cpu = _temperatures.Cpu ?? (isPreview ? 75 : (int?)null), gpu = _temperatures.Gpu ?? (isPreview ? 60 : (int?)null);
                if (cpu.HasValue) parts.Add(new Part(cpu + "°", _settings.CpuColor));
                if (gpu.HasValue) parts.Add(new Part(gpu + "°", _settings.GpuColor));
            }
            return parts.ToArray();
        }

        private void Look(long now)
        {
            var front = Foreground.Read();
            if (front == null) return;
            double rate = _counter.Read(front.Process, now, out bool isDirectX);
            bool isKnown = WindowsGames.Contains(front.Path);
            bool? choice = _settings.Choices.TryGetValue(front.Name, out bool shown) ? shown : (bool?)null;
            bool isGame = GameRules.IsGame(front.Path, front.FullScreen, rate, isKnown, choice, front.Process == _gameProcess);
            if (!_settings.Untouched.Contains(front.Name) && (isGame || (choice != false && !GameRules.IsNeverAGame(front.Path) && (isKnown || GameRules.IsInLibrary(front.Path)))))
                _fullScreen.Watch(front, rate, isDirectX);
            _diagnostic.Add(front, rate, isDirectX, isGame, _counter.Read(Diagnostic.WindowsCompositor, now));

            // A game that hides everything may not be counted either: offered all the same.
            bool isActive = rate > 0 || isKnown || GameRules.IsInLibrary(front.Path);
            if (isActive && (isGame || choice != null || !GameRules.IsNeverAGame(front.Path)))
            {
                _canForce = front.FullScreen && !isDirectX;
                _lastProgram = front.Name;
                _lastProgramShown = isGame;
            }
            if (!isGame) return;
            _game = front;
            _gameProcess = front.Process;
            _rate = rate;
        }

        private void StartSession()
        {
            _session?.Dispose();
            _session = null;
            try
            {
                _session = new EtwSession(_counter);
                _error = null;
            }
            catch (Win32Exception ex)
            {
                _error = ex.Message;
                _retryAt = Environment.TickCount + 30000;
            }
        }

        private void TogglePause()
        {
            _isPaused = !_isPaused;
            if (_isPaused)
            {
                // Nothing runs any more, not even in Windows.
                _session?.Dispose();
                _session = null;
                _counter.Clear();
                _isPreviewing = false;
            }
            _retryAt = Environment.TickCount;
            Tick();
        }

        // ------------------------------------------------------------------ icon and menu

        private string Status()
        {
            if (_isPaused) return T("En pause", "Paused");
            if (_error != null) return T("Mesure impossible : ", "Cannot measure: ") + _error;
            if (_game != null) return Math.Round(_rate) + " FPS · " + _game.Name;
            return T("En attente d'un jeu", "Waiting for a game");
        }

        private void ShowState()
        {
            var icon = _isPaused || _error != null ? _paused : _active;
            if (_tray.Icon != icon) _tray.Icon = icon;
            string text = "QuickFPS\n" + Status();
            _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        /// <summary>The left button opens the same menu; Windows Forms only does it for the right one.</summary>
        private void OpenMenu() =>
            typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(_tray, null);

        private void FillMenu()
        {
            while (_menu.Items.Count > 0) _menu.Items[0].Dispose();
            _menu.Items.Add(new ToolStripMenuItem(Status()) { Enabled = false });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(_isPaused ? T("Reprendre", "Resume") : T("Mettre en pause", "Pause"), false, TogglePause));
            _menu.Items.Add(new ToolStripSeparator());

            string[] sizes = { T("Petite", "Small"), T("Moyenne", "Medium"), T("Grande", "Large"), T("Très grande", "Very large") };
            _menu.Items.Add(SubMenu(T("Taille", "Size"),
                Settings.Sizes.Select((size, i) => Item(sizes[i], size == _settings.Size, () => Change(() => _settings.Size = size)))));

            string[] corners =
            {
                T("En haut à gauche", "Top left"), T("En haut au centre", "Top centre"), T("En haut à droite", "Top right"),
                T("En bas à gauche", "Bottom left"), T("En bas au centre", "Bottom centre"), T("En bas à droite", "Bottom right"),
            };
            _menu.Items.Add(SubMenu(T("Emplacement", "Position"),
                corners.Select((name, i) => Item(name, (int)_settings.Corner == i, () => Change(() => _settings.Corner = (Corner)i)))));

            _menu.Items.Add(ColorMenu(T("Couleur des FPS", "FPS colour"), _settings.Color, c => _settings.Color = c));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(T("Afficher les températures CPU et GPU", "Show CPU and GPU temperatures"), _settings.ShowTemperatures,
                () => Change(() => _settings.ShowTemperatures = !_settings.ShowTemperatures)));
            foreach (var menu in new[]
            {
                ColorMenu(T("Couleur CPU", "CPU colour"), _settings.CpuColor, c => _settings.CpuColor = c),
                ColorMenu(T("Couleur GPU", "GPU colour"), _settings.GpuColor, c => _settings.GpuColor = c),
            })
            {
                menu.Enabled = _settings.ShowTemperatures;
                _menu.Items.Add(menu);
            }

            if (_lastProgram != null)
            {
                string program = _lastProgram;
                bool shown = _lastProgramShown;
                _menu.Items.Add(new ToolStripSeparator());
                _menu.Items.Add(Item(T("Afficher dans ", "Show in ") + program, shown, () =>
                {
                    _settings.Choices[program] = _lastProgramShown = !shown;
                    _settings.Save();
                }));
                if (_canForce)
                {
                    bool isForced = !_settings.Untouched.Contains(program);
                    _menu.Items.Add(Item(T("Passer devant le plein écran de ", "Stay in front of full screen ") + program, isForced, () =>
                    {
                        if (isForced)
                        {
                            _settings.Untouched.Add(program);
                            _fullScreen.Restore();
                        }
                        else _settings.Untouched.Remove(program);
                        _settings.Save();
                    }));
                }
            }

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_newVersion != null
                ? Item(T("Installer la version ", "Install version ") + _newVersion, false, InstallUpdate)
                : Item(T("Rechercher une mise à jour", "Check for updates"), false, () => CheckForUpdate(true)));
            _menu.Items.Add(Item(T("La rechercher chaque jour", "Check every day"), _settings.AutoUpdate, () => { _settings.AutoUpdate = !_settings.AutoUpdate; _settings.Save(); }));
            _menu.Items.Add(Item(T("Copier un diagnostic", "Copy a diagnosis"), false, () =>
            {
                Clipboard.SetText(_diagnostic.ToString());
                Notify("QuickFPS", T("Diagnostic copié : colle-le dans ton message.", "Diagnosis copied: paste it in your message."));
            }));
            _menu.Items.Add(SubMenu("Language / Langue", new[] { ("auto", T("Automatique", "Automatic")), ("fr", "Français"), ("en", "English") }
                .Select(l => Item(l.Item2, _settings.Language == l.Item1, () => { _settings.Language = l.Item1; _settings.Save(); Use(l.Item1); ShowState(); }))));
            _menu.Items.Add(Item("QuickFPS " + Updater.Current + T(" sur GitHub", " on GitHub"), false, () =>
                // Through Explorer, so that the browser does not start with administrator rights.
                Process.Start("explorer.exe", Updater.Site)?.Dispose()));
            _menu.Items.Add(Item(T("Quitter", "Quit"), false, Exit));
        }

        private static ToolStripMenuItem Item(string text, bool isChecked, Action action) => Item(null, text, isChecked, action);

        private static ToolStripMenuItem Item(Image image, string text, bool isChecked, Action action) =>
            new ToolStripMenuItem(text, image, (s, e) => action()) { Checked = isChecked };

        private static ToolStripMenuItem SubMenu(string text, IEnumerable<ToolStripMenuItem> items)
        {
            var menu = new ToolStripMenuItem(text);
            menu.DropDownItems.AddRange(items.ToArray<ToolStripItem>());
            // The coloured squares and the ticks each keep their own column.
            if (menu.DropDownItems.Cast<ToolStripItem>().Any(i => i.Image != null)) ((ToolStripDropDownMenu)menu.DropDown).ShowCheckMargin = true;
            return menu;
        }

        private ToolStripMenuItem ColorMenu(string text, Color current, Action<Color> set)
        {
            var colors = new[]
            {
                (T("Blanc", "White"), Color.White), (T("Vert", "Green"), Color.FromArgb(118, 230, 60)), (T("Jaune", "Yellow"), Color.FromArgb(255, 222, 60)),
                (T("Orange", "Orange"), Color.FromArgb(255, 150, 40)), (T("Rouge", "Red"), Color.FromArgb(255, 80, 70)), (T("Bleu", "Blue"), Color.FromArgb(90, 190, 255)),
            };
            bool isCustom = colors.All(c => c.Item2.ToArgb() != current.ToArgb());
            return SubMenu(text,
                colors.Select(c => Item(Swatch(c.Item2), c.Item1, c.Item2.ToArgb() == current.ToArgb(), () => Change(() => set(c.Item2))))
                    .Concat(new[] { Item(isCustom ? Swatch(current) : null, T("Autre…", "Other…"), isCustom, () => ChooseColor(current, set)) }));
        }

        private static Bitmap Swatch(Color color)
        {
            var picture = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(picture))
            using (var brush = new SolidBrush(color))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(brush, 2, 2, 12, 12);
                g.DrawEllipse(Pens.Gray, 2, 2, 12, 12);
            }
            return picture;
        }

        // ------------------------------------------------------------------ settings

        private void Change(Action change)
        {
            change();
            _settings.Save();
            // Outside a game, the result is shown for a moment on the desktop.
            _isPreviewing = true;
            _previewUntil = Environment.TickCount + 3000;
            if (_game == null) ShowPreview();
        }

        private void ShowPreview()
        {
            var screen = Screen.PrimaryScreen.Bounds;
            _overlay.Show(Parts(144, true), screen, Foreground.ScaleOf(Native.MonitorFromPoint(screen.Location, 1)), _settings);
        }

        private void ChooseColor(Color current, Action<Color> set)
        {
            using (var dialog = new ColorDialog { Color = current, FullOpen = true })
                if (dialog.ShowDialog() == DialogResult.OK) Change(() => set(Color.FromArgb(255, dialog.Color)));
        }

        // ------------------------------------------------------------------ updates

        private async void CheckForUpdate(bool asked)
        {
            _nextUpdateCheck = Environment.TickCount + 24 * 3600 * 1000;
            try
            {
                var found = await Task.Run(() => Updater.Check());
                bool isNews = found != null && found != _newVersion;
                _newVersion = found;
                if (found == null) { if (asked) Notify("QuickFPS " + Updater.Current, T("Tu as la dernière version.", "You have the latest version.")); }
                // Never on top of a game, unless the user has just asked.
                else if (asked || (isNews && _game == null))
                    Notify(T("QuickFPS " + found + " est disponible", "QuickFPS " + found + " is available"), T("Clique ici pour l'installer.", "Click here to install it."), true);
            }
            catch (Exception ex) when (!asked) { Debug.WriteLine(ex); } // tomorrow
            catch (Exception ex) { Notify(T("Recherche impossible", "Cannot check"), ex.Message); }
        }

        private async void InstallUpdate()
        {
            var version = _newVersion;
            Notify("QuickFPS " + version, T("Téléchargement…", "Downloading…"));
            try { await Task.Run(() => Updater.Install(version)); } // it closes this copy, then starts itself
            catch (Exception ex) { Notify(T("Mise à jour impossible", "Cannot update"), ex.Message); }
        }

        private void Notify(string title, string text, bool isUpdate = false)
        {
            _balloonIsUpdate = isUpdate;
            _tray.ShowBalloonTip(6000, title, text, ToolTipIcon.Info);
        }

        // ------------------------------------------------------------------

        private static Icon LoadIcon(string name)
        {
            using (var stream = typeof(TrayApplication).Assembly.GetManifestResourceStream(name)) return new Icon(stream, SystemInformation.SmallIconSize);
        }

        private void Exit()
        {
            _timer.Stop();
            _tray.Visible = false;
            _overlay.Hide();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _session?.Dispose();
                _temperatures.Dispose();
                _overlay.Dispose();
                _messages.Dispose();
                _tray.Dispose();
                _menu.Dispose();
                _active.Dispose();
                _paused.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
