# Read-Overlay: the number shown on top of the game, '' when hidden. Save-Screen: a picture of the screen in ./screens.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class OverlayReader {
    delegate bool Callback(IntPtr w, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    // The visible windows from front to back, by title: the order in which they cover each other.
    public static string[] Order() {
        var all = new System.Collections.Generic.List<string>();
        EnumWindows((w, p) => {
            var s = new StringBuilder(200);
            GetWindowText(w, s, 200);
            if (s.Length > 0 && IsWindowVisible(w)) all.Add(s.ToString());
            return true;
        }, IntPtr.Zero);
        return all.ToArray();
    }
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr w, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
    public static string Read() {
        string found = "";
        EnumWindows((w, p) => {
            var s = new StringBuilder(200);
            GetWindowText(w, s, 200);
            if (s.ToString().StartsWith("QuickFPS overlay ") && IsWindowVisible(w)) found = s.ToString().Substring(17);
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
function global:Read-Overlay { [OverlayReader]::Read() }
function global:Save-Screen($name) {
    New-Item -ItemType Directory -Force screens | Out-Null
    $area = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $picture = New-Object Drawing.Bitmap $area.Width, $area.Height
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $picture.Save("$pwd/screens/$name")
    $graphics.Dispose(); $picture.Dispose()
}
