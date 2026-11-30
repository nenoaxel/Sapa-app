// "Sapa - your desktop buddy" promo (31 s, 1080x1920, 30 fps). Follows storyboard v2: almost no
// text, Sapa as a little character, a day with Sapa, and the winking outro with the brand line.
// Uses Sapa's real captured visuals (assets\*.png at 3x) and pipes frames into FFmpeg.
//   Buddy.exe <ffmpeg.exe> <music.wav> <out.mp4>
//   Buddy.exe --stills <dir> 1.2,5,7.5 ...
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Buddy
{
    const int W = 1080, H = 1920, FPS = 60, BLUR = 4;   // 60 fps, 4 blended sub-frames per frame (motion blur)
    const double DUR = 31.0;
    static string Dir;
    static readonly Dictionary<string, BitmapSource> img = new Dictionary<string, BitmapSource>();
    static readonly Dictionary<string, Rect> pill = new Dictionary<string, Rect>();   // pill rect in image px
    static readonly Dictionary<string, Color> fill = new Dictionary<string, Color>();
    static BitmapSource icon, poster;

    static readonly Color Cream = Color.FromRgb(0xFF, 0xF8, 0xF3), Peach = Color.FromRgb(0xFF, 0xEC, 0xE3);
    static readonly Color DuskTop = Color.FromRgb(0x2A, 0x22, 0x3A), DuskBottom = Color.FromRgb(0x4A, 0x32, 0x4C);
    static readonly Color Coral = Color.FromRgb(0xFF, 0x7A, 0x6E), Ink = Color.FromRgb(0x1E, 0x17, 0x1A), PillC = Color.FromRgb(0x12, 0x0B, 0x0A);
    static readonly Color Muted = Color.FromRgb(0x8A, 0x7C, 0x80), Sand = Color.FromRgb(0xFF, 0xD9, 0xC4);
    static readonly Typeface Bold = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    static readonly Typeface Semi = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    static readonly Typeface Text = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    const string Slogan = "your desktop buddy.";

    [STAThread]
    static int Main(string[] args)
    {
        Dir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        Load();
        if (args[0] == "--stills")
        {
            Directory.CreateDirectory(args[1]);
            foreach (var s in args[2].Split(','))
            {
                double t = double.Parse(s, CultureInfo.InvariantCulture);
                Save(Frame(t), Path.Combine(args[1], "b" + t.ToString("00.00", CultureInfo.InvariantCulture) + ".png"));
            }
            return 0;
        }
        var psi = new ProcessStartInfo(args[0],
            "-y -loglevel error -f rawvideo -pix_fmt bgra -s " + W + "x" + H + " -r " + FPS + " -i - -i \"" + args[1] + "\" " +
            "-c:v libx264 -preset slow -crf 17 -pix_fmt yuv420p -profile:v high -c:a aac -b:a 192k -shortest -movflags +faststart \"" + args[2] + "\"")
        { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
        var p = Process.Start(psi);
        var stdin = p.StandardInput.BaseStream;
        var buf = new byte[W * H * 4];
        var acc = new int[W * H * 4];
        int frames = (int)(DUR * FPS);
        var sw = Stopwatch.StartNew();
        for (int f = 0; f < frames; f++)
        {
            Array.Clear(acc, 0, acc.Length);
            for (int s = 0; s < BLUR; s++)
            {
                double ts = (f + (s + 0.5) / BLUR * 0.5 - 0.25) / FPS;
                Frame(Math.Max(0, ts)).CopyPixels(buf, W * 4, 0);
                for (int i = 0; i < buf.Length; i++) acc[i] += buf[i];
            }
            for (int i = 0; i < buf.Length; i++) buf[i] = (byte)(acc[i] / BLUR);
            stdin.Write(buf, 0, buf.Length);
            if (f % 150 == 0) Console.WriteLine("frame " + f + "/" + frames + "  " + sw.Elapsed.TotalSeconds.ToString("0") + " s");
        }
        stdin.Close();
        p.WaitForExit();
        Console.WriteLine("done in " + sw.Elapsed.TotalSeconds.ToString("0") + " s, ffmpeg exit " + p.ExitCode);
        return p.ExitCode;
    }

    // ------------------------------------------------------------------ assets
    static void Load()
    {
        foreach (var f in Directory.GetFiles(Path.Combine(Dir, "assets"), "*.png"))
        {
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(f); b.EndInit(); b.Freeze();
            string name = Path.GetFileNameWithoutExtension(f);
            img[name] = b;
            if (name.StartsWith("file-")) continue;
            var cb = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            int w = cb.PixelWidth, h = cb.PixelHeight;
            var px = new byte[w * h * 4];
            cb.CopyPixels(px, w * 4, 0);
            int x0 = w, y0 = h, x1 = 0, y1 = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 235) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            pill[name] = new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            int i = (((y0 + y1) / 2) * w + x0 + 10) * 4;
            fill[name] = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
        }
        poster = img["file-poster"];
        var dec = BitmapDecoder.Create(new Uri(Path.GetFullPath(Path.Combine(Dir, "..", "src", "Sapa.ico"))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        icon = dec.Frames.OrderByDescending(fr => fr.PixelWidth).First();
    }

    // ------------------------------------------------------------------ helpers
    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double P(double t, double a, double b) { return Clamp((t - a) / (b - a)); }
    static double EaseOut(double x) { return 1 - Math.Pow(1 - x, 3); }
    static double EaseIn(double x) { return x * x * x; }
    static double EaseInOut(double x) { return x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2; }
    static double Back(double x) { const double c = 0.7; return 1 + (c + 1) * Math.Pow(x - 1, 3) + c * Math.Pow(x - 1, 2); }
    static double Lerp(double a, double b, double x) { return a + (b - a) * x; }
    static Rect Lerp(Rect a, Rect b, double x) { return new Rect(Lerp(a.X, b.X, x), Lerp(a.Y, b.Y, x), Math.Max(1, Lerp(a.Width, b.Width, x)), Math.Max(1, Lerp(a.Height, b.Height, x))); }
    static Color Lerp(Color a, Color b, double x) { return Color.FromRgb((byte)Lerp(a.R, b.R, x), (byte)Lerp(a.G, b.G, x), (byte)Lerp(a.B, b.B, x)); }
    static SolidColorBrush Br(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * Clamp(a)), c.R, c.G, c.B)); b.Freeze(); return b; }
    static FormattedText Fmt(string s, Typeface tf, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, b, 1.0); }
    static bool In(double t, double a, double b) { return t >= a && t < b; }

    // where a captured state lands: image origin so its pill is centred on cx, image top at oy, scale k (canvas px per image px)
    static Rect PillAt(string name, double cx, double oy, double k)
    {
        var r = pill[name];
        return new Rect(cx - 840 * k + r.X * k, oy + r.Y * k, r.Width * k, r.Height * k);
    }

    static void ImageAt(DrawingContext dc, string name, double cx, double oy, double k, double opacity = 1)
    {
        if (opacity <= 0) return;
        if (opacity < 1) dc.PushOpacity(opacity);
        dc.DrawImage(img[name], new Rect(cx - 840 * k, oy, 1680 * k, 690 * k));
        if (opacity < 1) dc.Pop();
    }

    static void Shadow(DrawingContext dc, Rect r, double radius, double a, bool dark = false)
    {
        var c = dark ? Colors.Black : Color.FromRgb(0x70, 0x30, 0x30);
        for (int i = 6; i >= 1; i--)
            dc.DrawRoundedRectangle(Br(c, a / 6), null, new Rect(r.X - i * 4, r.Y + i * 6, r.Width + i * 8, r.Height + i * 6), radius + i * 4, radius + i * 4);
    }

    // a rounded black shape morphing from rect a to rect b; content A fades out, content B fades in, both clipped to the shape
    static void Morph(DrawingContext dc, Rect a, Rect b, double m, Color fa, Color fb, double radMax,
                      Action<DrawingContext> ca, Action<DrawingContext> cb, double shadow = 0.22, bool dark = false)
    {
        double e = m >= 1 ? 1 : Back(Clamp(m));
        Rect r = Lerp(a, b, e);
        double rad = Math.Min(radMax, r.Height / 2);
        if (shadow > 0) Shadow(dc, r, rad, shadow, dark);
        dc.DrawRoundedRectangle(Br(Lerp(fa, fb, Clamp(m))), null, r, rad, rad);
        dc.PushClip(new RectangleGeometry(r, rad, rad));
        double oa = 1 - P(m, 0, 0.45), ob = m >= 1 ? 1 : P(m, 0.25, 0.85);
        if (ca != null && oa > 0) { dc.PushOpacity(oa); ca(dc); dc.Pop(); }
        if (cb != null && ob > 0) { dc.PushOpacity(ob); cb(dc); dc.Pop(); }
        dc.Pop();
    }

    // a captured state as a clean shape on the light background (its own dark-theme glow is clipped away)
    static void StateShape(DrawingContext dc, string name, double cx, double oy, double k, double shadow = 0.22)
    {
        var r = PillAt(name, cx, oy, k);
        Morph(dc, r, r, 1, fill[name], fill[name], 90 * k, null, d => ImageAt(d, name, cx, oy, k), shadow);
    }

    // the character's eyes inside rect r: open 0..1, wink closes the right eye, sleep closes both
    static void Eyes(DrawingContext dc, Rect r, double open, bool wink, double alpha = 1)
    {
        double ex = r.Width * 0.11, ew = r.Height * 0.16, eh = r.Height * 0.42, cy = r.Y + r.Height / 2;
        for (int side = -1; side <= 1; side += 2)
        {
            double x = r.X + r.Width / 2 + side * ex;
            double o = wink && side == 1 ? 0 : open;
            if (o < 0.18)
            {
                var g = new StreamGeometry();
                using (var s = g.Open()) { s.BeginFigure(new Point(x - ew * 1.3, cy), false, false); s.QuadraticBezierTo(new Point(x, cy + eh * 0.45), new Point(x + ew * 1.3, cy), true, true); }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(Br(Colors.White, alpha), ew * 0.55) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            }
            else
            {
                double h = eh * o;
                dc.DrawRoundedRectangle(Br(Colors.White, alpha), null, new Rect(x - ew / 2, cy - h / 2, ew, h), ew / 2, Math.Min(ew / 2, h / 2));
            }
        }
    }

    static void Face(DrawingContext dc, Rect r, double open, bool wink, double shadow = 0.22, bool dark = false)
    {
        Morph(dc, r, r, 1, PillC, PillC, 9999, null, null, shadow, dark);
        Eyes(dc, r, open, wink);
    }

    static void Cursor(DrawingContext dc, Point p, double s, double alpha)
    {
        if (alpha <= 0) return;
        var g = Geometry.Parse("M0,0 L0,17 L4.5,12.6 L7.6,19.6 L10.4,18.4 L7.4,11.6 L13,11.4 Z").Clone();
        g.Transform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(p.X, p.Y) } };
        dc.PushOpacity(alpha);
        dc.DrawGeometry(Br(Colors.White), new Pen(Br(Ink), 1.6), g);
        dc.Pop();
    }

    static void Note8th(DrawingContext dc, Point p, double s, double a, Color c)
    {
        if (a <= 0) return;
        var ft = Fmt("♪", Bold, 70 * s, Br(c, a));
        dc.DrawText(ft, new Point(p.X - ft.Width / 2, p.Y - ft.Height / 2));
    }

    static void Laptop(DrawingContext dc, Rect screen, double dim, Action<DrawingContext> onScreen)
    {
        var baseGeo = new StreamGeometry();
        using (var s = baseGeo.Open())
        {
            s.BeginFigure(new Point(screen.Left - 20, screen.Bottom + 18), true, true);
            s.LineTo(new Point(screen.Right + 20, screen.Bottom + 18), true, false);
            s.LineTo(new Point(screen.Right + 90, screen.Bottom + 70), true, false);
            s.LineTo(new Point(screen.Left - 90, screen.Bottom + 70), true, false);
        }
        baseGeo.Freeze();
        Shadow(dc, new Rect(screen.X, screen.Y, screen.Width, screen.Height + 70), 24, Lerp(0.25, 0.5, dim), dim > 0.5);
        dc.DrawGeometry(Br(Lerp(Color.FromRgb(0xD9, 0xD2, 0xD0), Color.FromRgb(0x8E, 0x86, 0x94), dim)), null, baseGeo);
        dc.DrawRoundedRectangle(Br(Color.FromRgb(0xB8, 0xB0, 0xAF), 1 - dim * 0.5), null, new Rect(screen.X + screen.Width / 2 - 70, screen.Bottom + 52, 140, 10), 5, 5);
        dc.DrawRoundedRectangle(Br(Color.FromRgb(0x1B, 0x18, 0x1C)), null, new Rect(screen.X - 18, screen.Y - 18, screen.Width + 36, screen.Height + 36), 22, 22);
        dc.PushClip(new RectangleGeometry(screen, 6, 6));
        var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sky.GradientStops.Add(new GradientStop(Lerp(Color.FromRgb(0xFF, 0xD9, 0xC4), Color.FromRgb(0x10, 0x0E, 0x20), dim), 0));
        sky.GradientStops.Add(new GradientStop(Lerp(Color.FromRgb(0xFF, 0x9F, 0x8C), Color.FromRgb(0x24, 0x18, 0x38), dim), 1));
        sky.Freeze();
        dc.DrawRectangle(sky, null, screen);
        dc.DrawEllipse(Br(Lerp(Color.FromRgb(0xFF, 0xF1, 0xC9), Color.FromRgb(0xE8, 0xE4, 0xFF), dim)), null,
            new Point(screen.X + screen.Width * 0.72, screen.Y + screen.Height * Lerp(0.62, 0.3, dim)), screen.Width * 0.09, screen.Width * 0.09);
        var hills = new StreamGeometry();
        using (var s = hills.Open())
        {
            s.BeginFigure(new Point(screen.Left, screen.Bottom), true, true);
            s.LineTo(new Point(screen.Left, screen.Top + screen.Height * 0.72), true, false);
            s.BezierTo(new Point(screen.Left + screen.Width * 0.3, screen.Top + screen.Height * 0.6), new Point(screen.Left + screen.Width * 0.6, screen.Top + screen.Height * 0.85), new Point(screen.Right, screen.Top + screen.Height * 0.7), true, false);
            s.LineTo(new Point(screen.Right, screen.Bottom), true, false);
        }
        hills.Freeze();
        dc.DrawGeometry(Br(Lerp(Color.FromRgb(0xE8, 0x72, 0x6A), Color.FromRgb(0x14, 0x10, 0x22), dim)), null, hills);
        if (onScreen != null) onScreen(dc);
        dc.Pop();
    }

    // ------------------------------------------------------------------ the frame
    // Soft version: slow-in/slow-out easing, gentle settles instead of springy bounces, longer
    // transitions, dissolves between scenes, a calm camera, and real motion blur when encoding.
    static RenderTargetBitmap surface;
    static int rendered;

    static RenderTargetBitmap Frame(double t)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Background(dc, t);
            // scenes overlap around their boundaries so they can dissolve into each other
            if (t < 3.0) S1(dc, t);
            if (t >= 3.0 && t < 6.45) S2(dc, t);
            if (t >= 5.9 && t < 9.45) S3(dc, t);
            if (t >= 8.95 && t < 14.4) S4(dc, t);
            if (t >= 13.9 && t < 18.5) S5(dc, t);
            if (t >= 18.0 && t < 23.0) S6(dc, t);
            if (t >= 23.0 && t < 26.0) S7(dc, t);
            if (t >= 26.0) S8(dc, t);
        }
        // one reusable surface: creating thousands of them exhausts Windows' graphics resources
        if (surface == null) surface = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        surface.Clear();
        surface.Render(dv);
        if (++rendered % 200 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return surface;
    }

    static double Smooth(double x) { return x * x * (3 - 2 * x); }                   // smoothstep
    static double Soft(double x) { return 1 - Math.Pow(1 - x, 4); }                   // gentle ease-out (quart)
    static double Dusk(double t) { return EaseInOut(P(t, 23.0, 24.0)) * (1 - EaseInOut(P(t, 26.0, 26.8))); }

    static void Background(DrawingContext dc, double t)
    {
        double d = Dusk(t);
        var g = new LinearGradientBrush(Lerp(Cream, DuskTop, d), Lerp(Peach, DuskBottom, d), 90); g.Freeze();
        dc.DrawRectangle(g, null, new Rect(0, 0, W, H));
        Glow(dc, new Point(860 + 60 * Math.Sin(t * 0.3), 380 + 50 * Math.Cos(t * 0.25)), 560, Lerp(Coral, Color.FromRgb(0x7B, 0x5C, 0xFF), d), 0.16);
        Glow(dc, new Point(180 + 50 * Math.Cos(t * 0.28), 1520 + 50 * Math.Sin(t * 0.22)), 600, Color.FromRgb(0xFF, 0xB8, 0x8C), 0.18 * (1 - d));
    }

    static void Glow(DrawingContext dc, Point c, double r, Color col, double a)
    {
        if (a <= 0) return;
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a), col.R, col.G, col.B), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1));
        g.Freeze();
        dc.DrawEllipse(g, null, c, r, r);
    }

    // a whole scene fading / drifting: opacity, scale about the centre, vertical drift (3 pushes)
    static void PushLayer(DrawingContext dc, double alpha, double scale, double dy, double rot = 0, double cy = 960)
    {
        dc.PushOpacity(Clamp(alpha));
        dc.PushTransform(new TranslateTransform(0, dy));
        var g = new TransformGroup();
        g.Children.Add(new ScaleTransform(scale, scale, 540, cy));
        g.Children.Add(new RotateTransform(rot, 540, cy));
        dc.PushTransform(g);
    }
    static void PopLayer(DrawingContext dc) { dc.Pop(); dc.Pop(); dc.Pop(); }

    // ------------------------------------------------------------------ 1: the dot floats down and says hi (0-3 s)
    static readonly Rect FaceRect = new Rect(300, 885, 480, 150);

    static Rect DotShape(double t)
    {
        const double cy = 960;
        if (t < 0.7) { double y = Lerp(-120, cy, Smooth(P(t, 0, 0.7)) * 0.6 + EaseIn(P(t, 0, 0.7)) * 0.4); return Circle(540, y, 42, 1, 1); }
        if (t < 0.92) { double q = Math.Sin(Math.PI * P(t, 0.7, 0.92)); return Circle(540, cy + 42 * 0.18 * q, 42, 1 + 0.22 * q, 1 - 0.18 * q); }
        if (t < 1.25) { double y = cy - 60 * Math.Sin(Math.PI * P(t, 0.92, 1.25)); return Circle(540, y, 42, 1, 1); }
        double s = Back(P(t, 1.25, 1.85));
        return Lerp(Circle(540, cy, 42, 1, 1), FaceRect, s);
    }

    static Rect Circle(double cx, double cy, double r, double sx, double sy) { return new Rect(cx - r * sx, cy - r * sy, 2 * r * sx, 2 * r * sy); }

    static void S1(DrawingContext dc, double t)
    {
        PushLayer(dc, 1, 1 + 0.05 * Math.Sin(Math.PI * Smooth(P(t, 1.4, 3.0))), 0);   // a gentle breath in and out, back to 1 for scene 2
        var r = DotShape(t);
        double rad = r.Height / 2;
        double air = Clamp((960 - (r.Y + r.Height / 2)) / 600);
        dc.DrawEllipse(Br(Color.FromRgb(0x70, 0x30, 0x30), 0.1 * (1 - air)), null, new Point(540, 1042), r.Width / 2 * (1 - air * 0.5) + 10, 14);
        Shadow(dc, r, rad, t > 1.25 ? 0.2 : 0.1);
        dc.DrawRoundedRectangle(Br(PillC), null, r, rad, rad);
        double gloss = 1 - P(t, 1.25, 1.6);
        if (gloss > 0) dc.DrawEllipse(Br(Colors.White, 0.45 * gloss), null, new Point(r.X + r.Width * 0.34, r.Y + r.Height * 0.3), r.Height * 0.13, r.Height * 0.13);
        double open = Soft(P(t, 1.8, 2.1));
        double blink = Math.Sin(Math.PI * P(t, 2.4, 2.62));
        if (open > 0) Eyes(dc, r, open * (1 - blink), false);
        // "hi!" bubble: grows in softly, then fades
        double bIn = Back(P(t, 2.0, 2.5)), bOut = Smooth(P(t, 2.75, 3.0));
        if (bIn > 0.01 && bOut < 1)
        {
            double s = Lerp(0.6, 1, bIn) * (1 - 0.08 * bOut);
            dc.PushOpacity(Clamp(bIn * 1.5) * (1 - bOut));
            dc.PushTransform(new ScaleTransform(s, s, 720, 870));
            Bubble(dc, new Point(720, 870), "hi!");
            dc.Pop();
            foreach (var p in new[] { new Point(250, 860), new Point(212, 925), new Point(860, 1070) })
                dc.DrawEllipse(Br(Coral, 0.8), null, p, 9 * bIn, 9 * bIn);
            dc.Pop();
        }
        PopLayer(dc);
    }

    static void Bubble(DrawingContext dc, Point tail, string text)
    {
        var ft = Fmt(text, Bold, 64, Br(Colors.White));
        var r = new Rect(tail.X + 10, tail.Y - 120, ft.Width + 64, 104);
        Shadow(dc, r, 46, 0.15);
        dc.DrawRoundedRectangle(Br(Coral), null, r, 46, 46);
        var g = new StreamGeometry();
        using (var s = g.Open()) { s.BeginFigure(tail, true, true); s.LineTo(new Point(r.X + 30, r.Bottom - 6), true, false); s.LineTo(new Point(r.X + 78, r.Bottom - 6), true, false); }
        g.Freeze();
        dc.DrawGeometry(Br(Coral), null, g);
        dc.DrawText(ft, new Point(r.X + 32, r.Y + (104 - ft.Height) / 2));
    }

    // ------------------------------------------------------------------ 2: docks on the laptop (3-6 s)
    static readonly Rect Screen2 = new Rect(150, 860, 780, 490);

    static Transform LaptopTransform(double t)
    {
        double inP = Soft(P(t, 3.0, 4.3));
        double rot = Lerp(-5, -2.5, inP) + 1.2 * Smooth(P(t, 4.3, 6.4));
        double s = Lerp(0.94, 1, inP) * (1 - 0.03 * Smooth(P(t, 4.5, 6.4)));
        var g = new TransformGroup();
        g.Children.Add(new SkewTransform(0, -3, 540, 1100));
        g.Children.Add(new ScaleTransform(s, s, 540, 1100));
        g.Children.Add(new RotateTransform(rot, 540, 1100));
        g.Children.Add(new TranslateTransform(0, (1 - inP) * 1000));
        return g;
    }

    static void S2(DrawingContext dc, double t)
    {
        double fade = 1 - Smooth(P(t, 5.9, 6.4));          // dissolves into the timer
        PushLayer(dc, fade, 1 + 0.03 * Smooth(P(t, 5.9, 6.4)), 0);
        var lt = LaptopTransform(t);
        double k = 160 / pill["pill-clock"].Width;
        double oy = Screen2.Y + 14 - pill["pill-clock"].Y * k;
        var target = PillAt("pill-clock", 540, oy, k);
        double dock = P(t, 4.3, 4.85);
        dc.PushTransform(lt);
        Laptop(dc, Screen2, 0, d =>
        {
            if (t >= 4.3)
                Morph(d, target, target, dock, PillC, fill["pill-clock"], 999,
                      dd => Eyes(dd, target, 1, false), dd => ImageAt(dd, "pill-clock", 540, oy, k), 0.12);
        });
        dc.Pop();
        if (t < 4.3)
        {
            var m = lt.Value;
            var dst = new Rect(m.Transform(target.TopLeft), m.Transform(target.BottomRight));
            double f = EaseInOut(P(t, 3.1, 4.3));
            Face(dc, Lerp(FaceRect, dst, f), 1, false, 0.2 * (1 - f));
        }
        PopLayer(dc);
    }

    // ------------------------------------------------------------------ 3: focus timer close-up (6-9 s)
    static void S3(DrawingContext dc, double t)
    {
        double k = 940 / pill["exp-timer"].Width;
        double oy = 900 - (pill["exp-timer"].Y + pill["exp-timer"].Height / 2) * k;
        double inP = Soft(P(t, 5.9, 6.7)), outP = Smooth(P(t, 8.75, 9.4));
        double s = Lerp(0.92, 1, inP) * (1 + 0.025 * Smooth(P(t, 6.7, 9.0)));
        PushLayer(dc, inP * (1 - outP), s, (1 - inP) * 60 - outP * 60, Lerp(-5, -3, inP), 900);
        StateShape(dc, "exp-timer", 540, oy, k);
        dc.PushTransform(new TranslateTransform(540 - 840 * k, oy));
        dc.PushTransform(new ScaleTransform(k, k));
        var c = new Point(444, 306);
        dc.DrawEllipse(Br(fill["exp-timer"]), null, c, 205, 205);
        double run = t < 7.3 ? 0 : 1500 * 0.4 * Smooth(P(t, 7.3, 9.0));   // eases into a time-lapse and back out
        double left = 1500 - run, frac = run / 1500;
        dc.DrawEllipse(null, new Pen(Br(Colors.White, 0.15), 21), c, 181.5, 181.5);
        if (frac > 0.001) dc.DrawGeometry(null, new Pen(Br(Coral), 21) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Arc(c, 181.5, frac));
        var digits = Fmt(((int)left / 60).ToString("00") + ":" + ((int)left % 60).ToString("00"), Semi, 96, Br(Colors.White));
        dc.DrawText(digits, new Point(c.X - digits.Width / 2, c.Y - digits.Height / 2 - 18));
        var lbl = Fmt("FOCUS", Bold, 30, Br(Coral));
        dc.DrawText(lbl, new Point(c.X - lbl.Width / 2, c.Y + 42));
        var btn = new Point(820, 335);
        double cm = EaseInOut(P(t, 6.5, 7.25));
        var cp = new Point(Lerp(1180, btn.X - 10, cm), Lerp(640, btn.Y - 6, cm));
        double press = Math.Sin(Math.PI * P(t, 7.3, 7.6));
        double ring = P(t, 7.3, 8.0);
        if (ring > 0 && ring < 1) dc.DrawEllipse(null, new Pen(Br(Coral, 0.5 * (1 - ring)), 6), btn, 60 + 110 * Soft(ring), 60 + 110 * Soft(ring));
        Cursor(dc, cp, 6 * (1 - 0.1 * press), 1 - Smooth(P(t, 7.8, 8.4)));
        dc.Pop(); dc.Pop();
        PopLayer(dc);
    }

    static Geometry Arc(Point c, double r, double frac)
    {
        frac = Math.Min(frac, 0.9999);
        double a = -Math.PI / 2 + frac * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(c.X, c.Y - r), false, false);
            s.ArcTo(new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    // ------------------------------------------------------------------ 4: music, then lyrics (9-14 s)
    static void S4(DrawingContext dc, double t)
    {
        double k = 980 / pill["pill-lyric-0"].Width;
        const double cx = 540;
        double oy = 860 - pill["pill-lyric-0"].Y * k;
        double inP = Soft(P(t, 8.95, 9.8)), outP = Smooth(P(t, 13.8, 14.35));
        // drifts in from the right, settles, then dissolves out
        PushLayer(dc, inP * (1 - outP), (1 + 0.015 * Math.Sin((t - 9) * 0.6)) * (1 - 0.03 * outP), -outP * 50, 0.6 * Math.Sin((t - 9) * 0.7), 900);
        dc.PushTransform(new TranslateTransform((1 - inP) * 260, 0));
        string music = "pill-music-" + ((int)(t * 6) % 8);
        int line = t < 12.2 ? 0 : t < 13.2 ? 1 : 2;
        string lyric = "pill-lyric-" + line;
        double m = P(t, 10.5, 11.2);
        if (t < 10.5) StateShape(dc, music, cx, oy, k);
        else
        {
            var ra = PillAt(music, cx, oy, k); var rb = PillAt(lyric, cx, oy, k);
            Morph(dc, ra, rb, m, fill[music], fill[lyric], 999, d => ImageAt(d, music, cx, oy, k), d =>
            {
                ImageAt(d, lyric, cx, oy, k);
                double start = line == 0 ? 11.2 : line == 1 ? 12.2 : 13.2;
                double typed = Smooth(P(t, start, start + 0.8));
                var pr = PillAt(lyric, cx, oy, k);
                double x0 = pr.X + 120 * k, x1 = pr.Right - 150 * k;
                double cover = Lerp(x0, x1, typed);
                // a soft edge on the typing reveal
                var edge = new LinearGradientBrush(Color.FromArgb(0, fill[lyric].R, fill[lyric].G, fill[lyric].B), fill[lyric], 0);
                edge.Freeze();
                d.DrawRectangle(edge, null, new Rect(cover - 60 * k, pr.Y + 10 * k, 60 * k, pr.Height - 20 * k));
                d.DrawRectangle(Br(fill[lyric]), null, new Rect(cover, pr.Y + 10 * k, Math.Max(0, x1 - cover + 4), pr.Height - 20 * k));
            });
        }
        dc.Pop();
        PopLayer(dc);
        for (int i = 0; i < 6; i++)
        {
            double born = 9.8 + i * 0.7, age = t - born;
            if (age < 0 || age > 2.6) continue;
            double a = Math.Sin(Math.PI * age / 2.6) * (1 - outP);
            Note8th(dc, new Point((i % 2 == 0 ? 190 : 880) + 30 * Math.Sin(age * 2 + i), 1180 - age * 120), 0.7 + 0.15 * (i % 3), 0.7 * a, Coral);
        }
    }

    // ------------------------------------------------------------------ 5: live moments, each floating in and out (14-18 s)
    static void S5(DrawingContext dc, double t)
    {
        string[] cuts = { "hud-download", "hud-screenshot", "hud-volume", "pill-camera-dot" };
        double[] ang = { -3, 2.5, -2, 3 };
        for (int i = 0; i < 4; i++)
        {
            double lt = t - (14.0 + i);
            if (lt < 0 || lt > (i == 3 ? 1.5 : 1.35)) continue;
            double inP = Soft(P(lt, 0, 0.55));
            double outP = i == 3 ? Smooth(P(t, 17.95, 18.45)) : Smooth(P(lt, 0.95, 1.35));
            string name = cuts[i];
            double width = i == 3 ? 640 : 880;
            double k = width / pill[name].Width;
            double oy = 900 - (pill[name].Y + pill[name].Height / 2) * k;
            double s = Lerp(0.94, 1, inP) * (1 + 0.025 * lt) * (1 - 0.04 * outP);
            PushLayer(dc, inP * (1 - outP), s, (1 - inP) * 28 - outP * 20, ang[i] * (1 - 0.3 * lt), 900);
            StateShape(dc, name, 540, oy, k, 0.22);
            if (i == 3)
            {
                var r = PillAt(name, 540, oy, k);
                double pulse = (lt * 1.2) % 1;
                dc.DrawEllipse(null, new Pen(Br(Color.FromRgb(0x30, 0xD1, 0x58), 0.45 * (1 - pulse)), 4), new Point(r.Right - 52 * k, r.Y + r.Height / 2), 14 + 34 * Soft(pulse), 14 + 34 * Soft(pulse));
            }
            PopLayer(dc);
        }
    }

    // ------------------------------------------------------------------ 6: hover, the reveal (18-23 s)
    static void S6(DrawingContext dc, double t)
    {
        double k = 960 / pill["exp-music-0"].Width;
        const double cx = 540;
        double oy = 700 - pill["exp-music-0"].Y * k;
        string music = "exp-music-" + ((int)(t * 5) % 4);
        double inP = Soft(P(t, 18.0, 18.7));
        double orbit = Smooth(P(t, 19.2, 23.0));
        double sway = P(t, 19.2, 19.9);
        double skew = 3.5 * Math.Sin(orbit * Math.PI * 1.1 - 0.5) * sway;
        double rot = -1.2 * Math.Sin(orbit * Math.PI) * sway;
        PushLayer(dc, inP, Lerp(0.9, 1, inP), (1 - inP) * 60, 0, 760);
        dc.PushTransform(new SkewTransform(skew, -skew * 0.3, 540, 900));
        dc.PushTransform(new RotateTransform(rot, 540, 900));
        var seq = new[] { Tuple.Create(20.1, "exp-weather"), Tuple.Create(20.9, "exp-today"), Tuple.Create(21.7, "exp-shelf") };
        if (t < 19.0) StateShape(dc, "pill-clock", cx, oy, k, 0.22);
        else if (t < 20.1)
        {
            double m = P(t, 19.0, 19.75);
            Morph(dc, PillAt("pill-clock", cx, oy, k), PillAt(music, cx, oy, k), m, fill["pill-clock"], fill[music], 90 * k,
                  d => ImageAt(d, "pill-clock", cx, oy, k), d => ImageAt(d, music, cx, oy, k), 0.22);
        }
        else
        {
            int idx = t < 20.9 ? 0 : t < 21.7 ? 1 : 2;
            string cur = seq[idx].Item2, prev = idx == 0 ? music : seq[idx - 1].Item2;
            double m = EaseInOut(P(t, seq[idx].Item1, seq[idx].Item1 + 0.7));
            var r = PillAt(cur, cx, oy, k);
            Shadow(dc, r, 90 * k, 0.22);
            dc.DrawRoundedRectangle(Br(fill[cur]), null, r, 90 * k, 90 * k);
            dc.PushClip(new RectangleGeometry(r, 90 * k, 90 * k));
            double dx = -r.Width * m;
            if (m < 1) { dc.PushTransform(new TranslateTransform(dx, 0)); ImageAt(dc, prev, cx, oy, k, 1 - m * 0.5); dc.Pop(); }
            dc.PushTransform(new TranslateTransform(dx + r.Width, 0)); ImageAt(dc, cur, cx, oy, k, 0.5 + 0.5 * m); dc.Pop();
            dc.Pop();
            double land = Math.Sin(Math.PI * P(t, 22.65, 23.0));
            if (land > 0) dc.DrawRoundedRectangle(null, new Pen(Br(Coral, 0.45 * land), 5), r, 90 * k, 90 * k);
        }
        dc.Pop(); dc.Pop();
        PopLayer(dc);
        double cm = EaseInOut(P(t, 18.3, 19.0));
        Cursor(dc, new Point(Lerp(880, 600, cm), Lerp(1250, 760, cm)), 2.4, inP * (1 - Smooth(P(t, 19.4, 19.9))));
        double f = P(t, 21.9, 22.7);
        if (f > 0 && f < 1)
        {
            double e = EaseInOut(f);
            var c = new Point(Lerp(900, 600, e), Lerp(1560, 930, e) - Math.Sin(Math.PI * e) * 70);
            double s = Lerp(1, 0.4, e), w = 170 * s, h = 226 * s;
            var rc = new Rect(c.X - w / 2, c.Y - h / 2, w, h);
            dc.PushOpacity(1 - Smooth(P(f, 0.8, 1)));
            dc.PushTransform(new RotateTransform(Lerp(10, 0, e), c.X, c.Y));
            Shadow(dc, rc, 14 * s, 0.22);
            dc.PushClip(new RectangleGeometry(rc, 14 * s, 14 * s)); dc.DrawImage(poster, rc); dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen(Br(Colors.White), 6 * s), rc, 14 * s, 14 * s);
            dc.Pop(); dc.Pop();
        }
    }

    // ------------------------------------------------------------------ 7: good night (23-26 s)
    static readonly Rect NightFace = new Rect(330, 700, 420, 130);
    static readonly Rect Screen7 = new Rect(150, 1120, 780, 490);

    static void S7(DrawingContext dc, double t)
    {
        double up = Soft(P(t, 23.2, 24.3));
        dc.PushTransform(new TranslateTransform(0, (1 - up) * 900));
        Laptop(dc, Screen7, 1, null);
        dc.Pop();
        double k = 960 / pill["exp-shelf"].Width;
        double oy = 700 - pill["exp-shelf"].Y * k;
        double m = Smooth(P(t, 23.0, 23.85));
        double open = t < 24.3 ? 1 : 1 - Smooth(P(t, 24.3, 25.1));
        bool wink = t >= 25.6;
        if (t >= 25.4) open = Soft(P(t, 25.4, 25.6));
        if (m < 1)
        {
            var r = Lerp(PillAt("exp-shelf", 540, oy, k), NightFace, m);
            double rad = Math.Min(90 * k, r.Height / 2);
            Shadow(dc, r, rad, 0.3, true);
            dc.DrawRoundedRectangle(Br(Lerp(fill["exp-shelf"], PillC, m)), null, r, rad, rad);
            dc.PushClip(new RectangleGeometry(r, rad, rad));
            dc.PushOpacity(1 - P(m, 0, 0.5)); ImageAt(dc, "exp-shelf", 540, oy, k); dc.Pop();
            dc.Pop();
            Eyes(dc, r, 1, false, P(m, 0.5, 1));
        }
        else
        {
            double br = t > 25.1 && t < 25.4 ? 0.02 * Math.Sin((t - 25.1) * 10) : 0;
            var r = new Rect(NightFace.X - NightFace.Width * br / 2, NightFace.Y, NightFace.Width * (1 + br), NightFace.Height);
            Face(dc, r, open, wink, 0.3, true);
        }
        for (int i = 0; i < 2; i++)
        {
            double born = 24.9 + i * 0.35, age = t - born;
            if (age < 0 || age > 1.2) continue;
            var z = Fmt("z", Bold, 54 + i * 14, Br(Sand, Math.Sin(Math.PI * age / 1.2)));
            dc.DrawText(z, new Point(760 + i * 40 + age * 25, 680 - i * 50 - age * 55));
        }
        double sp = Math.Sin(Math.PI * P(t, 25.6, 26.1));
        if (sp > 0) Sparkle(dc, new Point(NightFace.Right + 30, NightFace.Y - 10), 30 * sp, Sand);
    }

    static void Sparkle(DrawingContext dc, Point c, double r, Color col)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(c.X, c.Y - r), true, true);
            s.QuadraticBezierTo(c, new Point(c.X + r, c.Y), true, false);
            s.QuadraticBezierTo(c, new Point(c.X, c.Y + r), true, false);
            s.QuadraticBezierTo(c, new Point(c.X - r, c.Y), true, false);
            s.QuadraticBezierTo(c, new Point(c.X, c.Y - r), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(Br(col), null, g);
    }

    // ------------------------------------------------------------------ 8: outro - your desktop buddy (26-31 s)
    static void S8(DrawingContext dc, double t)
    {
        double down = EaseInOut(P(t, 26.0, 26.8));
        if (down < 1) { dc.PushOpacity(1 - down); dc.PushTransform(new TranslateTransform(0, down * 600)); Laptop(dc, Screen7, 1, null); dc.Pop(); dc.Pop(); }
        var dot = Circle(540, 690, 42, 1, 1);
        double shrink = EaseInOut(P(t, 26.0, 26.75));
        double popP = P(t, 26.85, 27.55);
        if (t < 26.85)
        {
            var r = Lerp(NightFace, dot, shrink);
            Shadow(dc, r, r.Height / 2, 0.2);
            dc.DrawRoundedRectangle(Br(PillC), null, r, r.Height / 2, r.Height / 2);
            if (shrink < 0.6) Eyes(dc, r, 0, true, 1 - shrink / 0.6);
            if (shrink > 0.5) dc.DrawEllipse(Br(Colors.White, 0.45 * (shrink - 0.5) * 2), null, new Point(r.X + r.Width * 0.34, r.Y + r.Height * 0.3), r.Height * 0.13, r.Height * 0.13);
        }
        else
        {
            double ring = P(t, 26.85, 27.6);
            if (ring < 1) dc.DrawEllipse(null, new Pen(Br(Coral, 0.4 * (1 - ring)), 6), new Point(540, 690), 70 + 180 * Soft(ring), 70 + 180 * Soft(ring));
            double s = Back(popP);
            Glow(dc, new Point(540, 690), 380 * Clamp(s), Coral, 0.28);
            var ir = new Rect(540 - 150 * s, 690 - 150 * s, 300 * s, 300 * s);
            if (s > 0.02)
            {
                dc.PushOpacity(Clamp(popP * 2.5));
                Shadow(dc, ir, 70 * s, 0.22);
                dc.DrawImage(icon, ir);
                var fr = new Rect(ir.X + 44 * s, ir.Y + 59 * s, 214 * s, 66 * s);
                double eyes = P(t, 27.35, 27.6);
                if (eyes > 0)
                {
                    dc.DrawRoundedRectangle(Br(PillC), null, fr, fr.Height / 2, fr.Height / 2);
                    Eyes(dc, fr, Soft(eyes), t >= 27.75 && t < 29.0);
                }
                double sp = Math.Sin(Math.PI * P(t, 27.75, 28.35));
                if (sp > 0) Sparkle(dc, new Point(ir.Right + 10, ir.Y + 20), 32 * sp, Coral);
                dc.Pop();
            }
        }
        Note8th(dc, new Point(735 + 8 * Math.Sin(t * 2), 470 - 40 * P(t, 27.75, 29.6)), 0.7, Math.Sin(Math.PI * P(t, 27.75, 29.6)) * 0.85, Coral);
        Note8th(dc, new Point(800 + 8 * Math.Cos(t * 2), 420 - 40 * P(t, 28.0, 29.9)), 0.9, Math.Sin(Math.PI * P(t, 28.0, 29.9)) * 0.85, Coral);
        double wm = Soft(P(t, 28.0, 28.7));
        if (wm > 0)
        {
            var name = Fmt("Sapa", Bold, 170, Br(Ink, wm));
            dc.DrawText(name, new Point(540 - name.Width / 2, 900 + (1 - wm) * 40));
        }
        // the brand line fades in letter by letter, then the swoosh draws itself
        var full = Fmt(Slogan, Semi, 64, Br(Coral));
        double tx = 540 - full.Width / 2, ty = 1120;
        double typed = P(t, 28.6, 29.5) * Slogan.Length;
        double x = tx;
        for (int i = 0; i < Slogan.Length; i++)
        {
            var ch = Fmt(Slogan[i].ToString(), Semi, 64, Br(Coral, Clamp(typed - i)));
            var chW = Fmt(Slogan.Substring(0, i + 1), Semi, 64, Br(Coral)).WidthIncludingTrailingWhitespace;
            if (typed - i > 0) dc.DrawText(ch, new Point(tx + chW - ch.WidthIncludingTrailingWhitespace, ty + (1 - Clamp(typed - i)) * 10));
        }
        double sw = Smooth(P(t, 29.4, 30.1));
        if (sw > 0)
        {
            dc.PushClip(new RectangleGeometry(new Rect(tx, ty + 60, full.Width * sw + 10, 80)));
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(new Point(tx + 16, ty + 96), false, false); s.QuadraticBezierTo(new Point(540, ty + 118), new Point(tx + full.Width - 6, ty + 88), true, true); }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(Br(Coral, 0.7), 8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            dc.Pop();
        }
        double soon = Soft(P(t, 29.9, 30.6));
        if (soon > 0)
        {
            var ft = Fmt("Coming soon for Windows", Text, 38, Br(Muted, soon));
            dc.DrawText(ft, new Point(540 - ft.Width / 2, 1300 + (1 - soon) * 15));
        }
    }

    static void Save(BitmapSource b, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using (var fs = File.Create(file)) enc.Save(fs);
    }
}
