using System;
using QuickFPS;

const long Second = 10000000, Start = 1000 * Second;
int failures = 0;
void Check(string name, bool ok) { Console.WriteLine((ok ? "ok: " : "FAILED: ") + name); if (!ok) failures++; }
bool Near(double value, double expected) => Math.Abs(value - expected) < 0.5;
void Play(FrameCounter c, int process, bool kernel, ulong chain, double fps, double seconds)
{
    for (int i = 0; i < fps * seconds; i++) c.Add(process, kernel, chain, Start + (long)(i * Second / fps));
}

var counter = new FrameCounter();
Play(counter, 1, false, 10, 144, 3);
Check("steady 144", Near(counter.Read(1, Start + 3 * Second), 144));
Check("late delivery does not lower the number", Near(counter.Read(1, Start + 3 * Second + Second / 2), 144));
Check("another program shows nothing", counter.Read(2, Start + 3 * Second) == 0);
Check("a frozen game goes to 0", counter.Read(1, Start + 6 * Second) == 0);

counter = new FrameCounter();
Play(counter, 1, false, 10, 60, 3);
Play(counter, 1, false, 11, 30, 3);
Play(counter, 1, true, 0, 120, 3);
Check("DirectX: main surface only, kernel ignored", Near(counter.Read(1, Start + 3 * Second), 60));

counter = new FrameCounter();
Play(counter, 1, true, 0, 90, 3);
Play(counter, 1, false, 10, 5, 3);
Check("Vulkan game: kernel count", Near(counter.Read(1, Start + 3 * Second), 90));
Check("which path was used", counter.Read(1, Start + 3 * Second, out bool viaDirectX) > 0 && !viaDirectX);
counter.Prune(Start + 10 * Second);
Check("forgotten", counter.Read(1, Start + 3 * Second) == 0);

counter = new FrameCounter();
Play(counter, 1, false, 10, 200, 1);
for (int i = 0; i < 60; i++) counter.Add(1, false, 10, Start + Second + i * Second / 30);
Check("follows a drop within a second", counter.Read(1, Start + 3 * Second) < 31);

const string Steam = @"D:\SteamLibrary\steamapps\common\Hades\Hades.exe", Other = @"C:\Jeux\Vieux\jeu.exe", Vlc = @"C:\Program Files\VideoLAN\VLC\vlc.exe";
Check("Steam game in a window", GameRules.IsGame(Steam, false, 60, false, null));
Check("unknown program full screen", GameRules.IsGame(Other, true, 60, false, null));
Check("unknown program in a window", !GameRules.IsGame(Other, false, 60, false, null));
Check("known to Windows, in a window", GameRules.IsGame(Other, false, 60, true, null));
Check("slide show", !GameRules.IsGame(Other, true, 2, false, null));
Check("a game that stops for a while", GameRules.IsGame(Other, false, 0, false, null, true));
Check("a game shop program without image", !GameRules.IsGame(Steam, true, 0, true, null));
Check("a game that slows down", GameRules.IsGame(Other, true, 4, false, null, true));
Check("video player full screen", !GameRules.IsGame(Vlc, true, 60, false, null));
Check("the user decides", GameRules.IsGame(Vlc, false, 24, false, true) && !GameRules.IsGame(Steam, true, 60, true, false));
foreach (var test in typeof(LimiterTests).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
{
    if (test.Name == "Dispose") continue;
    foreach (var arguments in test.GetParameters().Length == 0 ? new object[][] { null } : new[] { new object[] { 1, 20 }, new object[] { 9999, 500 } })
        using (var tests = new LimiterTests())
        {
            string error = "";
            try { test.Invoke(tests, arguments); }
            catch (System.Reflection.TargetInvocationException ex) { error = ": " + ex.InnerException; }
            Check("limit: " + test.Name.Replace('_', ' ') + error, error == "");
        }
}

return failures;
