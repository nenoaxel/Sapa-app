// Sapa promo video renderer: draws every frame (1080x1920, 30 fps) with WPF using Sapa's real
// captured visuals (assets\*.png, 3x resolution) and pipes them into FFmpeg with the soundtrack.
//   Render.exe <ffmpeg.exe> <music.wav> <out.mp4>            the video
//   Render.exe --stills <dir> 6,12,22.5 ...                    review pictures at those seconds
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Render
{
    const int W = 1080, H = 1920, FPS = 30;
    const double DUR = 55.0;
    static string Dir;
    static readonly Dictionary<string, BitmapSource> img = new Dictionary<string, BitmapSource>();
    static readonly Dictionary<string, Rect> pill = new Dictionary<string, Rect>();     // pill rect in world units (DIP)
    static readonly Dictionary<string, Color> fill = new Dictionary<string, Color>();
    static BitmapSource icon, poster;

    static readonly Color Bg = Color.FromRgb(0x0B, 0x0A, 0x12);
    static readonly Color Coral = Color.FromRgb(0xFF, 0x7A, 0x6E);
    static readonly Color Violet = Color.FromRgb(0x7B, 0x5C, 0xFF);
    static readonly Typeface Bold = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    static readonly Typeface Semi = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    static readonly Typeface Text = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    [STAThread]
    static int Main(string[] args)
    {
        Dir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        LoadAssets();
        if (args.Length >= 3 && args[0] == "--stills")
        {
            Directory.CreateDirectory(args[1]);
            foreach (var s in args[2].Split(','))
            {
                double t = double.Parse(s, CultureInfo.InvariantCulture);
                Save(Frame(t), Path.Combine(args[1], "t" + t.ToString("00.0", CultureInfo.InvariantCulture) + ".png"));
            }
            return 0;
        }
        string ffmpeg = args[0], music = args[1], outFile = args[2];
        var psi = new ProcessStartInfo(ffmpeg,
            "-y -loglevel error -f rawvideo -pix_fmt bgra -s " + W + "x" + H + " -r " + FPS + " -i - -i \"" + music + "\" " +
            "-c:v libx264 -preset slow -crf 17 -pix_fmt yuv420p -profile:v high -c:a aac -b:a 192k -shortest -movflags +faststart \"" + outFile + "\"")
        { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
        var p = Process.Start(psi);
        var stdin = p.StandardInput.BaseStream;
        var buf = new byte[W * H * 4];
        int frames = (int)(DUR * FPS);
        var sw = Stopwatch.StartNew();
        for (int f = 0; f < frames; f++)
        {
            Frame(f / (double)FPS).CopyPixels(buf, W * 4, 0);
            stdin.Write(buf, 0, buf.Length);
            if (f % 150 == 0) Console.WriteLine("frame " + f + "/" + frames + "  " + sw.Elapsed.TotalSeconds.ToString("0") + " s");
        }
        stdin.Close();
        p.WaitForExit();
        Console.WriteLine("done in " + sw.Elapsed.TotalSeconds.ToString("0") + " s, ffmpeg exit " + p.ExitCode);
        return p.ExitCode;
    }

    // ------------------------------------------------------------------ assets
    static BitmapSource Load(string file)
    {
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(file); b.EndInit(); b.Freeze();
        return b;
    }

    static void LoadAssets()
    {
        foreach (var f in Directory.GetFiles(Path.Combine(Dir, "assets"), "*.png"))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            var b = Load(f);
            img[name] = b;
            if (name.StartsWith("file-")) continue;
            // the pill is the opaque part (the glow around it is semi-transparent)
            var cb = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            int w = cb.PixelWidth, h = cb.PixelHeight;
            var px = new byte[w * h * 4];
            cb.CopyPixels(px, w * 4, 0);
            int x0 = w, y0 = h, x1 = 0, y1 = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 235) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            pill[name] = new Rect(ImgLeft + x0 / 3.0, y0 / 3.0, (x1 - x0 + 1) / 3.0, (y1 - y0 + 1) / 3.0);
            int sx = x0 + 10, sy = (y0 + y1) / 2, i = (sy * w + sx) * 4;
            fill[name] = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
        }
        poster = img["file-poster"];
        var dec = BitmapDecoder.Create(new Uri(Path.GetFullPath(Path.Combine(Dir, "..", "src", "Sapa.ico"))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        icon = dec.Frames.OrderByDescending(fr => fr.PixelWidth).First();
    }

    // ------------------------------------------------------------------ helpers
    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double P(double t, double a, double b) { return Clamp((t - a) / (b - a)); }   // progress of t through [a, b]
    static double EaseOut(double x) { return 1 - Math.Pow(1 - x, 3); }
    static double EaseInOut(double x) { return x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2; }
    static double Back(double x) { const double c = 1.4; return 1 + (c + 1) * Math.Pow(x - 1, 3) + c * Math.Pow(x - 1, 2); }
    static double Lerp(double a, double b, double x) { return a + (b - a) * x; }
    static Rect Lerp(Rect a, Rect b, double x) { return new Rect(Lerp(a.X, b.X, x), Lerp(a.Y, b.Y, x), Lerp(a.Width, b.Width, x), Lerp(a.Height, b.Height, x)); }
    static Color Lerp(Color a, Color b, double x) { return Color.FromRgb((byte)Lerp(a.R, b.R, x), (byte)Lerp(a.G, b.G, x), (byte)Lerp(a.B, b.B, x)); }
    static SolidColorBrush Brush(Color c, double alpha = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * Clamp(alpha)), c.R, c.G, c.B)); b.Freeze(); return b; }

    // ------------------------------------------------------------------ world / camera
    // world units = DIP of a 1280x800 desktop; the notch image (560x230 DIP) sits at the top centre
    const double ImgLeft = 360, Scale = 0.75;
    static double zoom = 1, topY = 330;

    static Point ToCanvas(Point w) { double s = Scale * zoom; return new Point(540 + (w.X - 640) * s, topY + w.Y * s); }
    static Transform WorldTransform()
    {
        double s = Scale * zoom;
        var g = new TransformGroup();
        g.Children.Add(new ScaleTransform(s, s));
        g.Children.Add(new TranslateTransform(540 - 640 * s, topY));
        g.Freeze();
        return g;
    }

    // ------------------------------------------------------------------ the frame
    static RenderTargetBitmap Frame(double t)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Background(dc, t);

            // camera: wide shot -> zoom on the notch -> wide again
            double zIn = EaseInOut(P(t, 8.0, 9.2)), zOut = EaseInOut(P(t, 46.0, 47.2));
            zoom = Lerp(1, 2.9, zIn * (1 - zOut));
            topY = Lerp(330, 300, zIn * (1 - zOut));

            double monIn = EaseOut(P(t, 4.0, 4.9)), monOut = P(t, 50.0, 50.6);
            double monAlpha = monIn * (1 - monOut);
            if (monAlpha > 0)
            {
                dc.PushOpacity(monAlpha);
                dc.PushTransform(new TranslateTransform(0, (1 - monIn) * 160 - monOut * 80));
                dc.PushTransform(WorldTransform());
                Desktop(dc, t);
                Notch(dc, t);
                Cursor(dc, t);
                FlyingFile(dc, t);
                dc.Pop(); dc.Pop(); dc.Pop();
            }

            // darken the lower part so captions read well over the zoomed wallpaper
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, Bg.R, Bg.G, Bg.B), 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(245, Bg.R, Bg.G, Bg.B), 0.22));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(255, Bg.R, Bg.G, Bg.B), 1));
            double shadeTop = Lerp(990, 820, zIn * (1 - zOut));   // zoomed in: start higher, over the big wallpaper
            dc.DrawRectangle(shade, null, new Rect(0, shadeTop, W, H - shadeTop));

            Captions(dc, t);
            EndCard(dc, t);

            double fadeOut = P(t, 54.2, 55.0);
            if (fadeOut > 0) dc.DrawRectangle(Brush(Colors.Black, fadeOut), null, new Rect(0, 0, W, H));
        }
        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return rtb;
    }

    static void Background(DrawingContext dc, double t)
    {
        dc.DrawRectangle(Brush(Bg), null, new Rect(0, 0, W, H));
        Blob(dc, new Point(260 + 120 * Math.Sin(t * 0.35), 1500 + 90 * Math.Cos(t * 0.27)), 620, Coral, 0.22);
        Blob(dc, new Point(860 + 100 * Math.Cos(t * 0.31), 420 + 120 * Math.Sin(t * 0.22)), 700, Violet, 0.22);
    }

    static void Blob(DrawingContext dc, Point c, double r, Color col, double a)
    {
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a), col.R, col.G, col.B), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1));
        g.Freeze();
        dc.DrawEllipse(g, null, c, r, r);
    }

    // a 1280x800 desktop: bezel, sunset wallpaper, taskbar
    static void Desktop(DrawingContext dc, double t)
    {
        dc.DrawRoundedRectangle(Brush(Color.FromRgb(0x17, 0x16, 0x1D)), new Pen(Brush(Colors.White, 0.08), 2), new Rect(-22, -22, 1324, 844), 34, 34);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, 1280, 800), 10, 10));
        var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x10, 0x33), 0));
        sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0x21, 0x63), 0.5));
        sky.GradientStops.Add(new GradientStop(Color.FromRgb(0xF0, 0x80, 0x6A), 1));
        sky.Freeze();
        dc.DrawRectangle(sky, null, new Rect(0, 0, 1280, 800));
        var sun = new RadialGradientBrush();
        sun.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0xFF, 0xD3, 0x7A), 0));
        sun.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0xFF, 0xC0, 0x6A), 0.55));
        sun.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFF, 0xA0, 0x6A), 1));
        sun.Freeze();
        dc.DrawEllipse(sun, null, new Point(880, 560), 210, 210);
        Hills(dc, 560, 640, Color.FromRgb(0x2A, 0x17, 0x4A), 0);
        Hills(dc, 640, 700, Color.FromRgb(0x1A, 0x10, 0x30), 1);
        // taskbar
        dc.DrawRectangle(Brush(Color.FromRgb(0x12, 0x10, 0x1A), 0.92), null, new Rect(0, 752, 1280, 48));
        var cols = new[] { Color.FromRgb(0x4C, 0xC2, 0xFF), Color.FromRgb(0xFF, 0xC8, 0x3D), Color.FromRgb(0x5B, 0xD1, 0x7A), Color.FromRgb(0xB0, 0x8C, 0xFF), Color.FromRgb(0xFF, 0x7A, 0x6E) };
        for (int i = 0; i < 5; i++) dc.DrawRoundedRectangle(Brush(cols[i], 0.9), null, new Rect(640 - 100 + i * 40, 762, 28, 28), 7, 7);
        var ft = Fmt("9:41 AM", Semi, 13, Brush(Colors.White, 0.85));
        dc.DrawText(ft, new Point(1260 - ft.Width, 776 - ft.Height / 2));
        dc.Pop();
    }

    static void Hills(DrawingContext dc, double y0, double y1, Color c, int seed)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(0, 800), true, true);
            s.LineTo(new Point(0, y1), true, false);
            if (seed == 0) { s.BezierTo(new Point(250, y0 - 40), new Point(420, y0 + 60), new Point(640, y0 + 10), true, false); s.BezierTo(new Point(860, y0 - 50), new Point(1040, y0 + 30), new Point(1280, y0 - 20), true, false); }
            else { s.BezierTo(new Point(300, y0 + 40), new Point(520, y0 - 50), new Point(760, y0 + 20), true, false); s.BezierTo(new Point(980, y0 + 70), new Point(1120, y0 - 20), new Point(1280, y0 + 10), true, false); }
            s.LineTo(new Point(1280, 800), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Brush(c), null, g);
    }

    // ------------------------------------------------------------------ the notch
    // (state, start time) pairs; each change morphs from the previous state
    static string StateAt(double t, out string prev, out double m, out bool slide)
    {
        int eq = (int)(t * 8) % 8, eqx = (int)(t * 6) % 4;
        string music = "pill-music-" + eq, expMusic = "exp-music-" + eqx;
        int lyr = t < 15.5 ? 0 : t < 17.0 ? 1 : t < 18.5 ? 2 : 3;
        var seq = new List<Tuple<double, string, double, bool>>   // start, state, morph seconds, slide
        {
            Tuple.Create(0.0, "pill-clock", 0.0, false),
            Tuple.Create(9.2, music, 0.45, false),
            Tuple.Create(14.0, "pill-lyric-0", 0.45, false),
            Tuple.Create(15.5, "pill-lyric-1", 0.3, false),
            Tuple.Create(17.0, "pill-lyric-2", 0.3, false),
            Tuple.Create(18.5, "pill-lyric-3", 0.3, false),
            Tuple.Create(21.0, expMusic, 0.55, false),
            Tuple.Create(26.0, "exp-timer", 0.5, true),
            Tuple.Create(28.7, "exp-weather", 0.5, true),
            Tuple.Create(31.4, "exp-today", 0.5, true),
            Tuple.Create(34.0, "pill-clock", 0.45, false),
            Tuple.Create(34.8, "hud-volume", 0.35, false),
            Tuple.Create(36.3, "hud-charging", 0.35, false),
            Tuple.Create(37.8, "hud-screenshot", 0.35, false),
            Tuple.Create(39.3, "hud-camera", 0.35, false),
            Tuple.Create(40.4, "pill-camera-dot", 0.35, false),
            Tuple.Create(41.0, "pill-clock", 0.35, false),
            Tuple.Create(42.9, "exp-shelf", 0.55, false),
            Tuple.Create(46.0, "pill-clock", 0.45, false),
        };
        int k = 0;
        while (k + 1 < seq.Count && t >= seq[k + 1].Item1) k++;
        string cur = seq[k].Item2;
        if (cur.StartsWith("pill-music")) cur = music;
        if (cur.StartsWith("exp-music")) cur = expMusic;
        prev = k > 0 ? seq[k - 1].Item2 : cur;
        if (prev.StartsWith("pill-music")) prev = music;
        if (prev.StartsWith("exp-music")) prev = expMusic;
        if (prev.StartsWith("pill-lyric") && cur.StartsWith("exp-music")) prev = "pill-lyric-3";
        double dur = seq[k].Item3;
        m = dur <= 0 ? 1 : Clamp((t - seq[k].Item1) / dur);
        slide = seq[k].Item4;
        return cur;
    }

    static void Notch(DrawingContext dc, double t)
    {
        double appear = P(t, 4.6, 5.3);
        if (appear <= 0) return;
        string prev; double m; bool slide;
        string cur = StateAt(t, out prev, out m, out slide);
        bool sameShape = prev.Substring(0, 4) == cur.Substring(0, 4) && Math.Abs(pill[prev].Width - pill[cur].Width) < 2;
        double e = slide ? EaseInOut(m) : Back(m);
        Rect r = Lerp(pill[prev], pill[cur], m >= 1 ? 1 : (sameShape ? EaseInOut(m) : Clamp(e)));
        if (!slide && !sameShape && m < 1) { var re = Lerp(pill[prev], pill[cur], e); r = new Rect(re.X, pill[cur].Y, Math.Max(10, re.Width), Math.Max(10, re.Height)); }

        // pop in: grows from the top centre
        double pop = Back(appear);
        dc.PushTransform(new ScaleTransform(Lerp(0.3, 1, pop), Lerp(0.3, 1, pop), 640, 8));
        dc.PushOpacity(Clamp(appear * 2));

        // file landing pulse
        double pulse = Math.Sin(Math.PI * P(t, 42.55, 42.9)) * 0.06;
        if (pulse > 0) dc.PushTransform(new ScaleTransform(1 + pulse, 1 + pulse, 640, 8 + r.Height / 2));

        double radius = Math.Min(30, r.Height / 2);
        // soft coral glow
        for (int i = 4; i >= 1; i--)
            dc.DrawRoundedRectangle(Brush(Coral, 0.035), null, Inflate(r, i * 5), radius + i * 5, radius + i * 5);
        dc.DrawRoundedRectangle(Brush(Lerp(fill[prev], fill[cur], m)), new Pen(Brush(Coral, 0.35), 1), r, radius, radius);

        dc.PushClip(new RectangleGeometry(r, radius, radius));
        var imgRect = new Rect(ImgLeft, 0, 560, 230);
        if (slide && m < 1)
        {
            double dx = -pill[cur].Width * EaseInOut(m);
            dc.PushTransform(new TranslateTransform(dx, 0)); dc.DrawImage(img[prev], imgRect); dc.Pop();
            dc.PushTransform(new TranslateTransform(dx + pill[cur].Width, 0)); dc.DrawImage(img[cur], imgRect); dc.Pop();
        }
        else
        {
            double a = m >= 1 ? 1 : Clamp((m - 0.25) / 0.6);
            if (a < 1) { dc.PushOpacity(1 - Clamp(m / 0.45)); dc.DrawImage(img[prev], imgRect); dc.Pop(); }
            dc.PushOpacity(a); dc.DrawImage(img[cur], imgRect); dc.Pop();
        }
        dc.Pop();
        if (pulse > 0) dc.Pop();
        dc.Pop(); dc.Pop();
    }

    static Rect Inflate(Rect r, double d) { r.Inflate(d, d); return r; }

    // mouse pointer gliding onto the notch before it opens
    static void Cursor(DrawingContext dc, double t)
    {
        double a = P(t, 20.0, 20.3) * (1 - P(t, 22.2, 22.6));
        if (a <= 0) return;
        double m = EaseInOut(P(t, 20.0, 20.95));
        var pos = new Point(Lerp(860, 700, m), Lerp(330, 26, m));
        var g = Geometry.Parse("M0,0 L0,17 L4.5,12.6 L7.6,19.6 L10.4,18.4 L7.4,11.6 L13,11.4 Z").Clone();
        g.Transform = new TransformGroup { Children = { new ScaleTransform(1.5, 1.5), new TranslateTransform(pos.X, pos.Y) } };
        dc.PushOpacity(a);
        dc.DrawGeometry(Brush(Colors.White), new Pen(Brush(Colors.Black), 1.2), g);
        dc.Pop();
    }

    // a picture card flying up into the notch
    static void FlyingFile(DrawingContext dc, double t)
    {
        double p = P(t, 41.4, 42.6);
        if (p <= 0 || p >= 1) return;
        double e = EaseInOut(p);
        var start = new Point(520, 560); var end = new Point(640, 18);
        var c = new Point(Lerp(start.X, end.X, e), Lerp(start.Y, end.Y, e) - Math.Sin(Math.PI * e) * 80);
        double s = Lerp(1, 0.18, e * e), w = 120 * s, h = 160 * s;
        double rot = Lerp(-8, 0, e);
        dc.PushOpacity(1 - Clamp((p - 0.85) / 0.15));
        dc.PushTransform(new RotateTransform(rot, c.X, c.Y));
        var rc = new Rect(c.X - w / 2, c.Y - h / 2, w, h);
        dc.DrawRoundedRectangle(Brush(Colors.Black, 0.35), null, new Rect(rc.X + 4, rc.Y + 8, w, h), 10 * s, 10 * s);
        dc.PushClip(new RectangleGeometry(rc, 10 * s, 10 * s));
        dc.DrawImage(poster, rc);
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(Brush(Colors.White, 0.8), 3 * s + 0.5), rc, 10 * s, 10 * s);
        dc.Pop(); dc.Pop();
    }

    // ------------------------------------------------------------------ text
    static FormattedText Fmt(string s, Typeface tf, double size, Brush b)
    {
        return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, b, 1.0);
    }

    // a centred line that rises and fades in at t0 and fades out at t1; *word* is drawn in coral
    static void Line(DrawingContext dc, double t, double t0, double t1, string text, Typeface tf, double size, double y, Color col, double alpha = 1)
    {
        double a = EaseOut(P(t, t0, t0 + 0.45)) * (1 - P(t, t1 - 0.3, t1)) * alpha;
        if (a <= 0) return;
        string plain = text.Replace("*", "");
        var ft = Fmt(plain, tf, size, Brush(col));
        int s = text.IndexOf('*');
        if (s >= 0) { int e2 = text.IndexOf('*', s + 1); ft.SetForegroundBrush(Brush(Coral), s, e2 - s - 1); }
        double rise = (1 - EaseOut(P(t, t0, t0 + 0.5))) * 46;
        dc.PushOpacity(a);
        dc.DrawText(ft, new Point(540 - ft.Width / 2, y - 60 + rise));   // -60: clear of TikTok/Reels buttons at the bottom
        dc.Pop();
    }

    static readonly Color White = Colors.White, Sub = Color.FromRgb(0xB8, 0xB4, 0xC8);

    static void Captions(DrawingContext dc, double t)
    {
        // 0-4: hook
        Line(dc, t, 0.4, 4.0, "Your desktop", Bold, 96, 760, White);
        Line(dc, t, 1.2, 4.0, "has a new *friend.*", Bold, 96, 880, White);
        // 4-8: meet
        Line(dc, t, 5.0, 8.1, "Meet *Sapa.*", Bold, 104, 1240, White);
        Line(dc, t, 5.6, 8.1, "A little helper that lives", Text, 44, 1400, Sub);
        Line(dc, t, 5.8, 8.1, "at the top of your screen.", Text, 44, 1460, Sub);
        // 8-14: music
        Line(dc, t, 8.6, 14.0, "Your music,", Bold, 92, 1180, White);
        Line(dc, t, 8.9, 14.0, "always *in view.*", Bold, 92, 1290, White);
        Line(dc, t, 9.6, 14.0, "Album art, a live equalizer and controls.", Text, 40, 1440, Sub);
        // 14-20: lyrics
        Line(dc, t, 14.3, 20.0, "Live *lyrics,*", Bold, 92, 1180, White);
        Line(dc, t, 14.6, 20.0, "line by line.", Bold, 92, 1290, White);
        Line(dc, t, 15.2, 20.0, "Synced to the song that's playing.", Text, 40, 1440, Sub);
        // 20-26: hover
        Line(dc, t, 20.3, 26.0, "*Hover* to open.", Bold, 92, 1240, White);
        Line(dc, t, 21.4, 26.0, "Controls, a seek bar and more.", Text, 40, 1390, Sub);
        // 26-34: pages
        Line(dc, t, 26.2, 28.7, "*Focus* timer", Bold, 92, 1240, White);
        Line(dc, t, 26.5, 28.7, "Pomodoro, right at the top.", Text, 40, 1390, Sub);
        Line(dc, t, 28.9, 31.4, "*Weather*", Bold, 92, 1240, White);
        Line(dc, t, 29.2, 31.4, "With air quality, wherever you are.", Text, 40, 1390, Sub);
        Line(dc, t, 31.6, 34.0, "Your *day*", Bold, 92, 1240, White);
        Line(dc, t, 31.9, 34.0, "Date, week, and a second clock.", Text, 40, 1390, Sub);
        // 34-41: pop-ups
        Line(dc, t, 34.3, 41.0, "Smart *pop-ups*", Bold, 92, 1240, White);
        Line(dc, t, 34.9, 36.3, "Volume", Semi, 48, 1390, Sub);
        Line(dc, t, 36.4, 37.8, "Charging", Semi, 48, 1390, Sub);
        Line(dc, t, 37.9, 39.3, "Screenshots", Semi, 48, 1390, Sub);
        Line(dc, t, 39.4, 41.0, "Camera & mic in use", Semi, 48, 1390, Sub);
        // 41-46: shelf
        Line(dc, t, 41.2, 46.0, "Drop files on it.", Bold, 88, 1180, White);
        Line(dc, t, 41.8, 46.0, "*Grab them* later.", Bold, 88, 1290, White);
        Line(dc, t, 43.4, 46.0, "Your Shelf, one hover away.", Text, 40, 1440, Sub);
        // 46-50: values
        Line(dc, t, 46.6, 50.0, "*Free.*", Bold, 104, 1130, White);
        Line(dc, t, 47.4, 50.0, "Open source.", Bold, 104, 1260, White);
        Line(dc, t, 48.2, 50.0, "No ads. No tracking.", Bold, 72, 1400, Sub);
    }

    static void EndCard(DrawingContext dc, double t)
    {
        double a = P(t, 50.4, 51.0);
        if (a <= 0) return;
        double pop = Back(P(t, 50.4, 51.2));
        double s = Lerp(0.6, 1, pop), size = 300 * s;
        dc.PushOpacity(Clamp(a * 1.5));
        Blob(dc, new Point(540, 700), 420, Coral, 0.25);
        dc.DrawImage(icon, new Rect(540 - size / 2, 700 - size / 2, size, size));
        dc.Pop();
        Line(dc, t, 50.9, 99, "Sapa", Bold, 150, 960, White);
        Line(dc, t, 51.4, 99, "means “to greet” in Indonesian", Text, 42, 1175, Sub);
        // "Coming soon" badge
        double b = EaseOut(P(t, 52.0, 52.5));
        if (b > 0)
        {
            var ft = Fmt("Coming soon for Windows", Semi, 46, Brush(Bg));
            var rc = new Rect(540 - ft.Width / 2 - 40, 1230 + (1 - b) * 40, ft.Width + 80, 92);
            dc.PushOpacity(b);
            dc.DrawRoundedRectangle(Brush(Coral), null, rc, 46, 46);
            dc.DrawText(ft, new Point(540 - ft.Width / 2, rc.Y + (92 - ft.Height) / 2));
            dc.Pop();
        }
    }

    static void Save(BitmapSource b, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using (var fs = File.Create(file)) enc.Save(fs);
    }
}
