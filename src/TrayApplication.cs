using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BinaryRulez;
using static QuickFPS.Texts;

namespace QuickFPS
{
    internal sealed class TrayApplication : ApplicationContext
    {
        private const int PeriodMs = 500;

        private readonly Settings _settings = Settings.Load();
        private readonly FrameCounter _counter = new FrameCounter();
        private readonly Overlay _preview = new Overlay();
        private readonly Dictionary<int, Overlay> _overlays = new Dictionary<int, Overlay>(); // one for each game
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
        private readonly HashSet<int> _games = new HashSet<int>(); // programs recognised as games
        private ProgramWindow _game;        // the one in front, or else any other on the screen; null if none
        private double _rate;
        private readonly Native.EventCallback _onFrontChanged; // kept here: Windows holds a pointer to it
        private readonly IntPtr _frontHook;
        private string _lastProgram;        // last one seen that shows images, for the "show in" menu
        private bool _lastProgramShown;
        private bool _canForce;             // whether that program may be hiding the number
        private int _previewUntil;
        private bool _isPreviewing;
        private readonly UpdateMenu _updates;
        private int _nextUpdateCheck = Environment.TickCount + 60000;

        public TrayApplication()
        {
            Use(_settings.Language);
            Updater.CleanUp();
            _updates = new UpdateMenu(_tray, "QuickFPS", Updater.Current, FindUpdate, () => French)
            {
                CanAnnounce = () => _game == null, // never on top of a game, unless the user has just asked
            };
            _tray.ContextMenuStrip = _menu;
            _menu.Items.Add("…"); // an empty menu never opens
            _menu.Opening += (s, e) => { FillMenu(); e.Cancel = false; };
            _tray.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) OpenMenu(); };
            ShowState();
            _tray.Visible = true;

            _messages.ShowRequested += () => _updates.Notify(
                T("QuickFPS est actif", "QuickFPS is running"),
                T("Le nombre d'images par seconde s'affiche tout seul dans tes jeux. Clic droit sur l'icône pour les réglages.",
                  "The frame rate appears by itself in your games. Right-click the icon for settings."));
            _messages.QuitRequested += Exit;
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            // At once when the user goes to another window: the number must not stay in front of it.
            _onFrontChanged = (hook, code, window, item, child, thread, time) => Tick();
            const uint FrontChanged = 3;
            _frontHook = Native.SetWinEventHook(FrontChanged, FrontChanged, IntPtr.Zero, _onFrontChanged, 0, 0, 0);
            Tick();
        }

        // ------------------------------------------------------------------ measuring

        private void Tick()
        {
            int clock = Environment.TickCount;
            if (_settings.AutoUpdate && clock - _nextUpdateCheck > 0) CheckForUpdate();

            if (!_isPaused && (_session == null || !_session.IsRunning) && clock - _retryAt >= 0) StartSession();
            _game = null;
            var shown = new HashSet<int>();
            if (!_isPaused && _session != null)
            {
                long now = DateTime.UtcNow.ToFileTimeUtc();
                _counter.Prune(now);
                var front = ProgramWindow.ReadFront();
                if (front != null && LookAtFront(front, now)) Show(front, now, IntPtr.Zero, shown);
                foreach (var other in OtherGames(front, now)) Show(other, now, other.Window, shown);
                _session.Flush(); // for the next reading
            }
            foreach (int process in _overlays.Keys.Where(p => !shown.Contains(p)).ToList())
            {
                _overlays[process].Dispose();
                _overlays.Remove(process);
            }

            if (_isPreviewing && clock - _previewUntil >= 0) _isPreviewing = false;
            if (_game == null && _isPreviewing) ShowPreview();
            else _preview.Hide();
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

        private void Show(ProgramWindow game, long now, IntPtr behind, HashSet<int> shown)
        {
            double rate = _counter.Read(game.Process, now);
            if (!_overlays.TryGetValue(game.Process, out var overlay)) _overlays[game.Process] = overlay = new Overlay();
            overlay.Show(Parts(rate, false), game.Client, game.Scale, _settings, behind);
            shown.Add(game.Process);
            if (_game != null) return;
            _game = game;
            _rate = rate;
        }

        /// <summary>Games that stay visible while the user is in another window: beside it, behind it, on another screen.</summary>
        private IEnumerable<ProgramWindow> OtherGames(ProgramWindow front, long now)
        {
            var processes = _counter.Processes();
            processes.UnionWith(_games);
            processes.Remove(front?.Process ?? 0);
            foreach (var program in ProgramWindow.ReadAll(processes))
            {
                // Stricter than for the window in front: covering the screen proves nothing here (wallpapers, overlays).
                if (GameRules.IsGame(program.Path, false, _counter.Read(program.Process, now), WindowsGames.Contains(program.Path), ChoiceFor(program), _games.Contains(program.Process)))
                    yield return program;
            }
        }

        private bool? ChoiceFor(ProgramWindow program) => _settings.Choices.TryGetValue(program.Name, out bool shown) ? shown : (bool?)null;

        /// <returns>True when it is a game.</returns>
        private bool LookAtFront(ProgramWindow front, long now)
        {
            double rate = _counter.Read(front.Process, now, out bool isDirectX);
            bool isKnown = WindowsGames.Contains(front.Path);
            bool? choice = ChoiceFor(front);
            bool isGame = GameRules.IsGame(front.Path, front.FullScreen, rate, isKnown, choice, _games.Contains(front.Process));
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
            if (isGame) _games.Add(front.Process);
            return isGame;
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
                _games.Clear();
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
            _updates.AddTo(_menu.Items);
            _menu.Items.Add(Item(T("La rechercher chaque jour", "Check every day"), _settings.AutoUpdate, () => { _settings.AutoUpdate = !_settings.AutoUpdate; _settings.Save(); }));
            _menu.Items.Add(Item(T("Copier un diagnostic", "Copy a diagnosis"), false, () =>
            {
                Clipboard.SetText(_diagnostic.ToString());
                _updates.Notify("QuickFPS", T("Diagnostic copié : colle-le dans ton message.", "Diagnosis copied: paste it in your message."));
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
            _preview.Show(Parts(144, true), screen, ProgramWindow.ScaleOf(Native.MonitorFromPoint(screen.Location, 1)), _settings);
        }

        private void ChooseColor(Color current, Action<Color> set)
        {
            using (var dialog = new ColorDialog { Color = current, FullOpen = true })
                if (dialog.ShowDialog() == DialogResult.OK) Change(() => set(Color.FromArgb(255, dialog.Color)));
        }

        // ------------------------------------------------------------------ updates

        private async void CheckForUpdate()
        {
            _nextUpdateCheck = Environment.TickCount + 24 * 3600 * 1000;
            await _updates.Search(false);
        }

        private static AppUpdate FindUpdate()
        {
            var version = Updater.Check();
            return version == null ? null : new AppUpdate(version, () => Updater.Install(version)); // it closes this copy, then starts itself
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
            _preview.Hide();
            foreach (var overlay in _overlays.Values) overlay.Hide();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _session?.Dispose();
                _temperatures.Dispose();
                Native.UnhookWinEvent(_frontHook);
                _preview.Dispose();
                foreach (var overlay in _overlays.Values) overlay.Dispose();
                _messages.Dispose();
                _tray.Dispose();
                _updates.Dispose();
                _menu.Dispose();
                _active.Dispose();
                _paused.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
