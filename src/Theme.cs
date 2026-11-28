// Wallpaper-matched theme: finds the wallpaper on the main screen (Wallpaper Engine's active
// preview, else the Windows wallpaper), picks its strongest color, and can sync Windows' accent.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using SD = System.Drawing;
using WColor = System.Windows.Media.Color;

static class IslandTheme
{
    static string weCfg;
    static DateTime weCheckedAt = DateTime.MinValue;
    static readonly string transcoded =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");

    // Cheap "did anything change?" check: file timestamps only. Finding Wallpaper Engine (a process
    // lookup) is the slow part, so it is re-done at most once a minute.
    public static string Fingerprint()
    {
        if ((DateTime.Now - weCheckedAt).TotalSeconds >= 60)
        {
            weCheckedAt = DateTime.Now;
            weCfg = null;
            foreach (var n in new[] { "wallpaper64", "wallpaper32" })
            {
                foreach (var p in Process.GetProcessesByName(n))
                {
                    try { weCfg = Path.Combine(Path.GetDirectoryName(p.MainModule.FileName), "config.json"); } catch { }
                    if (weCfg != null) break;
                }
                if (weCfg != null) break;
            }
        }
        var parts = new List<string> { weCfg ?? "" };
        foreach (var f in new[] { weCfg, transcoded })
            if (f != null && File.Exists(f)) parts.Add(File.GetLastWriteTimeUtc(f).Ticks.ToString());
        parts.Add(System.Windows.Forms.SystemInformation.PrimaryMonitorSize.ToString());
        return string.Join("|", parts);
    }

    static Dictionary<string, object> Dict(object o, string k)
    {
        var m = o as Dictionary<string, object>;
        object v;
        return m != null && m.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
    }

    public static string WallpaperSource()
    {
        try
        {
            if (weCfg != null && File.Exists(weCfg))
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var cfg = js.DeserializeObject(File.ReadAllText(weCfg)) as Dictionary<string, object>;
                // WE numbers monitors in Windows' screen order; the island lives on the primary one
                var screens = System.Windows.Forms.Screen.AllScreens;
                int primaryIdx = 0;
                for (int i = 0; i < screens.Length; i++) if (screens[i].Primary) primaryIdx = i;
                foreach (var user in cfg.Values)
                {
                    var sel = Dict(Dict(Dict(user, "general"), "wallpaperconfig"), "selectedwallpapers");
                    if (sel == null || sel.Count == 0) continue;
                    var mon = Dict(sel, "Monitor" + primaryIdx) ?? sel.OrderBy(k => k.Key).Select(k => k.Value as Dictionary<string, object>).FirstOrDefault();
                    object file;
                    if (mon == null || !mon.TryGetValue("file", out file) || file == null) continue;
                    string dir = Path.GetDirectoryName(file.ToString());
                    try
                    {
                        var proj = js.DeserializeObject(File.ReadAllText(Path.Combine(dir, "project.json"))) as Dictionary<string, object>;
                        object preview;
                        if (proj != null && proj.TryGetValue("preview", out preview) && preview != null && File.Exists(Path.Combine(dir, preview.ToString())))
                            return Path.Combine(dir, preview.ToString());
                    }
                    catch { }
                    var any = Directory.GetFiles(dir, "preview.*").FirstOrDefault();
                    if (any != null) return any;
                }
            }
        }
        catch { }
        return File.Exists(transcoded) ? transcoded : null;
    }

    public static WColor FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = l - c / 2;
        double r, g, b;
        switch ((int)Math.Floor(h / 60) % 6)
        {
            case 0: r = c; g = x; b = 0; break;
            case 1: r = x; g = c; b = 0; break;
            case 2: r = 0; g = c; b = x; break;
            case 3: r = 0; g = x; b = c; break;
            case 4: r = x; g = 0; b = c; break;
            default: r = c; g = 0; b = x; break;
        }
        return WColor.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    // Dominant vivid color of an image, lifted so it reads well on black. null = grayscale image.
    public static WColor? Accent(string path)
    {
        using (var ms = new MemoryStream(File.ReadAllBytes(path)))
        using (var img = SD.Image.FromStream(ms))
        {
            int w = 64, h = Math.Max(1, w * img.Height / img.Width);
            using (var bmp = new SD.Bitmap(img, w, h))
            {
                var wt = new double[24]; var R = new double[24]; var G = new double[24]; var B = new double[24];
                int total = 0, colorful = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = bmp.GetPixel(x, y); total++;
                        double l = c.GetBrightness();
                        double chroma = c.GetSaturation() * (1 - Math.Abs(2 * l - 1));
                        if (chroma < 0.12 || l < 0.12 || l > 0.93) continue;
                        int i = (int)Math.Floor(c.GetHue() / 15) % 24;
                        wt[i] += chroma; R[i] += c.R * chroma; G[i] += c.G * chroma; B[i] += c.B * chroma;
                        colorful++;
                    }
                if (total == 0 || (double)colorful / total < 0.04) return null;
                int best = 0; double bestScore = -1;
                for (int i = 0; i < 24; i++)
                {
                    double sc = wt[(i + 23) % 24] * 0.5 + wt[i] + wt[(i + 1) % 24] * 0.5;
                    if (sc > bestScore) { bestScore = sc; best = i; }
                }
                double sw = 0, sr = 0, sg = 0, sb = 0;
                foreach (int j in new[] { (best + 23) % 24, best, (best + 1) % 24 }) { sw += wt[j]; sr += R[j]; sg += G[j]; sb += B[j]; }
                var avg = SD.Color.FromArgb((int)(sr / sw), (int)(sg / sw), (int)(sb / sw));
                double s = Math.Min(0.95, Math.Max(0.75, avg.GetSaturation() * 1.3));
                return FromHsl(avg.GetHue(), s, 0.66);
            }
        }
    }

    // ---- Windows accent color sync ----
    const string DwmKey = @"Software\Microsoft\Windows\DWM";
    const string ExpKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    static string BackupPath { get { return Path.Combine(IslandSettings.DataDir, "accent-backup.json"); } }

    static void Backup()
    {
        if (File.Exists(BackupPath)) return;
        var b = new Dictionary<string, object>();
        using (var d = Registry.CurrentUser.OpenSubKey(DwmKey))
        {
            if (d != null) { b["AccentColor"] = d.GetValue("AccentColor"); b["ColorizationColor"] = d.GetValue("ColorizationColor"); }
        }
        using (var e = Registry.CurrentUser.OpenSubKey(ExpKey))
        {
            if (e != null)
            {
                b["AccentColorMenu"] = e.GetValue("AccentColorMenu");
                b["StartColorMenu"] = e.GetValue("StartColorMenu");
                var pal = e.GetValue("AccentPalette") as byte[];
                b["AccentPalette"] = pal != null ? Convert.ToBase64String(pal) : null;
            }
        }
        File.WriteAllText(BackupPath, new JavaScriptSerializer().Serialize(b));
    }

    public static void RestoreAccent()
    {
        if (!File.Exists(BackupPath)) return;
        var b = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(BackupPath)) as Dictionary<string, object>;
        if (b == null) return;
        object v;
        using (var d = Registry.CurrentUser.CreateSubKey(DwmKey))
        {
            if (b.TryGetValue("AccentColor", out v) && v != null) d.SetValue("AccentColor", Convert.ToInt32(v), RegistryValueKind.DWord);
            if (b.TryGetValue("ColorizationColor", out v) && v != null) d.SetValue("ColorizationColor", Convert.ToInt32(v), RegistryValueKind.DWord);
        }
        using (var e = Registry.CurrentUser.CreateSubKey(ExpKey))
        {
            if (b.TryGetValue("AccentColorMenu", out v) && v != null) e.SetValue("AccentColorMenu", Convert.ToInt32(v), RegistryValueKind.DWord);
            if (b.TryGetValue("StartColorMenu", out v) && v != null) e.SetValue("StartColorMenu", Convert.ToInt32(v), RegistryValueKind.DWord);
            if (b.TryGetValue("AccentPalette", out v) && v != null) e.SetValue("AccentPalette", Convert.FromBase64String(v.ToString()), RegistryValueKind.Binary);
        }
        IslandShell.BroadcastColorChange();
    }

    static int Abgr(WColor c) { return BitConverter.ToInt32(new byte[] { c.R, c.G, c.B, 0xFF }, 0); }

    // a Windows-style 7-step palette (light -> dark) around the wallpaper's hue
    public static void SetAccent(WColor col)
    {
        var sd = SD.Color.FromArgb(col.R, col.G, col.B);
        double hue = sd.GetHue();
        double sat = sd.GetSaturation() < 0.15 ? 0.10 : Math.Min(0.85, Math.Max(0.55, sd.GetSaturation()));
        var levels = new[] { 0.80, 0.70, 0.60, 0.48, 0.38, 0.30, 0.22 };
        var shades = levels.Select(l => FromHsl(hue, sat, l)).ToArray();
        var baseCol = shades[3];

        Backup();
        var pal = new byte[32];
        byte[] old = null;
        using (var e = Registry.CurrentUser.OpenSubKey(ExpKey)) { if (e != null) old = e.GetValue("AccentPalette") as byte[]; }
        for (int i = 0; i < 7; i++) { pal[i * 4] = shades[i].R; pal[i * 4 + 1] = shades[i].G; pal[i * 4 + 2] = shades[i].B; }
        if (old != null && old.Length >= 32) for (int i = 28; i < 32; i++) pal[i] = old[i];

        using (var e = Registry.CurrentUser.CreateSubKey(ExpKey))
        {
            e.SetValue("AccentPalette", pal, RegistryValueKind.Binary);
            e.SetValue("AccentColorMenu", Abgr(baseCol), RegistryValueKind.DWord);
            e.SetValue("StartColorMenu", Abgr(shades[5]), RegistryValueKind.DWord);
        }
        using (var d = Registry.CurrentUser.CreateSubKey(DwmKey))
        {
            d.SetValue("AccentColor", Abgr(baseCol), RegistryValueKind.DWord);
            d.SetValue("ColorizationColor", BitConverter.ToInt32(new byte[] { baseCol.B, baseCol.G, baseCol.R, 0xC4 }, 0), RegistryValueKind.DWord);
        }
        IslandShell.BroadcastColorChange();
    }
}
