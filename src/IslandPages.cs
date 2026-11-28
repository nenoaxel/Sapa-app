// Expanded pages (music / timer / weather / today / system), the Pomodoro timer, weather
// fetching, and the Settings window.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

class PomodoroState
{
    public string Mode = "focus";
    public double Total = 1500, Remaining = 1500;
    public DateTime EndAt;
    public bool Running, Active;
    public int Done;
    public DateTime Day = DateTime.Today;
    public string Note;
}

partial class Island
{
    // ================================================================ paging
    int page;
    const int PageCount = 7;
    const int TimerPage = 2;
    readonly TranslateTransform pageShift = new TranslateTransform();
    readonly List<Border> dotEls = new List<Border>();
    static readonly SolidColorBrush DimDot = Frozen(Color.FromArgb(0x55, 255, 255, 255));

    TextBlock PwIcon, PwCity, PwDesc, PwTemp, PwHiLo, PdNum, PdDow, PdMonth, PwSource;
    UniformGrid PwHours, PdWeek;
    StackPanel PsBars;

    void BuildPages()
    {
        PwIcon = F<TextBlock>("PwIcon"); PwCity = F<TextBlock>("PwCity"); PwDesc = F<TextBlock>("PwDesc");
        PwTemp = F<TextBlock>("PwTemp"); PwHiLo = F<TextBlock>("PwHiLo"); PwHours = F<UniformGrid>("PwHours");
        PdNum = F<TextBlock>("PdNum"); PdDow = F<TextBlock>("PdDow"); PdMonth = F<TextBlock>("PdMonth");
        PdWeek = F<UniformGrid>("PdWeek"); PsBars = F<StackPanel>("PsBars");
        PwSource = F<TextBlock>("PwSource");
        PwSource.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
        {
            e.Handled = true;   // a click, not the start of a page swipe
            var url = PwSource.Tag as string;
            if (url != null) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
        };

        Pages.RenderTransform = pageShift;
        foreach (var t in new[] { PwDesc, PwHiLo, PdMonth }) t.Foreground = subBrush;
        PdNum.Foreground = accent;
        for (int i = 0; i < PageCount; i++)
        {
            var d = new Border
            {
                Height = 6, Width = 6, CornerRadius = new CornerRadius(3),
                Margin = new Thickness(3, 4, 3, 4), Tag = i, Cursor = Cursors.Hand
            };
            Dots.Children.Add(d);
            dotEls.Add(d);
        }
        UpdateDots();
        UpdateDayPage();
    }

    void UpdateDots()
    {
        for (int i = 0; i < PageCount; i++)
        {
            bool on = i == page;
            dotEls[i].Background = on ? (Brush)accent : DimDot;
            dotEls[i].BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(on ? 18 : 6, new Duration(TimeSpan.FromMilliseconds(250))));
        }
    }

    void ShowPage(int i)
    {
        page = ((i % PageCount) + PageCount) % PageCount;
        pageShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-440.0 * page, new Duration(TimeSpan.FromMilliseconds(420)))
        {
            EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut }
        });
        UpdateDots();
    }

    // mouse wheel / touchpad scroll flip pages; small touchpad deltas add up
    int wheelAcc;
    DateTime wheelLast = DateTime.MinValue;

    void StepPageByWheel(int delta)
    {
        if (!isExpanded) return;
        wheelAcc += delta;
        if (Math.Abs(wheelAcc) < 100) return;
        if ((DateTime.Now - wheelLast).TotalMilliseconds < 320) { wheelAcc = 0; return; }
        int dir = wheelAcc > 0 ? 1 : -1;
        wheelAcc = 0;
        wheelLast = DateTime.Now;
        ShowPage(page + dir);
    }

    // drag sideways to swipe; a click on a dot jumps to that page
    bool dragging, dragMoved;
    double dragX;
    object dragSource;

    void WirePaging()
    {
        IslandBorder.MouseWheel += delegate (object s, MouseWheelEventArgs e) { StepPageByWheel(-e.Delta); e.Handled = true; };
        Expanded.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
        {
            dragging = true; dragMoved = false;
            dragX = e.GetPosition(Expanded).X;
            dragSource = e.OriginalSource;
            Expanded.CaptureMouse();
        };
        Expanded.MouseMove += delegate (object s, MouseEventArgs e)
        {
            if (!dragging) return;
            double dx = e.GetPosition(Expanded).X - dragX;
            if (Math.Abs(dx) > 6) dragMoved = true;
            if (dragMoved)
            {
                pageShift.BeginAnimation(TranslateTransform.XProperty, null);
                pageShift.X = -440.0 * page + dx * 0.85;
            }
        };
        Expanded.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            Expanded.ReleaseMouseCapture();
            double dx = e.GetPosition(Expanded).X - dragX;
            if (dragMoved)
            {
                if (dx < -60) ShowPage(page + 1);
                else if (dx > 60) ShowPage(page - 1);
                else ShowPage(page);
            }
            else
            {
                var b = dragSource as Border;
                if (b != null && b.Tag is int) ShowPage((int)b.Tag);
            }
        };
    }

    // ================================================================ weather page
    WeatherResult wx;
    bool wxBusy;
    DateTime wxNext = DateTime.MinValue;

    void PollWeather()
    {
        if (wxBusy || DateTime.Now < wxNext) return;
        string city = settings.Str("city"), unit = settings.Str("tempUnit");
        bool useLocation = settings.Bool("useLocation");
        if (city.Trim() == "" && !useLocation)
        {
            // location is off and no city chosen: nothing to look up
            wx = null;
            PwCity.Text = "Weather";
            PwDesc.Text = "Choose a city in Settings";
            PwTemp.Text = "--"; PwHiLo.Text = ""; PwHours.Children.Clear();
            wxNext = DateTime.Now.AddMinutes(1);
            return;
        }
        wxBusy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            WeatherResult r = null;
            try { r = IslandWeather.Fetch(city, unit, useLocation); } catch { }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                wxBusy = false;
                if (r != null) { wx = r; wxNext = DateTime.Now.AddMinutes(20); Safe(UpdateWeatherPage); }
                else { if (wx == null) PwDesc.Text = "Weather unavailable"; wxNext = DateTime.Now.AddMinutes(3); }
            }));
        });
    }

    void UpdateWeatherPage()
    {
        if (wx == null) return;
        string glyph, desc;
        IslandWeather.Look(wx.Code, wx.IsDay, out glyph, out desc);
        PwIcon.Text = glyph;
        PwCity.Text = wx.City != "" ? wx.City : "Weather";
        PwSource.Text = wx.Source == "Open-Meteo" || wx.Aqi < 0 ? wx.Source : wx.Source + " · Open-Meteo";
        PwSource.Tag = wx.SourceUrl;
        PwDesc.Inlines.Clear();
        PwDesc.Inlines.Add(new System.Windows.Documents.Run(desc));
        if (wx.Aqi >= 0)
        {
            uint rgb;
            string level = IslandWeather.AqiLevel(wx.Aqi, out rgb);
            var col = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            if (level.StartsWith("Unhealthy for")) level = "Unhealthy (sensitive)";
            PwDesc.Inlines.Add(new System.Windows.Documents.Run("  ·  Air "));
            PwDesc.Inlines.Add(new System.Windows.Documents.Run("● " + level + " " + wx.Aqi) { Foreground = col, FontWeight = FontWeights.SemiBold });
            WarnAir(wx.Aqi, level);
        }
        PwTemp.Text = wx.Temp.ToString("0") + "°";
        PwHiLo.Text = "H " + wx.Hi.ToString("0") + "°  L " + wx.Lo.ToString("0") + "°";
        PwHours.Children.Clear();
        foreach (var h in wx.Hours)
        {
            string hg, hd;
            IslandWeather.Look(h.Code, h.IsDay, out hg, out hd);
            var col = new StackPanel();
            col.Children.Add(new TextBlock { Text = h.Time.ToString("h tt").Replace(" ", ""), FontSize = 11, Foreground = subBrush, HorizontalAlignment = HorizontalAlignment.Center });
            col.Children.Add(new TextBlock { Text = hg, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) });
            col.Children.Add(new TextBlock { Text = h.Temp.ToString("0") + "°", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
            PwHours.Children.Add(col);
        }
    }

    // ================================================================ today page
    DateTime dayShown = DateTime.MinValue;

    void UpdateDayPage()
    {
        var today = DateTime.Today;
        if (dayShown == today) return;
        dayShown = today;
        var culture = CultureInfo.CurrentCulture;
        var fmt = culture.DateTimeFormat;
        int week = culture.Calendar.GetWeekOfYear(today, CalendarWeekRule.FirstFourDayWeek, fmt.FirstDayOfWeek);
        int daysInYear = DateTime.IsLeapYear(today.Year) ? 366 : 365;
        const string dot = "  ·  ";
        PdNum.Text = today.Day.ToString();
        PdDow.Text = today.ToString("dddd");
        // shorter now that home time sits on the right
        PdMonth.Text = today.ToString("MMMM yyyy") + dot + "Week " + week;

        PdWeek.Children.Clear();
        int first = (int)fmt.FirstDayOfWeek;
        var start = today.AddDays(-((((int)today.DayOfWeek) - first + 7) % 7));
        for (int i = 0; i < 7; i++)
        {
            var day = start.AddDays(i);
            bool isToday = day == today;
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = fmt.AbbreviatedDayNames[(int)day.DayOfWeek], FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Foreground = isToday ? (Brush)Dark : subBrush });
            sp.Children.Add(new TextBlock { Text = day.Day.ToString(), FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = isToday ? (Brush)Dark : Brushes.White });
            PdWeek.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12), Margin = new Thickness(3, 0, 3, 0), Padding = new Thickness(0, 7, 0, 7),
                Background = isToday ? (Brush)accent : new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)),
                Child = sp
            });
        }
    }

    // ================================================================ system page
    readonly Dictionary<string, Tuple<Border, Border, TextBlock>> sysRows = new Dictionary<string, Tuple<Border, Border, TextBlock>>();

    void SetSystemBar(string name, double pct, string text)
    {
        Tuple<Border, Border, TextBlock> row;
        if (!sysRows.TryGetValue(name, out row))
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            g.Children.Add(new TextBlock { Text = name, FontSize = 12.5, Foreground = subBrush, VerticalAlignment = VerticalAlignment.Center });
            var fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = accent, Width = 0 };
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), Child = fill };
            Grid.SetColumn(track, 1);
            g.Children.Add(track);
            var v = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(v, 2);
            g.Children.Add(v);
            PsBars.Children.Add(g);
            row = Tuple.Create(track, fill, v);
            sysRows[name] = row;
        }
        pct = Math.Max(0.0, Math.Min(100.0, pct));
        row.Item3.Text = text;
        double w = row.Item1.ActualWidth > 0 ? row.Item1.ActualWidth * pct / 100 : 230 * pct / 100;
        row.Item2.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w, new Duration(TimeSpan.FromMilliseconds(500))));
    }

    void UpdateSystemPage(bool battery, int pct, bool charging, ulong total, ulong avail)
    {
        if (cpuVal >= 0) SetSystemBar("CPU", cpuVal, cpuVal.ToString("0") + "%");
        if (total > 0)
        {
            double used = total - avail;
            SetSystemBar("Memory", 100.0 * used / total, string.Format("{0:0.0} / {1:0} GB", used / 1073741824.0, total / 1073741824.0));
        }
        if (battery) SetSystemBar("Battery", pct, (charging ? "⚡ " : "") + pct + "%");
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            double dUsed = drive.TotalSize - drive.AvailableFreeSpace;
            SetSystemBar("Disk", 100.0 * dUsed / drive.TotalSize, (drive.AvailableFreeSpace / 1073741824.0).ToString("0") + " GB free");
        }
        catch { }
    }

    // ================================================================ timer / pomodoro
    readonly PomodoroState tm = new PomodoroState();
    readonly Dictionary<string, string> tmLabels = new Dictionary<string, string> { { "focus", "FOCUS" }, { "short", "SHORT BREAK" }, { "long", "LONG BREAK" } };
    readonly DispatcherTimer tmTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    readonly DispatcherTimer tmAutoClose = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
    static readonly SolidColorBrush ChipDim = Frozen(Color.FromArgb(0x40, 255, 255, 255));

    Shapes.Path TmRing;
    TextBlock TmTime, TmMode, TmSub;
    Button TmStart, TmReset, TmFocus, TmShort, TmLong, TmPlus;

    double ModeMinutes(string mode)
    {
        return mode == "focus" ? settings.Int("focusMin", 25) : mode == "short" ? settings.Int("shortMin", 5) : settings.Int("longMin", 15);
    }

    void BuildTimer()
    {
        TmRing = F<Shapes.Path>("TmRing"); TmTime = F<TextBlock>("TmTime"); TmMode = F<TextBlock>("TmMode"); TmSub = F<TextBlock>("TmSub");
        TmStart = F<Button>("TmStart"); TmReset = F<Button>("TmReset"); TmFocus = F<Button>("TmFocus");
        TmShort = F<Button>("TmShort"); TmLong = F<Button>("TmLong"); TmPlus = F<Button>("TmPlus");

        UpdateTimerChips();
        TmRing.Stroke = accent;
        TmMode.Foreground = accent;
        TmSub.Foreground = subBrush;
        TmStart.Background = accent;
        TmStart.Foreground = Dark;
        CTimerIcon.Foreground = accent;
        CTimerText.Foreground = accent;

        tmTick.Tick += delegate
        {
            Safe(() =>
            {
                if (!tm.Running) { tmTick.Stop(); return; }
                if (TimerRemaining() <= 0) CompleteTimer(); else UpdateTimerView();
            });
        };
        tmAutoClose.Tick += delegate { tmAutoClose.Stop(); if (!IslandBorder.IsMouseOver && isExpanded) Collapse(); };

        TmStart.Click += delegate
        {
            if (tm.Running) { tm.Remaining = TimerRemaining(); tm.Running = false; tmTick.Stop(); }
            else
            {
                if (tm.Remaining <= 0) tm.Remaining = tm.Total;
                tm.EndAt = DateTime.Now.AddSeconds(tm.Remaining);
                tm.Running = true; tm.Active = true; tm.Note = null;
                tmTick.Start();
            }
            UpdateTimerView();
            ApplyPlayState();
        };
        TmReset.Click += delegate { SetTimerMode(tm.Mode); };
        TmFocus.Click += delegate { SetTimerMode("focus"); };
        TmShort.Click += delegate { SetTimerMode("short"); };
        TmLong.Click += delegate { SetTimerMode("long"); };
        TmPlus.Click += delegate
        {
            tm.Total += 300;
            if (tm.Running) tm.EndAt = tm.EndAt.AddMinutes(5); else tm.Remaining += 300;
            UpdateTimerView();
        };
        tm.Total = tm.Remaining = ModeMinutes("focus") * 60;
        UpdateTimerView();
    }

    void UpdateTimerChips()
    {
        TmFocus.Content = "Focus " + settings.Int("focusMin", 25);
        TmShort.Content = "Break " + settings.Int("shortMin", 5);
        TmLong.Content = "Long " + settings.Int("longMin", 15);
    }

    double TimerRemaining()
    {
        return tm.Running ? Math.Max(0.0, (tm.EndAt - DateTime.Now).TotalSeconds) : tm.Remaining;
    }

    // progress ring: an arc from 12 o'clock, clockwise, showing the time left
    void SetRing(double frac)
    {
        frac = Math.Max(0.0, Math.Min(1.0, frac));
        const double c = 64.0, r = 60.5;
        if (frac >= 0.9995) { TmRing.Data = new EllipseGeometry(new Point(c, c), r, r); return; }
        if (frac <= 0.0005) { TmRing.Data = null; return; }
        double ang = frac * 2 * Math.PI;
        var fig = new PathFigure { StartPoint = new Point(c, c - r) };
        fig.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(ang), c - r * Math.Cos(ang)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        TmRing.Data = geo;
    }

    void UpdateTimerView()
    {
        if (tm.Day != DateTime.Today) { tm.Day = DateTime.Today; tm.Done = 0; }
        int secs = (int)Math.Ceiling(TimerRemaining());
        string txt = string.Format("{0:00}:{1:00}", secs / 60, secs % 60);
        TmTime.Text = txt;
        CTimerText.Text = txt;
        TmMode.Text = tmLabels[tm.Mode];
        SetRing(TimerRemaining() / Math.Max(1.0, tm.Total));
        TmStart.Content = tm.Running ? "Pause" : tm.Active ? "Resume" : "Start";
        TmFocus.BorderBrush = tm.Mode == "focus" ? (Brush)accent : ChipDim;
        TmShort.BorderBrush = tm.Mode == "short" ? (Brush)accent : ChipDim;
        TmLong.BorderBrush = tm.Mode == "long" ? (Brush)accent : ChipDim;
        TmSub.Text = tm.Note ?? ("Session " + (tm.Done % 4 + 1) + " of 4  ·  " + tm.Done + " done today");
        CTimerBox.Opacity = tm.Running ? 1.0 : 0.55;
    }

    void SetTimerMode(string mode)
    {
        tmTick.Stop();
        tm.Mode = mode;
        tm.Total = tm.Remaining = ModeMinutes(mode) * 60;
        tm.Running = false; tm.Active = false; tm.Note = null;
        UpdateTimerView();
        ApplyPlayState();
    }

    void CompleteTimer()
    {
        if (tm.Day != DateTime.Today) { tm.Day = DateTime.Today; tm.Done = 0; }
        string next, note;
        if (tm.Mode == "focus")
        {
            tm.Done++;
            next = tm.Done % 4 == 0 ? "long" : "short";
            note = next == "long" ? "Nice work! Time for a long break." : "Focus done! Take a short break.";
        }
        else { next = "focus"; note = "Break over. Ready to focus?"; }
        SetTimerMode(next);
        tm.Note = note;
        UpdateTimerView();
        try
        {
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Alarm01.wav");
            if (!File.Exists(f)) f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Windows Notify System Generic.wav");
            new SoundPlayer(f).Play();
        }
        catch { SystemSounds.Exclamation.Play(); }
        // pop the island open on the timer page, like an iPhone alert
        if (!isExpanded) { Expand(); tmAutoClose.Start(); }
        ShowPage(TimerPage);
    }

    // ================================================================ settings window
    Window settingsWin;
    Dictionary<string, FrameworkElement> sf;

    // switches in the Settings window: setting key -> switch name
    static readonly Tuple<string, string>[] SwitchKeys =
    {
        Tuple.Create("lyrics", "SLyrics"), Tuple.Create("lyricsOnline", "SLyricsOnline"), Tuple.Create("downloads", "SDownloads"),
        Tuple.Create("screenshots", "SShots"), Tuple.Create("privacyDot", "SPrivDot"), Tuple.Create("airWarn", "SAirWarn"),
        Tuple.Create("useLocation", "SUseLocation")
    };

    void OpenSettings()
    {
        if (settingsWin != null && settingsWin.IsVisible) { settingsWin.Activate(); return; }
        string xamlText;
        using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("settings.xaml"))) xamlText = r.ReadToEnd();
        string pill = Regex.Match(islandXamlText, "<Style x:Key=\"PillBtn\".*?</Style>", RegexOptions.Singleline).Value;
        var sw = (Window)XamlReader.Parse(xamlText.Replace("%PILLBTN%", pill));
        sw.Resources.Add("Accent", accent);
        sf = new Dictionary<string, FrameworkElement>();
        foreach (var n in new[] { "SRoot", "STitleBar", "SClose", "SGlass", "SHideFs", "SAccent", "SCity", "SUnitC", "SUnitF",
                                  "SFocus", "SShort", "SLong", "SStartup", "SWidgets", "SNowPlaying", "SError", "SCancel", "SSave",
                                  "SHomeOn", "SHomeBox", "SHomeLabel", "SHomeCur", "SHomeTz", "SAbout",
                                  "SLyrics", "SLyricsOnline", "SDownloads", "SShots", "SPrivDot", "SAirWarn", "SUseLocation" })
            sf[n] = sw.FindName(n) as FrameworkElement;
        if (Math.Abs(islandScale - 1.0) > 0.01) sf["SRoot"].LayoutTransform = new ScaleTransform(islandScale, islandScale);
        // the desktop widgets and Now Playing card aren't part of this version
        sf["SWidgets"].Visibility = Visibility.Collapsed;
        sf["SNowPlaying"].Visibility = Visibility.Collapsed;
        var save = (Button)sf["SSave"];
        save.Background = accent; save.Foreground = Dark;

        ((CheckBox)sf["SGlass"]).IsChecked = settings.Bool("glass");
        ((CheckBox)sf["SHideFs"]).IsChecked = settings.Bool("hideFullscreen");
        ((CheckBox)sf["SAccent"]).IsChecked = settings.Bool("syncAccent");
        foreach (var p in SwitchKeys) ((CheckBox)sf[p.Item2]).IsChecked = settings.Bool(p.Item1);
        ((CheckBox)sf["SStartup"]).IsChecked = IslandTask.IsEnabled();
        ((TextBox)sf["SCity"]).Text = settings.Str("city");
        ((RadioButton)sf["SUnitF"]).IsChecked = settings.Str("tempUnit") == "F";
        ((RadioButton)sf["SUnitC"]).IsChecked = settings.Str("tempUnit") != "F";
        ((TextBox)sf["SFocus"]).Text = settings.Int("focusMin", 25).ToString();
        ((TextBox)sf["SShort"]).Text = settings.Int("shortMin", 5).ToString();
        ((TextBox)sf["SLong"]).Text = settings.Int("longMin", 15).ToString();

        // second clock: every Windows time zone, the saved one (or this PC's) selected
        var homeOn = (CheckBox)sf["SHomeOn"];
        var tzBox = (ComboBox)sf["SHomeTz"];
        string tzWant = settings.Str("homeTz") != "" ? settings.Str("homeTz") : TimeZoneInfo.Local.Id;
        foreach (var z in TimeZoneInfo.GetSystemTimeZones())
        {
            var item = new ComboBoxItem { Content = z.DisplayName, Tag = z.Id };
            tzBox.Items.Add(item);
            if (z.Id == tzWant) tzBox.SelectedItem = item;
        }
        homeOn.IsChecked = settings.Bool("homeOn");
        ((TextBox)sf["SHomeLabel"]).Text = settings.Str("homeLabel");
        ((TextBox)sf["SHomeCur"]).Text = settings.Str("homeCurrency");
        Action homeEnable = () => { sf["SHomeBox"].IsEnabled = homeOn.IsChecked == true; sf["SHomeBox"].Opacity = homeOn.IsChecked == true ? 1 : 0.4; };
        homeOn.Click += delegate { homeEnable(); };
        homeEnable();

        sf["STitleBar"].MouseLeftButtonDown += delegate { try { settingsWin.DragMove(); } catch { } };
        ((Button)sf["SClose"]).Click += delegate { settingsWin.Close(); };
        ((Button)sf["SCancel"]).Click += delegate { settingsWin.Close(); };
        ((Button)sf["SAbout"]).Click += delegate { Safe(OpenAbout); };
        save.Click += delegate { SaveSettingsWindow(); };
        sw.KeyDown += delegate (object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) settingsWin.Close();
            else if (e.Key == Key.Enter) SaveSettingsWindow();
        };
        settingsWin = sw;
        sw.MaxHeight = SystemParameters.WorkArea.Height;   // small screens: the window scrolls instead of running off-screen
        sw.Show();
        sw.Activate();
    }

    void SaveSettingsWindow()
    {
        var err = (TextBlock)sf["SError"];
        try
        {
            // validate the minute fields first; nothing is changed if one is wrong
            var mins = new Dictionary<string, int>();
            foreach (var p in new[] { Tuple.Create("focusMin", "SFocus", "Focus"), Tuple.Create("shortMin", "SShort", "Short break"), Tuple.Create("longMin", "SLong", "Long break") })
            {
                int v;
                if (!int.TryParse(((TextBox)sf[p.Item2]).Text.Trim(), out v) || v < 1 || v > 180)
                {
                    err.Text = p.Item3 + " must be a whole number of minutes between 1 and 180.";
                    err.Visibility = Visibility.Visible;
                    return;
                }
                mins[p.Item1] = v;
            }
            string cur = ((TextBox)sf["SHomeCur"]).Text.Trim().ToUpperInvariant();
            if (cur != "" && !System.Text.RegularExpressions.Regex.IsMatch(cur, "^[A-Z]{3}$"))
            {
                err.Text = "Currency must be a 3-letter code such as IDR, USD or EUR, or left empty.";
                err.Visibility = Visibility.Visible;
                return;
            }

            // on/off settings: apply only the ones that changed
            var toggles = new List<Tuple<string, string>> { Tuple.Create("glass", "SGlass"), Tuple.Create("hideFullscreen", "SHideFs"), Tuple.Create("syncAccent", "SAccent") };
            toggles.AddRange(SwitchKeys);
            foreach (var p in toggles)
            {
                bool on = ((CheckBox)sf[p.Item2]).IsChecked == true;
                if (on != settings.Bool(p.Item1)) { settings.Set(p.Item1, on); Safe(() => ApplySetting(p.Item1, on)); }
            }

            // weather: refetch right away if the place or units changed
            string city = ((TextBox)sf["SCity"]).Text.Trim();
            string unit = ((RadioButton)sf["SUnitF"]).IsChecked == true ? "F" : "C";
            if (city != settings.Str("city") || unit != settings.Str("tempUnit"))
            {
                settings.Set("city", city);
                settings.Set("tempUnit", unit);
                wxNext = DateTime.MinValue;
                PwDesc.Text = "Loading...";
            }

            // pomodoro lengths: a running timer keeps going; an idle one picks up the new length
            bool pomChanged = false;
            foreach (var kv in mins) if (kv.Value != settings.Int(kv.Key, 0)) { settings.Set(kv.Key, kv.Value); pomChanged = true; }
            if (pomChanged)
            {
                UpdateTimerChips();
                if (!tm.Active) SetTimerMode(tm.Mode);
            }

            // second clock
            var tzItem = ((ComboBox)sf["SHomeTz"]).SelectedItem as ComboBoxItem;
            settings.Set("homeOn", ((CheckBox)sf["SHomeOn"]).IsChecked == true);
            settings.Set("homeLabel", ((TextBox)sf["SHomeLabel"]).Text.Trim());
            settings.Set("homeCurrency", cur);
            if (tzItem != null) settings.Set("homeTz", (string)tzItem.Tag);
            Safe(UpdateHome);

            bool start = ((CheckBox)sf["SStartup"]).IsChecked == true;
            if (start != IslandTask.IsEnabled()) Safe(() => IslandTask.SetEnabled(start));

            settings.Save();
            SyncMenuChecks();
            settingsWin.Close();
        }
        catch (Exception ex)
        {
            err.Text = "Couldn't save: " + ex.Message;
            err.Visibility = Visibility.Visible;
        }
    }
}
