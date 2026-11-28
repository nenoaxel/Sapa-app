// Music page seek bar, and telling songs from videos.
// A video (YouTube, Netflix, VLC...) gets a wide 16:9 thumbnail, the channel + browser under the
// title, and no lyrics lookup. Signals, strongest first: the app's own "video" flag, known music /
// video apps, an album name (songs have one), then the thumbnail shape (square = album art, wide = video).
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

partial class Island
{
    // ================================================================ seek bar
    Grid Seek, SeekHit;
    Border SeekTrack, SeekFill, ArtBox;
    Shapes.Ellipse SeekKnob;
    TextBlock SeekPos, SeekEnd;
    readonly DispatcherTimer seekTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    bool seekDrag;
    double seekFrac;

    void BuildSeekBar()
    {
        Seek = F<Grid>("Seek"); SeekHit = F<Grid>("SeekHit");
        SeekTrack = F<Border>("SeekTrack"); SeekFill = F<Border>("SeekFill"); ArtBox = F<Border>("ArtBox");
        SeekKnob = F<Shapes.Ellipse>("SeekKnob");
        SeekPos = F<TextBlock>("SeekPos"); SeekEnd = F<TextBlock>("SeekEnd");
        SeekFill.Background = accent;
        SeekPos.Foreground = subBrush; SeekEnd.Foreground = subBrush;
        seekTimer.Tick += delegate { Safe(UpdateSeek); };

        SeekHit.MouseEnter += delegate { SeekKnob.Opacity = 1; };
        SeekHit.MouseLeave += delegate { if (!seekDrag) SeekKnob.Opacity = 0; };
        SeekHit.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
        {
            e.Handled = true;   // not a page swipe
            if (tlEnd.TotalSeconds < 1) return;
            seekDrag = true;
            SeekHit.CaptureMouse();
            seekFrac = FracAt(e.GetPosition(SeekTrack).X);
            UpdateSeek();
        };
        SeekHit.MouseMove += delegate (object s, MouseEventArgs e)
        {
            if (!seekDrag) return;
            seekFrac = FracAt(e.GetPosition(SeekTrack).X);
            UpdateSeek();
        };
        SeekHit.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
        {
            if (!seekDrag) return;
            e.Handled = true;
            seekDrag = false;
            SeekHit.ReleaseMouseCapture();
            if (!SeekHit.IsMouseOver) SeekKnob.Opacity = 0;
            double to = seekFrac * tlEnd.TotalSeconds;
            IslandMedia.SeekTo(to);
            // move our own clock right away so the bar and lyrics don't jump back until the app reports
            tlPos = TimeSpan.FromSeconds(to);
            tlAt = DateTimeOffset.Now;
            lyricIdx = -2;
            RequestMediaSoon();
            UpdateSeek();
        };
    }

    double FracAt(double x)
    {
        double w = SeekTrack.ActualWidth;
        return w <= 0 ? 0 : Math.Max(0, Math.Min(1, x / w));
    }

    static string Mmss(double s)
    {
        if (s < 0) s = 0;
        var t = TimeSpan.FromSeconds(s);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00");
    }

    void UpdateSeek()
    {
        double end = tlEnd.TotalSeconds;
        bool show = IslandMedia.HasSession && end >= 1;
        Seek.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        if (!show) return;
        double pos = seekDrag ? seekFrac * end : Math.Max(0, Math.Min(end, SongPosition() - 0.25));
        double frac = pos / end;
        double w = SeekTrack.ActualWidth;
        SeekFill.Width = Math.Max(0, frac * w);
        SeekKnob.Margin = new Thickness(Math.Max(0, frac * w - 5), 0, 0, 0);
        SeekPos.Text = Mmss(pos);
        SeekEnd.Text = Mmss(end);
    }

    // ================================================================ song or video?
    bool mediaIsVideo;

    static readonly string[] MusicApps = { "spotify", "zunemusic", "applemusic", "music.ui", "tidal", "deezer", "foobar", "aimp",
                                           "musicbee", "winamp", "itunes", "amazonmusic", "youtubemusic", "soundcloud" };
    static readonly string[] VideoApps = { "zunevideo", "netflix", "disney", "primevideo", "potplayer", "mpc-hc", "mpc-be", "wmplayer.video" };
    static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" };

    static bool Has(string app, string[] list)
    {
        foreach (var n in list) if (app.Contains(n)) return true;
        return false;
    }

    static double ThumbAspect(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return 0;
        try
        {
            var dec = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var f = dec.Frames[0];
            return f.PixelHeight > 0 ? (double)f.PixelWidth / f.PixelHeight : 0;
        }
        catch { return 0; }
    }

    static bool LooksLikeVideo(MediaSnapshot s)
    {
        string app = (s.App ?? "").ToLowerInvariant();
        if (s.Kind == "Video") return true;
        if (Has(app, MusicApps)) return false;
        if (Has(app, VideoApps)) return true;
        if (s.Album != "") return false;                 // songs come with an album
        double a = ThumbAspect(s.Thumb);
        if (a >= 1.25) return true;                      // 16:9 / 4:3 video thumbnail
        if (a > 0 && a < 1.1) return false;              // square album art
        return Has(app, Browsers);                       // a browser tab with no album info: most likely a video
    }

    static string AppName(string aumid)
    {
        string a = (aumid ?? "").ToLowerInvariant();
        if (a.Contains("msedge")) return "Edge";
        if (a.Contains("chrome")) return "Chrome";
        if (a.Contains("firefox")) return "Firefox";
        if (a.Contains("brave")) return "Brave";
        if (a.Contains("opera")) return "Opera";
        if (a.Contains("vlc")) return "VLC";
        if (a.Contains("netflix")) return "Netflix";
        return "";
    }

    // called on every track change, before the lyrics lookup
    void ApplyMediaKind(MediaSnapshot s)
    {
        mediaIsVideo = s.HasSession && LooksLikeVideo(s);
        ArtBox.Width = mediaIsVideo ? 86 : 54;
        CArt.Width = mediaIsVideo ? 36 : 22;
        ArtIcon.Text = mediaIsVideo ? "" : "";
        if (mediaIsVideo && s.HasSession)
        {
            string app = AppName(s.App);
            TArtist.Text = s.Artist != "" ? s.Artist + (app != "" ? "  ·  " + app : "") : (app != "" ? "Video · " + app : "Video");
        }
    }
}
