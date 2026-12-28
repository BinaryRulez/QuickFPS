using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Microsoft.Win32;

namespace QuickFPS
{
    internal enum Corner { TopLeft, TopCenter, TopRight, BottomLeft, BottomCenter, BottomRight }

    /// <summary>Kept in the registry, for this Windows user.</summary>
    internal sealed class Settings
    {
        public const string KeyPath = @"Software\QuickFPS";
        public static readonly int[] Sizes = { 12, 16, 22, 32 }; // height of the digits at 100 %

        public Corner Corner = Corner.TopLeft;
        public int Size = Sizes[0];
        public Color Color = Color.White;
        public bool ShowTemperatures;
        public Color CpuColor = Color.FromArgb(255, 150, 40), GpuColor = Color.FromArgb(90, 190, 255);
        public string Language = "auto";
        public bool AutoUpdate = true;

        /// <summary>Programs for which the user has decided: true = always show, false = never.</summary>
        public readonly Dictionary<string, bool> Choices = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Programs whose full screen window must be left alone: see FullScreenWindow.</summary>
        public readonly HashSet<string> Untouched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Settings Load()
        {
            var settings = new Settings();
            using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
            {
                if (key == null) return settings;
                if (Enum.TryParse(key.GetValue("Position") as string, out Corner corner) && Enum.IsDefined(typeof(Corner), corner)) settings.Corner = corner;
                if (key.GetValue("Size") is int size && Sizes.Contains(size)) settings.Size = size;
                settings.Color = ReadColor(key, "Color", settings.Color);
                settings.ShowTemperatures = key.GetValue("ShowTemperatures") is int temperatures && temperatures != 0;
                settings.CpuColor = ReadColor(key, "CpuColor", settings.CpuColor);
                settings.GpuColor = ReadColor(key, "GpuColor", settings.GpuColor);
                settings.Language = key.GetValue("Language") as string ?? settings.Language;
                settings.AutoUpdate = !(key.GetValue("AutoUpdate") is int update) || update != 0;
                foreach (string name in key.GetValue("Shown") as string[] ?? new string[0]) settings.Choices[name] = true;
                foreach (string name in key.GetValue("Hidden") as string[] ?? new string[0]) settings.Choices[name] = false;
                settings.Untouched.UnionWith(key.GetValue("Untouched") as string[] ?? new string[0]);
            }
            return settings;
        }

        private static Color ReadColor(RegistryKey key, string name, Color normal) =>
            key.GetValue(name) is int color ? Color.FromArgb(255, Color.FromArgb(color)) : normal;

        public void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                key.SetValue("Position", Corner.ToString());
                key.SetValue("Size", Size);
                key.SetValue("Color", Color.ToArgb());
                key.SetValue("ShowTemperatures", ShowTemperatures ? 1 : 0);
                key.SetValue("CpuColor", CpuColor.ToArgb());
                key.SetValue("GpuColor", GpuColor.ToArgb());
                key.SetValue("Language", Language);
                key.SetValue("AutoUpdate", AutoUpdate ? 1 : 0);
                key.SetValue("Shown", Choices.Where(c => c.Value).Select(c => c.Key).ToArray(), RegistryValueKind.MultiString);
                key.SetValue("Hidden", Choices.Where(c => !c.Value).Select(c => c.Key).ToArray(), RegistryValueKind.MultiString);
                key.SetValue("Untouched", Untouched.ToArray(), RegistryValueKind.MultiString);
            }
        }
    }
}
