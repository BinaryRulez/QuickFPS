using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using QuickFPS;

/// <summary>The limit of FPS, with a limiter that only exists here.</summary>
internal sealed class LimiterTests : IDisposable
{
    private sealed class Driver : IFrameLimit
    {
        public int Fps;
        public bool Missing;
        public bool IsRunning { get; set; } = true;
        public void Run() => IsRunning = true;
        public int Closed;
        public Task Close() { Closed++; IsRunning = false; return Task.CompletedTask; }
        public TaskCompletionSource<bool> Installing;
        public Task Install() => (Installing = new TaskCompletionSource<bool>()).Task;
        public readonly List<int> Written = new List<int>();
        public int Read() => Missing ? throw new InvalidOperationException("missing") : Fps;
        public void Write(int fps)
        {
            Read();
            Written.Add(Fps = fps);
        }
    }

    private readonly string _path = Path.GetTempFileName();
    private readonly Driver _driver = new Driver();
    private bool _open = true;
    private DateTime _now = new DateTime(2026, 12, 29);

    public void Dispose() => File.Delete(_path);

    private FpsLimiter New() => new FpsLimiter(_driver, _path, game => _open, () => _now);

    private void Play(FpsLimiter limiter, double fps, int seconds, string game = "witcher3.exe")
    {
        for (int i = 0; i < seconds; i++)
        {
            _now = _now.AddSeconds(1);
            limiter.Add(game, fps);
        }
    }

    public void Switch_and_number_are_kept()
    {
        var limiter = New();
        Assert.False(limiter.Status.On);
        limiter.Set(false, 72);
        Assert.Empty(_driver.Written); // only the number is remembered
        Assert.Equal(72, New().Status.Fps);
        limiter.Set(true, 72);
        Assert.Equal(72, _driver.Fps);
        Assert.True(New().Status.On);
        limiter.Set(false, 72);
        Assert.Equal(0, _driver.Fps);
        Assert.False(New().Status.On);
        Assert.Equal(72, New().Status.Fps);
    }

    public void Only_sensible_numbers(int asked, int applied)
    {
        New().Set(true, asked);
        Assert.Equal(applied, _driver.Fps);
    }

    public void Follows_the_limiter_and_does_not_remove_what_it_has_not_set()
    {
        _driver.Fps = 90;
        var limiter = New();
        Assert.True(limiter.Status.On);
        Assert.Equal(90, limiter.Status.Fps);
        limiter.Remove();
        Assert.Equal(90, _driver.Fps);
        limiter.Set(true, 60);
        _driver.Fps = 0;
        Assert.False(New().Status.On);
        limiter.Set(true, 60);
        New().Remove();
        Assert.Equal(0, _driver.Fps);
    }

    public void Lifted_while_learning_even_after_a_crash()
    {
        var limiter = New();
        limiter.Set(true, 60);
        limiter.Lift(true);
        Assert.Equal(0, _driver.Fps);
        Assert.True(limiter.Status.On);
        limiter.Lift(false);
        Assert.Equal(60, _driver.Fps);
        limiter.Lift(true);
        Assert.True(New().Status.On); // killed meanwhile
        Assert.Equal(60, _driver.Fps);
    }

    public void Off_stays_off_while_learning()
    {
        var limiter = New();
        limiter.Lift(true);
        limiter.Lift(false);
        Assert.Empty(_driver.Written);
    }

    public void Says_whether_the_game_follows()
    {
        var limiter = New();
        limiter.Set(true, 60);
        Play(limiter, 85, 12);
        Assert.Equal(LimitState.Ignored, limiter.Status.State);
        Play(limiter, 60.2, 4);
        Assert.Equal(LimitState.Held, limiter.Status.State);
        limiter.Set(true, 50);
        Play(limiter, 44, 12); // cannot reach it: nothing to say
        Assert.Equal(LimitState.Unknown, limiter.Status.State);
        Play(limiter, 80, 12);
        limiter.Add(null, 0); // another window in front
        Assert.Equal(LimitState.Ignored, limiter.Status.State);
        _open = false;
        limiter.Add(null, 0);
        Assert.Equal(LimitState.Unknown, limiter.Status.State);
    }

    public void Starts_the_program_with_the_limit_and_says_when_it_is_closed()
    {
        _driver.IsRunning = false;
        var limiter = New();
        Play(limiter, 60, 60);
        Assert.False(_driver.IsRunning); // no limit, no need
        limiter.Set(true, 60);
        Assert.True(_driver.IsRunning);
        _driver.IsRunning = false; // closed by the user: not started again and again
        Play(limiter, 90, 60);
        Assert.False(_driver.IsRunning);
        Assert.Equal(LimitState.Closed, limiter.Status.State);
        limiter = New(); // the next start of Windows
        Play(limiter, 60, 20);
        Assert.False(_driver.IsRunning);
        Play(limiter, 60, 20);
        Assert.True(_driver.IsRunning);
    }

    public void Takes_over_the_limit_of_LenovoPowerSwitch()
    {
        string old = _path + ".old";
        FpsLimiter Start(string text)
        {
            File.Delete(_path);
            File.Delete(old);
            if (text != null) File.WriteAllText(old, text);
            FpsLimiter.TakeOver(_path, old);
            Assert.True(File.Exists(_path)); // LenovoPowerSwitch looks at it
            return New();
        }
        try
        {
            _driver.Fps = 72;
            Assert.True(Start("on=1\r\nfps=72\r\nown=1\r\nlifted=0\r\ninstall=0\r\nrtss=1\r\n").Status is { On: true, Fps: 72 });
            Assert.True(New().Status.On);
            _driver.Fps = 0; // already taken away
            Start("on=1\r\nfps=72\r\nown=1\r\nlifted=0\r\ninstall=0\r\nrtss=1\r\n");
            Assert.Equal(72, _driver.Fps);
            _driver.Fps = 0;
            Assert.True(Start("on=0\r\nfps=90\r\nown=0\r\nlifted=0\r\ninstall=0\r\nrtss=1\r\n").Status is { On: false, Fps: 90 });
            Assert.True(Start(null).Status is { On: false, Fps: 60 });
            _driver.Missing = true;
            Assert.True(Start("on=1\r\nfps=72\r\nown=1\r\nlifted=0\r\ninstall=1\r\nrtss=0\r\n").Status is { On: false, Fps: 72 });
            Assert.Null(_driver.Installing); // installing takes a click
            File.WriteAllText(old, "on=1\r\nfps=30\r\nown=1\r\nlifted=0\r\ninstall=0\r\nrtss=1\r\n");
            FpsLimiter.TakeOver(_path, old);
            Assert.Equal(72, New().Status.Fps); // only once
        }
        finally { File.Delete(old); }
    }

    public void Closes_the_program_with_the_limit()
    {
        var limiter = New();
        limiter.Set(false, 72); // started by something else, and no limit to switch off
        Assert.True(_driver.IsRunning);
        limiter.Set(true, 60);
        limiter.Lift(true); // only for a while
        limiter.Lift(false);
        Assert.True(_driver.IsRunning);
        limiter.Set(false, 60);
        Assert.False(_driver.IsRunning);
        Play(limiter, 90, 60);
        Assert.False(_driver.IsRunning);
        limiter.Set(true, 60);
        Assert.True(_driver.IsRunning);
        limiter.Remove();
        Assert.Equal(2, _driver.Closed);
    }

    public void Installs_the_limiter_with_the_first_limit()
    {
        _driver.Missing = true;
        _driver.IsRunning = false;
        var limiter = New();
        Assert.False(limiter.Status.Available);
        limiter.Set(false, 72);
        Assert.Null(_driver.Installing); // only with a limit
        limiter.Set(true, 60);
        limiter.Set(true, 90); // changed meanwhile
        Assert.Equal(LimitState.Installing, limiter.Status.State);
        Assert.Null(limiter.FollowInstall());
        _driver.Missing = false; // the files are there, but its setup still works
        Play(limiter, 90, 12);
        Assert.False(limiter.Status.Available || _driver.IsRunning);
        _driver.Installing.SetResult(true);
        Assert.Null(limiter.FollowInstall());
        Assert.True(limiter.Status.Available && limiter.Status.On && _driver.IsRunning);
        Assert.Equal(90, _driver.Fps);
        Assert.Equal(LimitState.Unknown, limiter.Status.State);
    }

    public void Sets_the_limit_again_once_its_program_has_started()
    {
        _driver.IsRunning = false;
        var limiter = New();
        limiter.Set(true, 60); // set too early for a game that is already open
        _driver.Written.Clear();
        for (int look = 0; look < 6; look++) limiter.Look();
        Assert.Equal(new[] { 60, 60, 60 }, _driver.Written);

        _driver.IsRunning = false;
        limiter.Look();
        _driver.IsRunning = true; // started by the user
        limiter.Look();
        Assert.Equal(4, _driver.Written.Count);
        limiter.Set(false, 60);
        limiter.Look();
        Assert.Equal(0, _driver.Fps);
    }

    public void Tries_the_installation_again_by_itself_when_the_site_does_not_answer()
    {
        _driver.Missing = true;
        var limiter = New();
        limiter.Set(true, 60);
        _driver.Installing.SetException(new System.Net.WebException("no answer"));
        Assert.Null(limiter.FollowInstall());
        Assert.True(limiter.Status.On);
        Assert.Equal(LimitState.Waiting, limiter.Status.State);
        var first = _driver.Installing;
        Assert.Null(limiter.FollowInstall());
        Assert.Same(first, _driver.Installing); // not at once
        _now = _now.AddMinutes(6);
        Assert.Null(limiter.FollowInstall());
        Assert.NotSame(first, _driver.Installing);
        Assert.Equal(LimitState.Installing, limiter.Status.State);

        var second = _driver.Installing;
        limiter = New(); // the PC restarts
        Assert.NotSame(second, _driver.Installing);
        _driver.Missing = false;
        _driver.Installing.SetResult(true);
        Assert.Null(limiter.FollowInstall());
        Assert.True(limiter.Status.On);
        Assert.Equal(60, _driver.Fps);

        _driver.Missing = true;
        limiter = New();
        limiter.Set(true, 60);
        _driver.Installing.SetException(new System.Net.WebException("no answer"));
        limiter.FollowInstall();
        limiter.Set(false, 60);
        second = _driver.Installing;
        _now = _now.AddMinutes(6);
        limiter.FollowInstall();
        Assert.Same(second, _driver.Installing); // not wanted any more
    }

    public void Says_why_the_installation_has_failed_and_tries_again()
    {
        _driver.Missing = true;
        var limiter = New();
        limiter.Set(true, 60);
        _driver.Installing.SetException(new IOException("no network"));
        Assert.Equal("no network", limiter.FollowInstall());
        Assert.Null(limiter.FollowInstall());
        Assert.True(limiter.Status.On); // still wanted
        Assert.Equal(LimitState.Failed, limiter.Status.State);
        var first = _driver.Installing;
        _now = _now.AddMinutes(30);
        limiter.FollowInstall();
        Assert.Same(first, _driver.Installing);
        _now = _now.AddMinutes(31);
        limiter.FollowInstall();
        Assert.NotSame(first, _driver.Installing);
        _driver.Installing.SetException(new IOException("no network"));
        Assert.Null(limiter.FollowInstall()); // said once
        limiter.Set(true, 60); // at once with a click
        Assert.Equal(LimitState.Installing, limiter.Status.State);
        limiter.Set(false, 60); // not wanted any more
        _driver.Missing = false;
        _driver.Installing.SetResult(true);
        limiter.FollowInstall();
        Assert.False(limiter.Status.On);
        Assert.Equal(0, _driver.Fps);
    }
}

/// <summary>The few checks needed here.</summary>
internal static class Assert
{
    public static void True(bool value) { if (!value) throw new Exception("not true"); }
    public static void False(bool value) => True(!value);
    public static void Null(object value) => Equal(null, value);
    public static void Same(object a, object b) => True(ReferenceEquals(a, b));
    public static void NotSame(object a, object b) => False(ReferenceEquals(a, b));
    public static void Empty<T>(List<T> list) => Equal(0, list.Count);
    public static void Equal(object expected, object value) { if (!Equals(expected, value)) throw new Exception(value + " instead of " + expected); }
    public static void Equal(int[] expected, List<int> value) => Equal(string.Join(",", expected), string.Join(",", value));
}
