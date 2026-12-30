using System;
using System.Drawing;
using System.Linq;
using static QuickFPS.Texts;

namespace QuickFPS
{
    /// <summary>What can be chosen, in the menu as well as in the window.</summary>
    internal static class Lists
    {
        /// <summary>In the order of <see cref="Settings.Sizes"/>.</summary>
        public static string[] Sizes => new[] { T("Petite", "Small"), T("Moyenne", "Medium"), T("Grande", "Large"), T("Très grande", "Very large") };

        /// <summary>In the order of <see cref="Corner"/>.</summary>
        public static string[] Corners => new[]
        {
            T("En haut à gauche", "Top left"), T("En haut au centre", "Top centre"), T("En haut à droite", "Top right"),
            T("En bas à gauche", "Bottom left"), T("En bas au centre", "Bottom centre"), T("En bas à droite", "Bottom right"),
        };

        public static (string Name, Color Color)[] Colors => new[]
        {
            (T("Blanc", "White"), Color.White), (T("Vert", "Green"), Color.FromArgb(118, 230, 60)), (T("Jaune", "Yellow"), Color.FromArgb(255, 222, 60)),
            (T("Orange", "Orange"), Color.FromArgb(255, 150, 40)), (T("Rouge", "Red"), Color.FromArgb(255, 80, 70)), (T("Bleu", "Blue"), Color.FromArgb(90, 190, 255)),
        };

        public static bool IsCustom(Color color) => Colors.All(c => c.Color.ToArgb() != color.ToArgb());

        public static (string Code, string Name)[] Languages => new[] { ("auto", T("Automatique", "Automatic")), ("fr", "Français"), ("en", "English") };

        /// <summary>The limits offered in the menu; any other one in the window.</summary>
        public static readonly int[] Limits = { 30, 40, 60, 90, 120, 144 };

        /// <summary>Always says whether RTSS is installed: nothing else has to be done by hand.</summary>
        public static string Describe(LimitStatus limit, out bool isWarning)
        {
            isWarning = limit.On && (limit.State == LimitState.Waiting || limit.State == LimitState.Failed || limit.State == LimitState.Ignored || limit.State == LimitState.Closed);
            if (limit.State == LimitState.Installing) return T("RTSS : installation en cours…", "RTSS: being installed…");
            if (limit.State == LimitState.Waiting) return T("RTSS pas installé : site en panne, je réessaie.", "RTSS not installed: its site is down, trying again.");
            if (limit.State == LimitState.Failed) return T("RTSS pas installé : échec, je réessaierai.", "RTSS not installed: failed, will try again.");
            if (!limit.Available) return T("RTSS pas installé : il s'installera tout seul.", "RTSS not installed: it will install itself.");
            if (!limit.On) return T("RTSS installé. Sans limite.", "RTSS installed. No limit.");
            if (limit.Lifted) return T("RTSS installé. Suspendu par « Optimiser ».", "RTSS installed. Suspended by LenovoPowerSwitch.");
            if (limit.State == LimitState.Closed) return T("RTSS installé, mais fermé : éteins puis rallume.", "RTSS installed but closed: switch off, then on.");
            if (limit.State == LimitState.Ignored) return T("RTSS installé. Relance le jeu pour la limite.", "RTSS installed. Restart the game for the limit.");
            if (limit.State == LimitState.Held) return T("RTSS installé. Le jeu respecte la limite.", "RTSS installed. The game keeps to the limit.");
            return T("RTSS installé. Limite pour tous les jeux.", "RTSS installed. Limit for every game.");
        }
    }
}
