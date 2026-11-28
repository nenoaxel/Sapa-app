// The notch window: compact pill, expanded pages, theme, media, equalizer, glass,
// pop-ups, full-screen hiding, monitor changes and the right-click menu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;
using WinForms = System.Windows.Forms;

partial class Island
{
    readonly IslandSettings settings = new IslandSettings();
    Window win;
    Grid root;
    string islandXamlText;

    // elements from island.xaml
    Border Shadow, IslandBorder, CArt, ArtHolder, HudTrack, HudFill;
    Grid Compact, Expanded, Hud;
    TextBlock CTime, CBatt, CTimerIcon, CTimerText, ArtIcon, TTitle, TArtist, ETime, EDate, EStats, HudIcon, HudLabel, HudText;
    StackPanel CBars, EBars, MBars, CTimerBox, Dots;
    Button BPrev, BPlay, BNext;
    Canvas Pages;

    // theme brushes: unfrozen so they can be recolored to match the wallpaper
    readonly SolidColorBrush accent = new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xEC));
    readonly SolidColorBrush subBrush = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255));
    readonly SolidColorBrush edgeBrush = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255));
    readonly SolidColorBrush fillBrush = new SolidColorBrush(Colors.Black);
    static readonly SolidColorBrush Dark = Frozen(Color.FromRgb(0x12, 0x12, 0x14));
    static readonly SolidColorBrush Green = Frozen(Color.FromRgb(0x30, 0xD1, 0x58));
    static readonly SolidColorBrush Red = Frozen(Color.FromRgb(0xFF, 0x45, 0x3A));
    static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    double sysDpi = 1.0, islandScale = 1.0;
    bool isExpanded, playing, hasBattery, hudOn, fsHidden;
    Color themeColor = Color.FromRgb(0x8A, 0x93, 0x9E);
    string themeQuick;
    int tick;

    readonly DispatcherTimer mainTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer leaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
    readonly DispatcherTimer expandRefresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(460) };
    readonly DispatcherTimer eqTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
    readonly DispatcherTimer glassTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    readonly DispatcherTimer fsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer volTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
    readonly DispatcherTimer hudTimer = new DispatcherTimer();

    T F<T>(string name) where T : class { return win.FindName(name) as T; }

    // ================================================================ startup
    public void Start()
    {
        var asm = Assembly.GetExecutingAssembly();
        using (var r = new StreamReader(asm.GetManifestResourceStream("island.xaml"))) islandXamlText = r.ReadToEnd();
        win = (Window)XamlReader.Parse(islandXamlText);
        root = (Grid)win.Content;

        Shadow = F<Border>("Shadow"); IslandBorder = F<Border>("Island"); CArt = F<Border>("CArt");
        ArtHolder = F<Border>("ArtHolder"); HudTrack = F<Border>("HudTrack"); HudFill = F<Border>("HudFill");
        Compact = F<Grid>("Compact"); Expanded = F<Grid>("Expanded"); Hud = F<Grid>("Hud");
        CTime = F<TextBlock>("CTime"); CBatt = F<TextBlock>("CBatt"); CTimerIcon = F<TextBlock>("CTimerIcon");
        CTimerText = F<TextBlock>("CTimerText"); ArtIcon = F<TextBlock>("ArtIcon"); TTitle = F<TextBlock>("TTitle");
        TArtist = F<TextBlock>("TArtist"); ETime = F<TextBlock>("ETime"); EDate = F<TextBlock>("EDate");
        EStats = F<TextBlock>("EStats"); HudIcon = F<TextBlock>("HudIcon"); HudLabel = F<TextBlock>("HudLabel");
        HudText = F<TextBlock>("HudText");
        CBars = F<StackPanel>("CBars"); EBars = F<StackPanel>("EBars"); MBars = F<StackPanel>("MBars");
        CTimerBox = F<StackPanel>("CTimerBox"); Dots = F<StackPanel>("Dots");
        BPrev = F<Button>("BPrev"); BPlay = F<Button>("BPlay"); BNext = F<Button>("BNext");
        Pages = F<Canvas>("Pages");

        // WPF draws at the sign-in ("system") DPI; correct for the current main screen's DPI
        try { sysDpi = IslandNative.GetDpiForSystem() / 96.0; } catch { }
        var pb = WinForms.Screen.PrimaryScreen.Bounds;
        islandScale = IslandNative.DpiAt(pb.X + 5, pb.Y + 5) / 96.0 / sysDpi;
        if (Math.Abs(islandScale - 1.0) > 0.01)
        {
            root.LayoutTransform = new ScaleTransform(islandScale, islandScale);
            win.Width *= islandScale;
            win.Height *= islandScale;
        }
        win.Left = SystemParameters.WorkArea.Left + (SystemParameters.PrimaryScreenWidth - win.Width) / 2;
        win.Top = 0;

        win.SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(win).Handle;
            int ex = IslandNative.GetWindowLong(h, -20);
            IslandNative.SetWindowLong(h, -20, ex | 0x80 | 0x08000000);   // tool window, never steals focus
            var src = HwndSource.FromHwnd(h);
            if (src != null) src.AddHook(WndHook);                      // touchpad sideways swipes
            if (settings.Bool("glass")) IslandGlass.HideFromCapture(h, true);
        };

        IslandBorder.Background = fillBrush;
        IslandBorder.BorderBrush = edgeBrush;
        foreach (var t in new[] { TArtist, EDate, EStats, ArtIcon }) t.Foreground = subBrush;

        BuildEqualizer();
        BuildPages();
        BuildLyrics();
        BuildPrivacy();
        BuildShelf();
        BuildDownloads();
        BuildScreenshots();
        BuildHome();
        BuildSeekBar();
        BuildTimer();
        BuildHud();
        BuildMenu();
        WireInteraction();

        mainTimer.Tick += delegate { Safe(MainTick); };
        leaveTimer.Tick += delegate
        {
            leaveTimer.Stop();
            if (IslandBorder.ContextMenu != null && IslandBorder.ContextMenu.IsOpen) return;
            if (!isExpanded) return;
            // after a file drop/drag the mouse may still be over the island without a fresh MouseEnter
            if (CursorOverIsland()) { leaveTimer.Start(); return; }
            Collapse();
        };
        expandRefresh.Tick += delegate { expandRefresh.Stop(); RequestMedia(); };
        eqTimer.Tick += delegate { Safe(UpdateEqualizer); };
        glassTimer.Tick += delegate { Safe(UpdateGlass); };
        fsTimer.Tick += delegate { Safe(CheckFullscreen); };
        volTimer.Tick += delegate { Safe(CheckVolume); };
        hudTimer.Tick += delegate { hudTimer.Stop(); HideHud(false); };

        Program.Event("features: second clock " + (settings.Bool("homeOn") ? "on (" + settings.Str("homeTz") + ", " + settings.Str("homeCurrency") + ")" : "off") +
                      ", glass " + settings.Bool("glass") + ", accent sync " + settings.Bool("syncAccent") + ", shelf items " + shelf.Count);
        UpdateClock();
        Safe(() => UpdateTheme(false));
        Safe(UpdateStats);
        RequestMedia();
        IslandBorder.Width = CompactWidth();
        if (settings.Bool("glass")) SetGlass(true);
        screenSig = ScreenSignature();
        try { IslandSpectrum.Start(); } catch { }
        mainTimer.Start();
        fsTimer.Start();
        volTimer.Start();
        win.Show();
        if (Environment.GetEnvironmentVariable("DI_PREVIEW") == "1") StartPreview();
    }

    static void Safe(Action a) { try { a(); } catch (Exception ex) { Program.Log(ex.ToString()); } }

    void MainTick()
    {
        tick++;
        UpdateClock();
        WatchScreens();
        PollPrivacy();
        UpdateHome();
        if (settings.Bool("glass")) UpdateGlassArea();
        if (tick % 2 == 0) { RequestMedia(); UpdateStats(); }
        if (tick % 5 == 0) UpdateTheme(false);
        PollWeather();
        UpdateDayPage();
        // re-assert top-most every so often (taskbar / other overlays can bump it)
        if (tick % 10 == 0 && !isExpanded) { win.Topmost = false; win.Topmost = true; }
    }

    // ================================================================ helpers
    void SetIslandSize(double w, double h)
    {
        var ease = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
        var dur = new Duration(TimeSpan.FromMilliseconds(440));
        IslandBorder.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w, dur) { EasingFunction = ease });
        IslandBorder.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(h, dur) { EasingFunction = ease });
    }

    static void Fade(UIElement el, double to, int ms, int delay)
    {
        el.IsHitTestVisible = to > 0;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            BeginTime = TimeSpan.FromMilliseconds(delay)
        });
    }

    static void AnimateBrush(SolidColorBrush b, Color c)
    {
        b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, new Duration(TimeSpan.FromMilliseconds(900))));
    }

    static Color Mix(Color a, Color b, double t, byte alpha)
    {
        return Color.FromArgb(alpha, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    double CompactWidth()
    {
        double extra = privOn ? 12 : 0;   // room for the camera/mic dot
        if (LyricMode) return 400 + extra;
        if (playing) return 230 + extra;
        if (tm.Active) return 190 + extra;
        if (hasBattery) return 170 + extra;
        return 130 + extra;
    }

    // ================================================================ expand / collapse
    void WireInteraction()
    {
        IslandBorder.MouseEnter += delegate { leaveTimer.Stop(); if (!isExpanded) Expand(); };
        IslandBorder.MouseLeave += delegate { leaveTimer.Start(); };
        BPlay.Click += delegate { if (IslandMedia.HasSession) { IslandMedia.TogglePlayPause(); playing = !playing; ApplyPlayState(); RequestMediaSoon(); } };
        BNext.Click += delegate { IslandMedia.Next(); RequestMediaSoon(); };
        BPrev.Click += delegate { IslandMedia.Previous(); RequestMediaSoon(); };
        WirePaging();
    }

    void Expand()
    {
        isExpanded = true;
        if (hudOn) HideHud(true);
        SetIslandSize(440, 196);
        // just downloaded something: open on the Shelf so it can be dragged out right away
        if ((DateTime.Now - lastDownloadAt).TotalSeconds < 10 && page != ShelfPage) ShowPage(ShelfPage);
        seekTimer.Start();
        Fade(Compact, 0, 100, 0);
        Fade(Expanded, 1, 220, 120);
        // refresh track info once the open animation is done, so it can't delay the animation
        expandRefresh.Stop(); expandRefresh.Start();
    }

    void Collapse()
    {
        isExpanded = false;
        seekTimer.Stop();
        SetIslandSize(CompactWidth(), 36);
        Fade(Expanded, 0, 120, 0);
        Fade(Compact, 1, 200, 160);
    }

    // ================================================================ clock & stats
    void UpdateClock()
    {
        var now = DateTime.Now;
        CTime.Text = now.ToString("t");
        ETime.Text = now.ToString("t");
        EDate.Text = now.ToString("ddd, MMM d");
    }

    PerformanceCounter cpu;
    bool cpuTried;
    double cpuVal = -1;

    void UpdateStats()
    {
        if (!cpuTried)
        {
            cpuTried = true;
            foreach (var c in new[] { new[] { "Processor Information", "% Processor Utility" }, new[] { "Processor", "% Processor Time" } })
            {
                try { cpu = new PerformanceCounter(c[0], c[1], "_Total"); cpu.NextValue(); break; } catch { cpu = null; }
            }
        }
        var parts = new List<string>();
        if (cpu != null) { try { cpuVal = cpu.NextValue(); parts.Add(string.Format("CPU {0:0}%", cpuVal)); } catch { } }
        ulong total, avail;
        if (IslandSys.Memory(out total, out avail)) parts.Add(string.Format("RAM {0:0}%", 100.0 * (1 - (double)avail / total)));

        var ps = WinForms.SystemInformation.PowerStatus;
        bool had = hasBattery;
        hasBattery = ((int)ps.BatteryChargeStatus & 128) == 0;   // NoSystemBattery / Unknown
        int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
        bool charging = ps.PowerLineStatus == WinForms.PowerLineStatus.Online;
        if (hasBattery)
        {
            string bolt = charging ? "⚡" : "";
            CBatt.Text = bolt + pct + "%";
            CBatt.Foreground = charging ? (Brush)accent : pct <= 20 ? (Brush)Brushes.OrangeRed : new SolidColorBrush(Color.FromArgb(0xCC, 255, 255, 255));
            parts.Add("BAT " + bolt + pct + "%");
        }
        EStats.Text = string.Join("  ·  ", parts);
        UpdateSystemPage(hasBattery, pct, charging, total, avail);
        if (hasBattery) WatchBattery(charging, pct);
        if (had != hasBattery) ApplyPlayState();
    }

    // ================================================================ media
    bool mediaBusy;
    DateTimeOffset tlAt;
    TimeSpan tlPos, tlEnd;

    void RequestMedia()
    {
        if (mediaBusy) return;
        mediaBusy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            MediaSnapshot snap = null;
            try { snap = IslandMedia.Read(); } catch { }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                mediaBusy = false;
                if (snap != null) Safe(() => ApplyMedia(snap));
            }));
        });
    }

    void RequestMediaSoon()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        t.Tick += delegate { t.Stop(); RequestMedia(); };
        t.Start();
    }

    void ApplyMedia(MediaSnapshot s)
    {
        playing = s.HasSession && s.Playing;
        tlPos = s.Pos; tlEnd = s.End; tlAt = s.At;
        if (!s.HasSession)
        {
            if (s.TrackChanged)
            {
                TTitle.Text = "Nothing playing";
                TArtist.Text = "Play some music to see it here";
                SetArt(null);
            }
        }
        else if (s.TrackChanged)
        {
            TTitle.Text = s.Title != "" ? s.Title : "Unknown title";
            TArtist.Text = s.Artist != "" ? s.Artist : s.App;
            SetArt(s.Thumb);
        }
        if (s.TrackChanged) ApplyMediaKind(s);
        OnMediaForLyrics(s);
        ApplyPlayState();
    }

    void SetArt(byte[] bytes)
    {
        BitmapImage bmp = null;
        if (bytes != null && bytes.Length > 0)
        {
            try
            {
                bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 128;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
            }
            catch { bmp = null; }
        }
        if (bmp != null)
        {
            var brush = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            ArtHolder.Background = brush;
            CArt.Background = brush;
            ArtIcon.Visibility = Visibility.Hidden;
        }
        else
        {
            ArtHolder.Background = null;
            CArt.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E));
            ArtIcon.Visibility = Visibility.Visible;
        }
    }

    void ApplyPlayState()
    {
        BPlay.Content = playing ? "" : "";
        bool tmOn = tm.Active;
        CArt.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        // a running/paused timer takes the right-hand slot, like an iPhone live activity
        CBars.Visibility = playing && !tmOn ? Visibility.Visible : Visibility.Collapsed;
        CBatt.Visibility = !playing && !tmOn && hasBattery ? Visibility.Visible : Visibility.Collapsed;
        CTimerBox.Visibility = tmOn ? Visibility.Visible : Visibility.Collapsed;
        EBars.Opacity = playing ? 1 : 0;
        MBars.Opacity = playing ? 0.16 : 0;
        if (playing) eqTimer.Start(); else { eqTimer.Stop(); ResetEqualizer(); }
        bool hasSession = IslandMedia.HasSession;
        BPrev.IsEnabled = hasSession; BPlay.IsEnabled = hasSession; BNext.IsEnabled = hasSession;
        UpdateLyricMode();
    }

    // ================================================================ equalizer (real spectrum)
    List<ScaleTransform> eqCompact, eqMusic, eqBack;

    List<ScaleTransform> NewEqBars(StackPanel panel, int count, double barW, double gap, double originY)
    {
        var list = new List<ScaleTransform>();
        for (int i = 0; i < count; i++)
        {
            var st = new ScaleTransform(1, 0.12);
            panel.Children.Add(new Shapes.Rectangle
            {
                Width = barW,
                RadiusX = Math.Min(3.0, barW / 2), RadiusY = Math.Min(3.0, barW / 2),
                Margin = new Thickness(gap / 2, 0, gap / 2, 0),
                Fill = accent,
                RenderTransformOrigin = new Point(0.5, originY),
                RenderTransform = st
            });
            list.Add(st);
        }
        return list;
    }

    void BuildEqualizer()
    {
        eqCompact = NewEqBars(CBars, 5, 2.6, 2.4, 0.5);   // small pill, centered like iPhone
        eqMusic = NewEqBars(EBars, 6, 3.4, 2.6, 0.5);     // next to the song title
        eqBack = NewEqBars(MBars, 40, 7, 4, 1.0);         // faint full-width equalizer behind the music page
    }

    static void SetEqGroup(List<ScaleTransform> group, float[] bands)
    {
        int n = group.Count, m = bands.Length;
        for (int i = 0; i < n; i++)
        {
            int a = i * m / n, z = Math.Max(a + 1, (i + 1) * m / n);
            double s = 0;
            for (int k = a; k < z; k++) s += bands[k];
            group[i].ScaleY = 0.12 + 0.88 * (s / (z - a));
        }
    }

    void ResetEqualizer()
    {
        foreach (var g in new[] { eqCompact, eqMusic, eqBack }) foreach (var st in g) st.ScaleY = 0.12;
    }

    double eqLevel, eqPhase;

    void UpdateEqualizer()
    {
        float[] bands = IslandSpectrum.Available ? IslandSpectrum.Bands(40) : null;
        if (bands == null)
        {
            // no loopback capture available: shape the overall speaker level instead
            double target = Math.Min(1.0, Math.Sqrt(IslandAudio.Peak()) * 1.15);
            eqLevel = target > eqLevel ? target : eqLevel * 0.85 + target * 0.15;
            eqPhase += 0.17;
            bands = new float[40];
            for (int i = 0; i < 40; i++)
                bands[i] = (float)(eqLevel * (0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(eqPhase * (0.7 + (i % 7) * 0.13) + i))));
        }
        if (isExpanded)
        {
            SetEqGroup(eqMusic, bands);
            if (page == 0) SetEqGroup(eqBack, bands);
        }
        else SetEqGroup(eqCompact, bands);
    }

    // ================================================================ theme
    void UpdateTheme(bool force)
    {
        string quick = IslandTheme.Fingerprint();
        if (!force && quick == themeQuick) return;
        themeQuick = quick;
        string src = IslandTheme.WallpaperSource();
        Color? col = null;
        if (src != null) { try { col = IslandTheme.Accent(src); } catch { } }
        var glow = (System.Windows.Media.Effects.DropShadowEffect)Shadow.Effect;
        if (col.HasValue)
        {
            var c = col.Value;
            AnimateBrush(accent, c);
            AnimateBrush(subBrush, Mix(Colors.White, c, 0.3, 0xB0));
            AnimateBrush(edgeBrush, Color.FromArgb(0x55, c.R, c.G, c.B));
            AnimateBrush(fillBrush, Mix(Colors.Black, c, 0.06, 255));
            glow.Color = c; glow.Opacity = 0.4;
            themeColor = c;
        }
        else
        {
            // grayscale wallpaper: clean monochrome
            AnimateBrush(accent, Color.FromRgb(0xEC, 0xEC, 0xEC));
            AnimateBrush(subBrush, Color.FromArgb(0x99, 255, 255, 255));
            AnimateBrush(edgeBrush, Color.FromArgb(0x26, 255, 255, 255));
            AnimateBrush(fillBrush, Colors.Black);
            glow.Color = Colors.Black; glow.Opacity = 0.55;
            themeColor = Color.FromRgb(0x8A, 0x93, 0x9E);
        }
        if (settings.Bool("syncAccent")) { try { IslandTheme.SetAccent(themeColor); } catch { } }
    }

    // ================================================================ glass
    readonly ImageBrush glassBrush = new ImageBrush { Stretch = Stretch.None, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Top };
    int glassSeen = -1;

    // tells the background capture thread where the island is (expanded area: 440x196, centered, 8 from the top)
    void UpdateGlassArea()
    {
        if (!root.IsVisible) return;
        var p1 = root.PointToScreen(new Point(60, 8));
        var p2 = root.PointToScreen(new Point(500, 204));
        IslandGlass.SetArea((int)p1.X, (int)p1.Y, (int)(p2.X - p1.X), (int)(p2.Y - p1.Y), 440.0, 196.0);
        var t = fillBrush.Color;
        IslandGlass.SetTint(t.R, t.G, t.B, 0.6);
    }

    void UpdateGlass()
    {
        int v = IslandGlass.Version;
        if (v == glassSeen) return;
        glassSeen = v;
        glassBrush.ImageSource = IslandGlass.Latest;
    }

    void SetGlass(bool on)
    {
        var h = new WindowInteropHelper(win).Handle;
        if (h != IntPtr.Zero) { try { IslandGlass.HideFromCapture(h, on); } catch { } }
        if (on)
        {
            IslandBorder.Background = glassBrush;
            try { UpdateGlassArea(); } catch { }
            IslandGlass.Start();
            glassTimer.Start();
        }
        else
        {
            IslandGlass.Stop();
            glassTimer.Stop();
            IslandBorder.Background = fillBrush;
        }
    }

    // ================================================================ pop-ups (volume, charging, low battery)
    readonly ScaleTransform hudScale = new ScaleTransform(0, 1);

    void BuildHud() { HudFill.RenderTransform = hudScale; }

    // frac: 0..1 draws a bar; null shows label instead
    void ShowHud(string glyph, Brush iconBrush, string label, double? frac, string text, Brush barBrush, int ms)
    {
        if (isExpanded || fsHidden) return;
        if (HudThumb != null) HudThumb.Visibility = Visibility.Collapsed;   // only the screenshot pop-up shows a picture
        HudIcon.Visibility = Visibility.Visible;
        HudIcon.Text = glyph;
        HudIcon.Foreground = iconBrush;
        HudText.Text = text;
        if (frac.HasValue)
        {
            HudLabel.Visibility = Visibility.Collapsed; HudTrack.Visibility = Visibility.Visible;
            HudFill.Background = barBrush;
            hudScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(Math.Max(0, Math.Min(1, frac.Value)), new Duration(TimeSpan.FromMilliseconds(140))));
        }
        else
        {
            HudTrack.Visibility = Visibility.Collapsed; HudLabel.Visibility = Visibility.Visible;
            HudLabel.Text = label;
        }
        if (!hudOn)
        {
            hudOn = true;
            SetIslandSize(280, 36);
            Fade(Compact, 0, 90, 0);
            Fade(Hud, 1, 160, 70);
        }
        hudTimer.Stop();
        hudTimer.Interval = TimeSpan.FromMilliseconds(ms);
        hudTimer.Start();
    }

    void HideHud(bool instant)
    {
        if (!hudOn) return;
        hudOn = false;
        hudTimer.Stop();
        if (instant) { Hud.BeginAnimation(UIElement.OpacityProperty, null); Hud.Opacity = 0; return; }
        Fade(Hud, 0, 120, 0);
        if (!isExpanded)
        {
            Fade(Compact, 1, 180, 120);
            SetIslandSize(CompactWidth(), 36);
        }
    }

    string lastVol;

    void CheckVolume()
    {
        bool muted;
        float v = IslandVolume.Read(out muted);
        if (v < 0) return;
        int pct = (int)Math.Round(v * 100);
        string key = pct + "|" + muted;
        if (lastVol != null && key != lastVol)
        {
            string glyph = muted || pct == 0 ? "" : pct < 34 ? "" : pct < 67 ? "" : "";
            ShowHud(glyph, Brushes.White, "", muted ? 0 : v, muted ? "Muted" : pct.ToString(), accent, 1600);
        }
        lastVol = key;
    }

    bool battKnown, battCharging;
    int battWarned = 100;

    // plugging in / unplugging, and crossing 20% / 10% while on battery
    void WatchBattery(bool charging, int pct)
    {
        if (!battKnown) { battKnown = true; battCharging = charging; return; }
        string pctText = pct + "%";
        string battGlyph = ((char)(0xE850 + (int)Math.Round(pct / 10.0))).ToString();   // battery 0..10
        if (charging && !battCharging)
        {
            ShowHud("", Green, "", pct / 100.0, pctText, Green, 2400);   // lightning bolt
            battWarned = 100;
        }
        else if (!charging && battCharging)
        {
            ShowHud(battGlyph, Brushes.White, "On battery", null, pctText, null, 2000);
        }
        else if (!charging)
        {
            foreach (int level in new[] { 20, 10 })
            {
                if (pct <= level && battWarned > level)
                {
                    battWarned = level;
                    ShowHud(battGlyph, Red, "", pct / 100.0, pctText, Red, 3500);
                    break;
                }
            }
        }
        battCharging = charging;
    }

    // ================================================================ hide during full-screen apps
    readonly TranslateTransform hideShift = new TranslateTransform();

    void CheckFullscreen()
    {
        if (root.RenderTransform != hideShift) root.RenderTransform = hideShift;
        var b = WinForms.Screen.PrimaryScreen.Bounds;
        bool fs = settings.Bool("hideFullscreen") &&
                  IslandFullscreen.CoversScreen(b.X, b.Y, b.Width, b.Height, (uint)Process.GetCurrentProcess().Id);
        SetHidden(fs);
    }

    void SetHidden(bool hide)
    {
        if (hide == fsHidden) return;
        fsHidden = hide;
        if (hide && isExpanded) Collapse();
        // slide up off the top edge and fade, like it tucks into the bezel
        hideShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(hide ? -70 : 0, new Duration(TimeSpan.FromMilliseconds(380)))
        {
            EasingFunction = new CubicEase { EasingMode = hide ? EasingMode.EaseIn : EasingMode.EaseOut }
        });
        root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(hide ? 0 : 1, new Duration(TimeSpan.FromMilliseconds(300))));
        root.IsHitTestVisible = !hide;
        // nothing to see while hidden, so stop capturing the screen for the glass
        if (settings.Bool("glass")) { if (hide) IslandGlass.Stop(); else IslandGlass.Start(); }
    }

    // ================================================================ monitor plug / unplug
    // Screens and DPI are decided at startup, so when the setup changes the island restarts itself.
    string screenSig;
    string pendingSig;
    DateTime pendingSince;

    static string ScreenSignature()
    {
        return WinForms.SystemInformation.MonitorCount + "|" + WinForms.SystemInformation.VirtualScreen + "|" + WinForms.SystemInformation.PrimaryMonitorSize;
    }

    void WatchScreens()
    {
        string sig = ScreenSignature();
        if (sig == screenSig) { pendingSig = null; return; }
        // wait until the new setup has been stable for ~3s (plugging in fires several changes)
        if (pendingSig != sig) { pendingSig = sig; pendingSince = DateTime.Now; return; }
        if ((DateTime.Now - pendingSince).TotalSeconds >= 3) Restart();
    }

    void Restart()
    {
        Program.Event("screens changed (" + ScreenSignature() + "), restarting island");
        try { Program.IslandMutex.ReleaseMutex(); Program.IslandMutex.Dispose(); } catch { }
        try { Process.Start(new ProcessStartInfo(Program.ExePath) { UseShellExecute = false }); } catch { }
        Application.Current.Shutdown();
    }

    // ================================================================ touchpad sideways swipe
    IntPtr WndHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x020E)   // WM_MOUSEHWHEEL
        {
            int d = (short)((w.ToInt64() >> 16) & 0xFFFF);
            StepPageByWheel(d);
            handled = true;
            return (IntPtr)1;
        }
        return IntPtr.Zero;
    }

    // ================================================================ right-click menu
    readonly List<MenuItem> toggleItems = new List<MenuItem>();
    MenuItem miStart;

    void ApplySetting(string key, bool on)
    {
        switch (key)
        {
            case "syncAccent": if (on) IslandTheme.SetAccent(themeColor); else IslandTheme.RestoreAccent(); break;
            case "glass": SetGlass(on); break;
            case "hideFullscreen": if (!on) SetHidden(false); break;
            case "lyrics": UpdateLyricMode(); break;
        }
    }

    MenuItem NewToggle(string header, string key)
    {
        var mi = new MenuItem { Header = header, IsCheckable = true, IsChecked = settings.Bool(key), Tag = key };
        mi.Click += delegate
        {
            Safe(() =>
            {
                settings.Set(key, mi.IsChecked);
                settings.Save();
                ApplySetting(key, mi.IsChecked);
            });
        };
        toggleItems.Add(mi);
        return mi;
    }

    void SyncMenuChecks()
    {
        foreach (var mi in toggleItems) mi.IsChecked = settings.Bool((string)mi.Tag);
        miStart.IsChecked = IslandTask.IsEnabled();
    }

    void BuildMenu()
    {
        var menu = new ContextMenu();
        var miSettings = new MenuItem { Header = "Settings...", FontWeight = FontWeights.SemiBold };
        miSettings.Click += delegate { Safe(OpenSettings); };
        menu.Items.Add(miSettings);
        menu.Items.Add(new Separator());
        menu.Items.Add(NewToggle("Glass effect", "glass"));
        menu.Items.Add(NewToggle("Hide during full-screen apps", "hideFullscreen"));
        menu.Items.Add(NewToggle("Show lyrics in the notch", "lyrics"));
        menu.Items.Add(NewToggle("Pop up finished downloads", "downloads"));
        menu.Items.Add(NewToggle("Pop up new screenshots", "screenshots"));
        menu.Items.Add(NewToggle("Warn about bad air quality", "airWarn"));
        var miSync = new MenuItem { Header = "Sync lyrics for this song..." };
        miSync.Click += delegate { Safe(OpenSyncLyrics); };
        menu.Items.Add(miSync);
        var miLyrics = new MenuItem { Header = "Open lyrics folder" };
        miLyrics.Click += delegate { Safe(OpenLyricsFolder); };
        menu.Items.Add(miLyrics);
        menu.Items.Add(NewToggle("Sync Windows accent color", "syncAccent"));
        menu.Items.Add(new Separator());
        var miTheme = new MenuItem { Header = "Match wallpaper colors now" };
        miTheme.Click += delegate { Safe(() => UpdateTheme(true)); };
        menu.Items.Add(miTheme);
        miStart = new MenuItem { Header = "Start with Windows", IsCheckable = true };
        miStart.IsChecked = IslandTask.IsEnabled();
        miStart.Click += delegate { Safe(() => IslandTask.SetEnabled(miStart.IsChecked)); };
        menu.Items.Add(miStart);
        menu.Items.Add(new Separator());
        var miClose = new MenuItem { Header = "Close " + AppInfo.Name };
        miClose.Click += delegate
        {
            // tell the keeper this was on purpose, so it doesn't relaunch until the next sign-in
            try { File.WriteAllText(Path.Combine(IslandSettings.DataDir, "user-closed.flag"), DateTime.Now.ToString("s")); } catch { }
            Program.Event("closed from the menu");
            Application.Current.Shutdown();
        };
        menu.Items.Add(miClose);
        menu.Closed += delegate { leaveTimer.Start(); };
        IslandBorder.ContextMenu = menu;
    }
}

// memory figures without WinForms/VisualBasic
static class IslandSys
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    class MEMORYSTATUSEX
    {
        public uint dwLength = 64, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx([System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] MEMORYSTATUSEX m);

    public static bool Memory(out ulong total, out ulong avail)
    {
        var m = new MEMORYSTATUSEX();
        bool ok = GlobalMemoryStatusEx(m);
        total = m.ullTotalPhys; avail = m.ullAvailPhys;
        return ok && total > 0;
    }
}

// "Start with Windows" = the "Sapa" scheduled task (sign-in, unlock, and every 5 minutes as a safety
// net) running this exe with --keep
static class IslandTask
{
    static string Run(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode == 0 ? o : null;
        }
    }

    public static bool IsEnabled() { bool exists; return IsEnabled(AppInfo.Name, out exists); }

    public static bool IsEnabled(string task, out bool exists)
    {
        exists = false;
        try
        {
            string o = Run("/Query /TN \"" + task + "\" /FO CSV /NH");
            exists = o != null;
            return o != null && o.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) < 0;
        }
        catch { return false; }
    }

    public static void Delete(string task) { Run("/Delete /TN \"" + task + "\" /F"); }

    public static void SetEnabled(bool on)
    {
        if (Run("/Query /TN \"" + AppInfo.Name + "\"") == null)
        {
            if (on) Register();
            return;
        }
        Run("/Change /TN \"" + AppInfo.Name + "\" " + (on ? "/ENABLE" : "/DISABLE"));
    }

    // installer: (re)create the task for this exe's location and start the keeper now
    public static void Install()
    {
        Register();
        Run("/Run /TN \"" + AppInfo.Name + "\"");
    }

    static void Register()
    {
        string user = System.Security.SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
            "  <RegistrationInfo><Description>Starts " + AppInfo.Name + " at sign-in and keeps it running.</Description></RegistrationInfo>\n" +
            "  <Triggers>\n" +
            "    <LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger>\n" +
            "    <SessionStateChangeTrigger><Enabled>true</Enabled><StateChange>SessionUnlock</StateChange><UserId>" + user + "</UserId></SessionStateChangeTrigger>\n" +
            // safety net: every 5 minutes (ignored while the keeper is already running), e.g. after waking from sleep
            "    <TimeTrigger><Enabled>true</Enabled><StartBoundary>2026-01-01T00:00:00</StartBoundary><Repetition><Interval>PT5M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition></TimeTrigger>\n" +
            "  </Triggers>\n" +
            "  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n" +
            "  <Settings>\n" +
            "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\n" +
            "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\n" +
            "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\n" +
            "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\n" +
            "    <StartWhenAvailable>true</StartWhenAvailable>\n" +
            "  </Settings>\n" +
            "  <Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(Program.ExePath) + "</Command><Arguments>--keep</Arguments></Exec></Actions>\n" +
            "</Task>\n";
        string tmp = Path.Combine(Path.GetTempPath(), AppInfo.Id.ToLowerInvariant() + "-task.xml");
        File.WriteAllText(tmp, xml, System.Text.Encoding.Unicode);
        Run("/Create /TN \"" + AppInfo.Name + "\" /XML \"" + tmp + "\" /F");
        try { File.Delete(tmp); } catch { }
    }
}