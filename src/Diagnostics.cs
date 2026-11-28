// "Copy diagnostics" (About window): a plain-text report a tester can paste into a message.
// It describes the PC setup and Sapa's recent log lines. It leaves out anything personal: no city,
// no location, no song titles, no Shelf files, and the user folder is shown as %USERPROFILE%.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

partial class Island
{
    string BuildDiagnostics()
    {
        var sb = new StringBuilder();
        Action<string> line = s => sb.AppendLine(s);
        line(AppInfo.Name + " " + AppInfo.Version + " diagnostics, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        line("");

        // Windows
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                string product = (string)k.GetValue("ProductName", "?");
                int build; int.TryParse((string)k.GetValue("CurrentBuildNumber", "0"), out build);
                if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");   // the registry still says 10 on 11
                line("Windows: " + product + " " + k.GetValue("DisplayVersion", "") + " (build " + build + "." + k.GetValue("UBR", 0) + ")");
            }
        }
        catch { line("Windows: " + Environment.OSVersion); }
        line("Language: " + System.Globalization.CultureInfo.CurrentUICulture.Name + ", region " + System.Globalization.RegionInfo.CurrentRegion.Name);
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                line("Theme: apps " + (Equals(k.GetValue("AppsUseLightTheme", 0), 1) ? "light" : "dark") +
                     ", Windows " + (Equals(k.GetValue("SystemUsesLightTheme", 0), 1) ? "light" : "dark"));
        }
        catch { }

        // screens and taskbar
        foreach (var s in WinForms.Screen.AllScreens)
        {
            var b = s.Bounds; var wa = s.WorkingArea;
            string bar = wa.Top > b.Top ? "top" : wa.Bottom < b.Bottom ? "bottom" : wa.Left > b.Left ? "left" : wa.Right < b.Right ? "right" : "hidden/none";
            line(string.Format("Screen{0}: {1}x{2} at {3},{4}, scale {5}%, taskbar {6}", s.Primary ? " (main)" : "", b.Width, b.Height, b.X, b.Y,
                Math.Round(IslandNative.DpiAt(b.X + 5, b.Y + 5) / 96.0 * 100), bar));
        }
        line(string.Format("Notch scale: {0:0.##} (system DPI {1:0.##})", islandScale, sysDpi));

        // hardware bits Sapa reacts to
        var ps = WinForms.SystemInformation.PowerStatus;
        line("Battery: " + (hasBattery ? (int)(ps.BatteryLifePercent * 100) + "%, " + ps.PowerLineStatus : "none"));
        line("Speaker capture (equalizer): " + (IslandSpectrum.Available ? "working" : "not available"));
        line("Wallpaper Engine: " + (System.Diagnostics.Process.GetProcessesByName("wallpaper64").Length + System.Diagnostics.Process.GetProcessesByName("wallpaper32").Length > 0 ? "running" : "not running"));
        line("Media session: " + (IslandMedia.HasSession ? (mediaIsVideo ? "video" : "music") + " from " + (lyricSnap != null ? lyricSnap.App : "?") : "none"));
        line("Lyrics engine (Auto-sync): " + (IslandWhisper.Installed ? "installed" : "not downloaded"));
        line("Start with Windows: " + IslandTask.IsEnabled() + ", installed by setup: " + AppsEntry.BySetup);
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        line("Memory: " + proc.PrivateMemorySize64 / 1048576 + " MB, running for " + (DateTime.Now - proc.StartTime).ToString(@"d\.hh\:mm"));

        // feature switches only (no city, location, names or files)
        line("");
        line("Switches: " + string.Join(", ", new[] { "glass", "hideFullscreen", "syncAccent", "lyrics", "lyricsOnline", "useLocation", "privacyDot",
            "downloads", "screenshots", "airWarn", "homeOn" }.Select(k => k + "=" + (settings.Bool(k) ? "on" : "off"))));
        line("Weather: " + (wx != null ? "ok via " + wx.Source + (wx.Aqi >= 0 ? ", air quality ok" : ", no air quality") : "not loaded") +
             (settings.Str("city") != "" ? " (typed city)" : " (location)"));

        // recent log lines, with the user's folder hidden
        foreach (var f in new[] { "events.log", "errors.log" })
        {
            line("");
            line("--- " + f + " (last lines)");
            try
            {
                string p = Path.Combine(IslandSettings.DataDir, "logs", f);
                var lines = File.Exists(p) ? File.ReadAllLines(p) : new string[0];
                if (lines.Length == 0) line("(empty)");
                foreach (var l in lines.Skip(Math.Max(0, lines.Length - (f == "errors.log" ? 60 : 25)))) line(l);
            }
            catch (Exception ex) { line("(couldn't read: " + ex.Message + ")"); }
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return sb.ToString().Replace(home, "%USERPROFILE%");
    }

    void CopyDiagnostics(Window owner)
    {
        string text = BuildDiagnostics();
        try { Clipboard.SetText(text); }
        catch
        {
            // clipboard busy: save a file instead
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Sapa diagnostics.txt");
            File.WriteAllText(f, text);
            MessageBox.Show(owner, "Saved to your Desktop as \"Sapa diagnostics.txt\". Send that file along with a short description of what happened.", AppInfo.Name);
            return;
        }
        MessageBox.Show(owner, "Copied. Paste it into a message to whoever is helping you, with a short note on what happened and when.\n\n" +
            "It describes your PC setup and Sapa's recent log. It doesn't include your location, songs or files.", AppInfo.Name);
    }
}
