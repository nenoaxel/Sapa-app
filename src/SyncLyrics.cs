// "Sync lyrics" window: paste a song's plain lyrics, play the song, tap Space as each line
// starts, and it saves a timed .lrc into Documents\Lyrics (which the notch picks up at once).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Island
{
    Window syncWin;
    TextBlock sySong, syCount, syHelp, syPrev, syCur, syNext, syNext2;
    TextBox syText;
    CheckBox syJoin;
    Grid syPaste, syTap;
    Button syBegin, syAuto, sySave, syBack;
    List<string> syLines;
    List<double> syTimes;
    string sySongKey, sySongTitle, sySongArtist;
    DispatcherTimer syWatch;

    static TextBlock SyText(double size, bool bold, Brush fg)
    {
        return new TextBlock
        {
            FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = fg,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4)
        };
    }

    Button SyButton(string text, bool primary)
    {
        var b = new Button
        {
            Content = text, Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(8, 0, 0, 0),
            FontSize = 13, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, Focusable = false,
            Background = primary ? (Brush)accent : new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)),
            Foreground = primary ? (Brush)Dark : Brushes.White, BorderThickness = new Thickness(0)
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(99));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        bd.AppendChild(cp);
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        return b;
    }

    void OpenSyncLyrics()
    {
        if (syncWin != null && syncWin.IsVisible) { syncWin.Activate(); return; }
        var sub = new SolidColorBrush(Color.FromArgb(0xAA, 255, 255, 255));

        var w = new Window
        {
            Title = "Sync lyrics", Width = 520, Height = 500, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1F)), Foreground = Brushes.White, Topmost = true,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), ResizeMode = ResizeMode.CanMinimize
        };
        var root = new DockPanel { Margin = new Thickness(22, 18, 22, 18) };
        if (Math.Abs(islandScale - 1.0) > 0.01) { root.LayoutTransform = new ScaleTransform(islandScale, islandScale); w.Width *= islandScale; w.Height *= islandScale; }

        var head = new StackPanel();
        DockPanel.SetDock(head, Dock.Top);
        head.Children.Add(new TextBlock { Text = "Sync lyrics", FontSize = 20, FontWeight = FontWeights.SemiBold });
        sySong = new TextBlock { FontSize = 13, Foreground = sub, Margin = new Thickness(0, 2, 0, 12), TextTrimming = TextTrimming.CharacterEllipsis };
        head.Children.Add(sySong);
        root.Children.Add(head);

        // ---- step 1: paste
        syPaste = new Grid();
        syPaste.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        syPaste.RowDefinitions.Add(new RowDefinition());
        syPaste.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        syPaste.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        syPaste.Children.Add(new TextBlock
        {
            Text = "Paste the song's lyrics below (one line per row). Auto-sync plays the song once from the start and times the lines by listening. Tap along lets you time them yourself with Space.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = sub, Margin = new Thickness(0, 0, 0, 8)
        });
        syText = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2A)), Foreground = Brushes.White, CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), Padding = new Thickness(8), FontSize = 13
        };
        Grid.SetRow(syText, 1);
        syPaste.Children.Add(syText);
        syJoin = new CheckBox
        {
            Content = "Put echo lines like \"(Never leave)\" on the line before", IsChecked = true,
            Foreground = Brushes.White, Margin = new Thickness(0, 10, 0, 0), FontSize = 12.5
        };
        Grid.SetRow(syJoin, 2);
        syPaste.Children.Add(syJoin);
        var pasteBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = SyButton("Cancel", false);
        cancel.Click += delegate { w.Close(); };
        syBegin = SyButton("Tap along", false);
        syBegin.Click += delegate { Safe(BeginTapping); };
        syAuto = SyButton("Auto-sync", true);
        syAuto.ToolTip = "Plays the song once from the start and times every line by listening to it";
        syAuto.Click += delegate { Safe(BeginAutoSync); };
        pasteBtns.Children.Add(cancel);
        pasteBtns.Children.Add(syBegin);
        pasteBtns.Children.Add(syAuto);
        Grid.SetRow(pasteBtns, 3);
        syPaste.Children.Add(pasteBtns);

        // ---- step 2: tap along
        syTap = new Grid { Visibility = Visibility.Collapsed };
        syTap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        syTap.RowDefinitions.Add(new RowDefinition());
        syTap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        syHelp = new TextBlock
        {
            Text = "Space = the highlighted line starts now     Backspace = undo",
            FontSize = 12.5, Foreground = sub, HorizontalAlignment = HorizontalAlignment.Center
        };
        syTap.Children.Add(syHelp);
        var stage = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        syPrev = SyText(14, false, sub);
        syCur = SyText(24, true, accent);
        syNext = SyText(15, false, Brushes.White);
        syNext2 = SyText(14, false, sub);
        foreach (var t in new[] { syPrev, syCur, syNext, syNext2 }) stage.Children.Add(t);
        Grid.SetRow(stage, 1);
        syTap.Children.Add(stage);
        var tapBar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        syCount = new TextBlock { FontSize = 12.5, Foreground = sub, VerticalAlignment = VerticalAlignment.Center };
        tapBar.Children.Add(syCount);
        var tapBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        syBack = SyButton("Edit lyrics", false);
        syBack.Click += delegate { syTap.Visibility = Visibility.Collapsed; syPaste.Visibility = Visibility.Visible; };
        sySave = SyButton("Save", true);
        sySave.Click += delegate { Safe(SaveSynced); };
        tapBtns.Children.Add(syBack);
        tapBtns.Children.Add(sySave);
        tapBar.Children.Add(tapBtns);
        Grid.SetRow(tapBar, 2);
        syTap.Children.Add(tapBar);

        var body = new Grid();
        body.Children.Add(syPaste);
        body.Children.Add(syTap);
        root.Children.Add(body);
        w.Content = root;

        w.PreviewKeyDown += delegate (object s, KeyEventArgs e)
        {
            if (syTap.Visibility != Visibility.Visible) return;
            if (e.Key == Key.Space) { e.Handled = true; Safe(TapLine); }
            else if (e.Key == Key.Back) { e.Handled = true; Safe(UndoTap); }
        };

        // keep the song name current, and watch for the song changing mid-sync
        sySongKey = lyricKey;
        syWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        syWatch.Tick += delegate { Safe(SyncWatchTick); };
        syWatch.Start();
        w.Closed += delegate { syWatch.Stop(); syncWin = null; };
        syncWin = w;
        SyncWatchTick();
        w.Show();
        w.Activate();
        syText.Focus();
    }

    void SyncWatchTick()
    {
        RequestMedia();
        var s = lyricSnap;
        bool has = s != null && s.HasSession && s.Title != "";
        if (syTap.Visibility == Visibility.Visible && sySongKey != null && lyricKey != sySongKey)
        {
            syHelp.Text = "The song changed. Go back to " + sySongTitle + " to keep going.";
            syHelp.Foreground = Brushes.OrangeRed;
            return;
        }
        if (syTap.Visibility == Visibility.Visible) return;
        sySongKey = has ? lyricKey : null;
        sySongTitle = has ? s.Title : null;
        sySongArtist = has ? s.Artist : null;
        sySong.Text = has ? "For: " + s.Title + (s.Artist != "" ? "  ·  " + s.Artist : "") : "Play the song in Spotify first";
        syBegin.IsEnabled = has;
        syAuto.IsEnabled = has && !whisperBusy;   // without the engine yet, it offers the download
    }

    static readonly Regex EchoLine = new Regex(@"^\(.*\)$");

    List<string> PastedLines()
    {
        var lines = syText.Text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();
        if (syJoin.IsChecked == true)
        {
            var joined = new List<string>();
            foreach (var l in lines)
            {
                if (EchoLine.IsMatch(l) && joined.Count > 0) joined[joined.Count - 1] += " " + l;
                else joined.Add(l);
            }
            lines = joined;
        }
        return lines;
    }

    void BeginTapping()
    {
        var lines = PastedLines();
        if (lines.Count == 0) { syText.Focus(); return; }
        lastAutoMatched = -1;
        syLines = lines;
        syTimes = new List<double>();
        syHelp.Text = "Space = the highlighted line starts now     Backspace = undo";
        syHelp.Foreground = new SolidColorBrush(Color.FromArgb(0xAA, 255, 255, 255));
        syPaste.Visibility = Visibility.Collapsed;
        syTap.Visibility = Visibility.Visible;
        // start the song over so every line gets tapped
        if (TestHooks.Env("DI_PREVIEW") != "1")   // tests must not touch the real player
        {
            IslandMedia.SeekTo(0);
            IslandMedia.Play();
            RequestMediaSoon();
        }
        RenderTap();
        syncWin.Activate();
        Keyboard.Focus(syncWin);
    }

    void RenderTap()
    {
        int n = syTimes.Count;
        Func<int, string> at = k => k >= 0 && k < syLines.Count ? syLines[k] : "";
        syPrev.Text = at(n - 1);
        syCur.Text = n < syLines.Count ? at(n) : "All lines timed!";
        syNext.Text = at(n + 1);
        syNext2.Text = at(n + 2);
        syCount.Text = n + " of " + syLines.Count + " lines" + (n > 0 ? "   ·   last at " + Stamp(syTimes[n - 1]) : "");
        sySave.IsEnabled = n > 0;
    }

    // when you tap, the line has just started: allow for reaction time
    void TapLine()
    {
        if (syLines == null || syTimes.Count >= syLines.Count) return;
        if (lyricKey != sySongKey) return;
        double t = Math.Max(0, SongPosition() - 0.25 - 0.2);
        syTimes.Add(t);
        RenderTap();
        if (syTimes.Count == syLines.Count) SaveSynced();
    }

    void UndoTap()
    {
        if (syTimes == null || syTimes.Count == 0) return;
        syTimes.RemoveAt(syTimes.Count - 1);
        RenderTap();
    }

    static string Stamp(double sec)
    {
        int m = (int)(sec / 60);
        return "[" + m.ToString("00") + ":" + (sec - m * 60).ToString("00.00", CultureInfo.InvariantCulture) + "]";
    }

    void SaveSynced()
    {
        if (syTimes == null || syTimes.Count == 0) return;
        var sb = new StringBuilder();
        sb.AppendLine("[ti:" + sySongTitle + "]");
        sb.AppendLine("[ar:" + sySongArtist + "]");
        for (int i = 0; i < syTimes.Count; i++) sb.AppendLine(Stamp(syTimes[i]) + " " + syLines[i]);
        string name = (sySongArtist != "" ? sySongArtist + " - " : "") + sySongTitle;
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        Directory.CreateDirectory(IslandLyrics.UserDir);
        string file = Path.Combine(IslandLyrics.UserDir, name + ".lrc");
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        syHelp.Text = "Saved " + syTimes.Count + " lines to Documents\\Lyrics\\" + Path.GetFileName(file);
        syHelp.Foreground = Green;
        bool auto = lastAutoMatched >= 0;
        syCur.Text = auto
            ? "Saved! " + lastAutoMatched + " of " + syTimes.Count + " lines timed from the audio" +
              (lastAutoMatched < syTimes.Count ? ", the rest estimated in between." : ".")
            : "Saved! The notch now shows these lyrics.";
        syCount.Text = "";
        var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(auto ? 6 : 2.5) };
        close.Tick += delegate { close.Stop(); if (syncWin != null) syncWin.Close(); };
        close.Start();
    }
}
