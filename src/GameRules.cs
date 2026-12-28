using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QuickFPS
{
    /// <summary>Decides whether the program in front is a game.</summary>
    internal static class GameRules
    {
        /// <summary>Below this, a full screen program is more likely a slide show than a game.</summary>
        public const double MinimumRate = 10;

        // Folders in which the game shops install games.
        private static readonly string[] Libraries =
        {
            @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\gog galaxy\games\", @"\gog games\", @"\riot games\",
            @"\ea games\", @"\origin games\", @"\ubisoft game launcher\games\", @"\rockstar games\", @"\battle.net games\",
        };

        // Programs that go full screen or live in these folders without being games.
        private static readonly HashSet<string> NotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "dwm", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp",
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "msedgewebview2",
            "vlc", "mpv", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "PotPlayerMini", "PotPlayerMini64", "kodi", "Plex", "wmplayer",
            "Microsoft.Media.Player", "Video.UI", "Photos", "Microsoft.Photos", "Netflix",
            "POWERPNT", "WINWORD", "EXCEL", "Acrobat", "AcroRd32", "Photoshop", "Code", "devenv", "WindowsTerminal", "claude",
            "Discord", "ms-teams", "Teams", "Zoom", "obs64", "mstsc", "vmware", "VirtualBoxVM", "parsecd",
            "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper", "RiotClientUx", "RiotClientServices",
            "Launcher", "LauncherPatcher", "SocialClubHelper", "wallpaper32", "wallpaper64",
        };

        /// <summary>Installed by a game shop.</summary>
        public static bool IsInLibrary(string path) => Libraries.Any(l => path.IndexOf(l, StringComparison.OrdinalIgnoreCase) >= 0);

        public static bool IsNeverAGame(string path) => NotGames.Contains(Path.GetFileNameWithoutExtension(path));

        /// <param name="choice">What the user has decided for this program, if anything.</param>
        /// <param name="wasGame">Already recognised a moment ago.</param>
        public static bool IsGame(string path, bool fullScreen, double rate, bool knownToWindows, bool? choice, bool wasGame = false)
        {
            if (choice == false) return false;
            if (wasGame) return true; // even slow or stopped, a game is still a game
            if (rate <= 0) return false;
            if (choice == true) return true;
            if (IsNeverAGame(path)) return false;
            if (knownToWindows || IsInLibrary(path)) return true;
            return fullScreen && rate >= MinimumRate;
        }
    }
}
