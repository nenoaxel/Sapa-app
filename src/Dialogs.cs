// The first-run welcome and the About window. Both borrow the Settings window's styles.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

partial class Island
{
    static string Resource(string name)
    {
        using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name))) return r.ReadToEnd();
    }

    // loads welcome.xaml / about.xaml with the shared styles, accent colour, scaling, links and dragging
    Window LoadDialog(string resource)
    {
        string styles = Regex.Match(Resource("settings.xaml"), "<Window.Resources>(.*?)</Window.Resources>", RegexOptions.Singleline).Groups[1].Value;
        string pill = Regex.Match(islandXamlText, "<Style x:Key=\"PillBtn\".*?</Style>", RegexOptions.Singleline).Value;
        var w = (Window)XamlReader.Parse(Resource(resource).Replace("%STYLES%", styles).Replace("%PILLBTN%", pill));
        w.Resources.Add("Accent", accent);
        var root = (FrameworkElement)w.FindName("DRoot");
        if (Math.Abs(islandScale - 1.0) > 0.01) root.LayoutTransform = new ScaleTransform(islandScale, islandScale);
        w.MaxHeight = SystemParameters.WorkArea.Height;
        ((FrameworkElement)w.FindName("DTitleBar")).MouseLeftButtonDown += delegate { try { w.DragMove(); } catch { } };
        w.AddHandler(Hyperlink.RequestNavigateEvent, new System.Windows.Navigation.RequestNavigateEventHandler((s, e) =>
        {
            try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
            e.Handled = true;
        }));
        return w;
    }

    // ================================================================ welcome (first run)
    Window welcomeWin;

    void OpenWelcome()
    {
        if (welcomeWin != null) { welcomeWin.Activate(); return; }
        var w = LoadDialog("welcome.xaml");
        w.Closed += delegate { welcomeWin = null; };
        Func<string, CheckBox> sw = n => (CheckBox)w.FindName(n);
        var map = new[]
        {
            Tuple.Create("useLocation", "WUseLocation"), Tuple.Create("lyricsOnline", "WLyricsOnline"),
            Tuple.Create("downloads", "WDownloads"), Tuple.Create("screenshots", "WShots"), Tuple.Create("privacyDot", "WPrivDot")
        };
        foreach (var m in map) sw(m.Item2).IsChecked = settings.Bool(m.Item1);
        sw("WStartup").IsChecked = true;
        var start = (Button)w.FindName("WStart");
        start.Background = accent; start.Foreground = Dark;
        ((Button)w.FindName("WPrivacy")).Click += delegate { Safe(() => OpenAbout(true)); };
        start.Click += delegate
        {
            if (welcomeWin != w) return;   // already done (a second click or Enter while closing)
            Safe(() =>
            {
                foreach (var m in map) settings.Set(m.Item1, sw(m.Item2).IsChecked == true);
                settings.Set("welcomed", true);
                settings.Save();
                ReloadLyrics();   // the song playing now can be looked up
                bool startup = sw("WStartup").IsChecked == true;
                if (startup != IslandTask.IsEnabled()) IslandTask.SetEnabled(startup);
                Program.Event("welcome done");
                w.Close();
                // say hello: open the notch for a moment
                wxNext = DateTime.MinValue;
                Expand();
                leaveTimer.Stop();
                var hello = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                hello.Tick += delegate { hello.Stop(); if (isExpanded && !CursorOverIsland()) Collapse(); };
                hello.Start();
            });
        };
        w.KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Enter) start.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
        welcomeWin = w;
        w.Show();
        w.Activate();
    }

    // nothing that reaches the internet or watches folders happens until the welcome is done
    bool Welcomed { get { return settings.Bool("welcomed"); } }

    // ================================================================ about
    Window aboutWin;

    void OpenAbout() { OpenAbout(false); }

    void OpenAbout(bool privacy)
    {
        if (aboutWin != null && aboutWin.IsVisible) aboutWin.Close();
        var w = LoadDialog("about.xaml");
        ((TextBlock)w.FindName("AVersion")).Text = "Version " + AppInfo.Version;
        ((TextBlock)w.FindName("AAuthor")).Text = "Made by " + AppInfo.Author + ".";
        if (AppInfo.DonateUrl != "")
        {
            ((Hyperlink)w.FindName("ASupportLink")).NavigateUri = new Uri(AppInfo.DonateUrl);
            ((TextBlock)w.FindName("ASupport")).Visibility = Visibility.Visible;
        }
        ((Button)w.FindName("AClose")).Click += delegate { w.Close(); };
        ((Button)w.FindName("ADiag")).Click += delegate { Safe(() => CopyDiagnostics(w)); };
        w.KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Escape) w.Close(); };
        if (privacy)
            w.ContentRendered += delegate { ((FrameworkElement)w.FindName("APrivacyHead")).BringIntoView(new Rect(0, 0, 1, 400)); };
        aboutWin = w;
        w.Show();
        w.Activate();
    }
}
