// Camera / microphone indicator, like the iPhone's privacy dot.
// Windows records every app's camera and mic use under CapabilityAccessManager\ConsentStore
// (the same data behind the taskbar's mic icon): an app is using it right now when
// LastUsedTimeStart is set and LastUsedTimeStop is still 0.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Shapes = System.Windows.Shapes;

class PrivacyUse
{
    public bool Camera;
    public string App;
}

static class IslandPrivacy
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static List<PrivacyUse> Read()
    {
        var list = new List<PrivacyUse>();
        foreach (var cap in new[] { "webcam", "microphone" })
        {
            bool camera = cap == "webcam";
            using (var k = Registry.CurrentUser.OpenSubKey(Root + cap))
            {
                if (k == null) continue;
                foreach (var name in k.GetSubKeyNames())
                {
                    if (name == "NonPackaged")
                    {
                        // ordinary desktop apps: one key per exe path, with \ written as #
                        using (var np = k.OpenSubKey(name))
                        {
                            if (np == null) continue;
                            foreach (var exeKey in np.GetSubKeyNames())
                                using (var a = np.OpenSubKey(exeKey))
                                    if (InUse(a)) Add(list, camera, DesktopAppName(exeKey.Replace('#', '\\')));
                        }
                    }
                    else
                    {
                        // Store apps: one key per package family, e.g. Microsoft.WindowsCamera_8wekyb3d8bbwe
                        using (var a = k.OpenSubKey(name))
                            if (InUse(a)) Add(list, camera, StoreAppName(name));
                    }
                }
            }
        }
        return list;
    }

    static bool InUse(RegistryKey a)
    {
        if (a == null) return false;
        object s = a.GetValue("LastUsedTimeStart"), e = a.GetValue("LastUsedTimeStop");
        return s is long && e is long && (long)s != 0 && (long)e == 0;
    }

    static void Add(List<PrivacyUse> list, bool camera, string app)
    {
        if (app == null) return;
        if (!list.Any(u => u.Camera == camera && u.App == app)) list.Add(new PrivacyUse { Camera = camera, App = app });
    }

    static string DesktopAppName(string path)
    {
        string n;
        if (names.TryGetValue(path, out n)) return n;
        string file = Path.GetFileNameWithoutExtension(path);
        // a crashed app can leave its entry marked "in use": only count it while it's running
        if (Process.GetProcessesByName(file).Length == 0) return null;
        n = file;
        try
        {
            string desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
            if (!string.IsNullOrWhiteSpace(desc) && desc.Length <= 28) n = desc.Trim();
        }
        catch { }
        names[path] = n;
        return n;
    }

    static string StoreAppName(string family)
    {
        string n = family.Split('_')[0];
        n = n.Substring(n.LastIndexOf('.') + 1);
        // WindowsCamera -> Windows Camera
        return Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ");
    }
}

partial class Island
{
    Shapes.Ellipse PrivDot;
    TextBlock PrivTag;
    bool privOn, privBusy, privHold;   // privHold: preview/testing only, keeps fake data on screen
    string privKey = "";
    HashSet<string> privSeen = new HashSet<string>();
    static readonly SolidColorBrush Orange = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));

    void BuildPrivacy()
    {
        PrivDot = F<Shapes.Ellipse>("PrivDot");
        PrivTag = F<TextBlock>("PrivTag");
    }

    // registry reads happen off the UI thread; called every second
    void PollPrivacy()
    {
        if (privBusy || privHold) return;
        if (!settings.Bool("privacyDot"))
        {
            if (privOn) ApplyPrivacy(new List<PrivacyUse>());   // switched off: clear the dot
            return;
        }
        privBusy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<PrivacyUse> uses = null;
            try { uses = IslandPrivacy.Read(); } catch { }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                privBusy = false;
                if (uses != null) Safe(() => ApplyPrivacy(uses));
            }));
        });
    }

    void ApplyPrivacy(List<PrivacyUse> uses)
    {
        string key = string.Join("|", uses.Select(u => (u.Camera ? "c:" : "m:") + u.App).OrderBy(s => s));
        if (key == privKey) return;
        privKey = key;
        privOn = uses.Count > 0;

        var now = new HashSet<string>(uses.Select(u => (u.Camera ? "c:" : "m:") + u.App));
        bool somethingNew = now.Any(s => !privSeen.Contains(s));
        privSeen = now;

        if (privOn)
        {
            // green = camera (iPhone style), orange = microphone only
            bool cam = uses.Any(u => u.Camera), mic = uses.Any(u => !u.Camera);
            Brush b = cam ? Green : Orange;
            string what = cam && mic ? "Camera & mic" : cam ? "Camera" : "Microphone";
            string who = string.Join(", ", uses.Select(u => u.App).Distinct());
            PrivDot.Fill = b;
            PrivTag.Text = "● " + what + " · " + who;
            PrivTag.Foreground = b;
            Fade(PrivDot, 1, 250, 0);
            Fade(PrivTag, 1, 250, 0);
            if (somethingNew) ShowHud(cam ? "" : "", b, what + " · " + who, null, "", null, 2600);
        }
        else
        {
            Fade(PrivDot, 0, 300, 0);
            Fade(PrivTag, 0, 300, 0);
        }
        // make room for the dot on the right side of the pill
        Compact.Margin = new Thickness(8, 0, privOn ? 26 : 14, 0);
        Hud.Margin = new Thickness(16, 0, privOn ? 26 : 16, 0);
        if (!isExpanded && !hudOn) SetIslandSize(CompactWidth(), 36);
    }
}
