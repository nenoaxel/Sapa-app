// Test build only: poses the notch in every state the promo video needs (with demo content:
// a made-up song and lyrics, a 9:41 clock, sample Shelf files) and saves each as a transparent
// PNG at 3x resolution into DI_PROMO_DIR. Used by promo\ to animate Sapa's real look.
#if SAPA_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Island
{
    static readonly string[] PromoLyrics =
    {
        "City lights are calling out my name",
        "Windows down, we're driving through the rain",
        "Every song feels like it's made for us",
        "Turn it up and let the night begin"
    };

    void StartPromoCapture()
    {
        string dir = TestHooks.Env("DI_PROMO_DIR");
        Directory.CreateDirectory(dir);
        var rnd = new Random(7);
        var steps = new List<Tuple<string, Action>>();
        Action<string, Action> snap = (name, setup) => steps.Add(Tuple.Create(name, setup));

        // ---- set the stage: fixed brand colour, no live updates, a 9:41 clock
        snap(null, () =>
        {
            mainTimer.Stop(); fsTimer.Stop(); volTimer.Stop(); eqTimer.Stop(); SetHidden(false);
            mediaBusy = true; privHold = true; promoHold = true;
            IslandBorder.MouseLeave += delegate { leaveTimer.Stop(); };
            EStats.Text = "CPU 8%  ·  RAM 41%  ·  BAT 86%";
            var coral = Color.FromRgb(0xFF, 0x7A, 0x6E);
            foreach (var b in new[] { accent, subBrush, edgeBrush, fillBrush }) b.BeginAnimation(SolidColorBrush.ColorProperty, null);
            accent.Color = coral; subBrush.Color = Mix(Colors.White, coral, 0.3, 0xB0);
            edgeBrush.Color = Color.FromArgb(0x55, coral.R, coral.G, coral.B); fillBrush.Color = Mix(Colors.Black, coral, 0.06, 255);
            var glow = (System.Windows.Media.Effects.DropShadowEffect)Shadow.Effect; glow.Color = coral; glow.Opacity = 0.45;
            hasBattery = true; CBatt.Text = "86%"; CBatt.Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 255, 255, 255));
            CTime.Text = "9:41 AM"; ETime.Text = "9:41 AM";
            playing = false; ApplyPlayState();
        });
        snap("pill-clock", () => { });

        // ---- a made-up song with generated album art
        snap(null, () =>
        {
            ApplyMedia(new MediaSnapshot
            {
                HasSession = true, Playing = true, Title = "Midnight Drive", Artist = "Neon Coast", Album = "Demo", App = "Spotify.exe",
                TrackChanged = true, Thumb = PromoArt(), End = TimeSpan.FromSeconds(204), Pos = TimeSpan.FromSeconds(71), At = DateTimeOffset.Now
            });
            eqTimer.Stop(); lyricTimer.Stop();
            CTime.Text = "9:41 AM"; ETime.Text = "9:41 AM";
            lyrics = null; UpdateLyricMode();
        });
        for (int i = 0; i < 8; i++)
        {
            int k = i;
            snap("pill-music-" + k, () => { eqTimer.Stop(); SetEqGroup(eqCompact, RandomBands(rnd)); });
        }

        // ---- lyrics in the pill
        snap(null, () =>
        {
            var lines = new List<LyricLine>();
            for (int i = 0; i < PromoLyrics.Length; i++) lines.Add(new LyricLine { T = i * 4, Text = PromoLyrics[i] });
            lyrics = lines; lyricStatus = null; UpdateLyricMode(); lyricTimer.Stop();
            CLyric.BeginAnimation(UIElement.OpacityProperty, null); CLyric.Opacity = 1;
        });
        for (int i = 0; i < PromoLyrics.Length; i++)
        {
            int k = i;
            snap("pill-lyric-" + k, () => { CLyric.Text = PromoLyrics[k]; SetEqGroup(eqCompact, RandomBands(rnd)); });
        }

        // ---- expanded pages
        snap(null, () => { lyrics = null; UpdateLyricMode(); Expand(); ShowPage(0); expandRefresh.Stop(); EStats.Text = "CPU 8%  ·  RAM 41%  ·  BAT 86%"; });
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            snap("exp-music-" + k, () => { var b = RandomBands(rnd); SetEqGroup(eqMusic, b); SetEqGroup(eqBack, b); seekTimer.Stop(); UpdateSeek(); });
        }
        snap(null, () =>
        {
            lyrics = new List<LyricLine>();
            for (int i = 0; i < PromoLyrics.Length; i++) lyrics.Add(new LyricLine { T = i * 4, Text = PromoLyrics[i] });
            lyricIdx = 1; RenderLyricPage(); LyCur.BeginAnimation(UIElement.OpacityProperty, null); LyCur.Opacity = 1;
            LyHead.Text = "♪  Midnight Drive  ·  Neon Coast";
            ShowPage(LyricsPage);
        });
        snap("exp-lyrics", () => { });
        snap(null, () =>
        {
            tm.Mode = "focus"; tm.Total = 1500; tm.Remaining = 872; tm.Running = false; tm.Active = true; tm.Done = 1;
            UpdateTimerView(); ShowPage(TimerPage);
        });
        snap("exp-timer", () => { });
        snap(null, () =>
        {
            wx = new WeatherResult { City = "Taichung", Temp = 24, Code = 1, IsDay = true, Hi = 27, Lo = 19, Aqi = 38 };
            var codes = new[] { 1, 2, 2, 3, 1 }; var temps = new[] { 25, 26, 26, 25, 23 };
            for (int i = 0; i < 5; i++) wx.Hours.Add(new HourWeather { Time = DateTime.Today.AddHours(10 + i), Temp = temps[i], Code = codes[i], IsDay = true });
            UpdateWeatherPage(); ShowPage(3);
        });
        snap("exp-weather", () => { });
        snap(null, () => { ShowPage(4); });
        snap("exp-today", () => { });
        snap(null, () =>
        {
            shelf.Clear();
            AddToShelf(Directory.GetFileSystemEntries(TestHooks.Env("DI_PROMO_FILES")));
            ShowPage(ShelfPage);
        });
        snap(null, () => { });   // give the thumbnails time to load
        snap("exp-shelf", () => { });

        // ---- pop-ups (each on the small pill)
        snap(null, () => { Collapse(); playing = false; ApplyPlayState(); CTime.Text = "9:41 AM"; });
        snap(null, () => { });
        snap("hud-volume", () => ShowHud("", Brushes.White, "", 0.64, "64", accent, 60000));
        snap("hud-charging", () => ShowHud("", Green, "", 0.86, "86%", Green, 60000));
        snap(null, () => Announce(Path.Combine(TestHooks.Env("DI_PROMO_FILES"), "Trip photos.zip"), 48 * 1048576));
        snap(null, () => { });
        snap("hud-download", () => { });
        snap(null, () => { HideHud(true); AnnounceShot(Path.Combine(TestHooks.Env("DI_PROMO_FILES"), "Screenshot.png"), 900000); });
        snap(null, () => { });
        snap("hud-screenshot", () => { });
        snap(null, () => { HideHud(true); privHold = true; ApplyPrivacy(new List<PrivacyUse> { new PrivacyUse { Camera = true, App = "Zoom" } }); });
        snap(null, () => { });
        snap("hud-camera", () => { });
        snap(null, () => { HideHud(true); });
        snap("pill-camera-dot", () => { });

        int idx = 0;
        string pending = null;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        t.Tick += delegate
        {
            Safe(() =>
            {
                if (pending != null) { SavePromo(dir, pending); pending = null; }
                if (idx >= steps.Count)
                {
                    t.Stop();
                    File.WriteAllText(Path.Combine(dir, "done.txt"), "ok");
                    return;
                }
                var s = steps[idx++];
                s.Item2();
                pending = s.Item1;
            });
        };
        t.Start();
    }

    float[] RandomBands(Random rnd)
    {
        var b = new float[40];
        for (int i = 0; i < 40; i++)
        {
            double shape = 0.85 - 0.5 * i / 40.0;   // more bass than treble
            b[i] = (float)Math.Min(1, Math.Max(0.08, shape * (0.35 + 0.65 * rnd.NextDouble())));
        }
        return b;
    }

    // abstract album art: a sunset gradient with a sun and two hills
    static byte[] PromoArt()
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x1B, 0x5E), Color.FromRgb(0xFF, 0x7A, 0x6E), 90), null, new Rect(0, 0, 300, 300));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xD3, 0x7A)), null, new Point(150, 170), 62, 62);
            var hills = new StreamGeometry();
            using (var g = hills.Open())
            {
                g.BeginFigure(new Point(0, 300), true, true);
                g.LineTo(new Point(0, 210), true, false);
                g.QuadraticBezierTo(new Point(90, 170), new Point(170, 225), true, false);
                g.QuadraticBezierTo(new Point(240, 180), new Point(300, 205), true, false);
                g.LineTo(new Point(300, 300), true, false);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x1A, 0x10, 0x3A)), null, hills);
        }
        var rtb = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
    }

    void SavePromo(string dir, string name)
    {
        const double k = 3;   // 3x resolution
        var rtb = new RenderTargetBitmap((int)(root.ActualWidth * k), (int)(root.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
        rtb.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(fs);
    }
}
#endif
