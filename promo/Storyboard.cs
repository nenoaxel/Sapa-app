// Storyboard pictures for "Say hi to Sapa": one frame per scene (light, warm look, Sapa as a
// little character), drawn with WPF using the real captured notch visuals in assets\.
//   Storyboard.exe <out dir>   -> frame-1.png ... frame-8.png and storyboard.png (the sheet)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

static class Storyboard
{
    const int W = 1080, H = 1920;
    static string Dir;
    static readonly Dictionary<string, BitmapSource> img = new Dictionary<string, BitmapSource>();
    static readonly Dictionary<string, Rect> pill = new Dictionary<string, Rect>();   // pill rect in image pixels
    static BitmapSource icon;

    static readonly Color Peach = Color.FromRgb(0xFF, 0xEE, 0xE6), Cream = Color.FromRgb(0xFF, 0xF8, 0xF3);
    static readonly Color Coral = Color.FromRgb(0xFF, 0x7A, 0x6E), Ink = Color.FromRgb(0x1E, 0x17, 0x1A), Pill = Color.FromRgb(0x12, 0x0B, 0x0A);
    static readonly Color Muted = Color.FromRgb(0x8A, 0x7C, 0x80);
    static readonly Typeface Bold = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    static readonly Typeface Semi = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    static readonly Typeface Text = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    [STAThread]
    static int Main(string[] args)
    {
        Dir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        string outDir = args[0];
        Directory.CreateDirectory(outDir);
        Load();
        var frames = new List<BitmapSource>();
        var scenes = new Action<DrawingContext>[] { S1, S2, S3, S4, S5, S6, S7, S8 };
        for (int i = 0; i < scenes.Length; i++)
        {
            var b = Draw(W, H, scenes[i]);
            Save(b, Path.Combine(outDir, "frame-" + (i + 1) + ".png"));
            frames.Add(b);
        }
        Sheet(frames, Path.Combine(outDir, "storyboard.png"));
        return 0;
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
        }
        var dec = BitmapDecoder.Create(new Uri(Path.GetFullPath(Path.Combine(Dir, "..", "src", "Sapa.ico"))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        icon = dec.Frames.OrderByDescending(fr => fr.PixelWidth).First();
    }

    // draws the captured state so its pill lands at centre (cx, top) with the given pill width
    static void State(DrawingContext dc, string name, double cx, double top, double width, double opacity = 1)
    {
        var r = pill[name];
        double s = width / r.Width;
        var b = img[name];
        var dest = new Rect(cx - (r.X + r.Width / 2) * s, top - r.Y * s, b.PixelWidth * s, b.PixelHeight * s);
        if (opacity < 1) dc.PushOpacity(opacity);
        dc.DrawImage(b, dest);
        if (opacity < 1) dc.Pop();
    }

    // ------------------------------------------------------------------ helpers
    static SolidColorBrush Br(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B)); b.Freeze(); return b; }
    static FormattedText Fmt(string s, Typeface tf, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, b, 1.0); }

    static void Bg(DrawingContext dc, Color top, Color bottom)
    {
        var g = new LinearGradientBrush(top, bottom, 90); g.Freeze();
        dc.DrawRectangle(g, null, new Rect(0, 0, W, H));
        Glow(dc, new Point(880, 360), 520, Coral, 0.16);
        Glow(dc, new Point(160, 1500), 560, Color.FromRgb(0xFF, 0xB8, 0x8C), 0.18);
    }

    static void Glow(DrawingContext dc, Point c, double r, Color col, double a)
    {
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a), col.R, col.G, col.B), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1));
        g.Freeze();
        dc.DrawEllipse(g, null, c, r, r);
    }

    // typewriter caption: the text, with a blinking caret after it
    static void Caption(DrawingContext dc, string text, double y, string highlight = null, bool dark = false)
    {
        var ft = Fmt(text, Bold, 76, Br(dark ? Colors.White : Ink));
        if (highlight != null) { int i = text.IndexOf(highlight); if (i >= 0) ft.SetForegroundBrush(Br(Coral), i, highlight.Length); }
        double x = 540 - ft.Width / 2;
        dc.DrawText(ft, new Point(x, y));
        dc.DrawRoundedRectangle(Br(Coral), null, new Rect(x + ft.Width + 10, y + 14, 8, ft.Height - 24), 3, 3);
    }

    static void Note(DrawingContext dc, string text, double y, bool dark = false)
    {
        var ft = Fmt(text, Text, 38, Br(dark ? Color.FromRgb(0xC8, 0xC0, 0xD0) : Muted));
        ft.MaxTextWidth = 900; ft.TextAlignment = TextAlignment.Center;
        dc.DrawText(ft, new Point(90, y));
    }

    static void Shadow(DrawingContext dc, Rect r, double radius, double a = 0.18)
    {
        for (int i = 6; i >= 1; i--)
            dc.DrawRoundedRectangle(Br(Color.FromRgb(0x60, 0x30, 0x30), a / 6), null, new Rect(r.X - i * 4, r.Y + i * 5, r.Width + i * 8, r.Height + i * 6), radius + i * 4, radius + i * 4);
    }

    // the character: a black pill with two capsule eyes (open, closed or winking)
    static void Face(DrawingContext dc, Rect r, string mood)
    {
        Shadow(dc, r, r.Height / 2);
        dc.DrawRoundedRectangle(Br(Pill), null, r, r.Height / 2, r.Height / 2);
        double ex = r.Width * 0.11, ew = r.Height * 0.16, eh = r.Height * 0.42, cy = r.Y + r.Height / 2;
        for (int side = -1; side <= 1; side += 2)
        {
            double x = r.X + r.Width / 2 + side * ex;
            bool closed = mood == "sleep" || (mood == "wink" && side == 1);
            if (closed)
            {
                var g = new StreamGeometry();
                using (var s = g.Open()) { s.BeginFigure(new Point(x - ew * 1.3, cy), false, false); s.QuadraticBezierTo(new Point(x, cy + eh * 0.45), new Point(x + ew * 1.3, cy), true, true); }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(Br(Colors.White), ew * 0.55) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            }
            else
            {
                dc.DrawRoundedRectangle(Br(Colors.White), null, new Rect(x - ew / 2, cy - eh / 2, ew, eh), ew / 2, ew / 2);
                dc.DrawEllipse(Br(Colors.White, 0.9), null, new Point(x + ew * 0.1, cy - eh * 0.25), ew * 0.18, ew * 0.18);
            }
        }
    }

    static void Cursor(DrawingContext dc, Point p, double s = 2.2)
    {
        var g = Geometry.Parse("M0,0 L0,17 L4.5,12.6 L7.6,19.6 L10.4,18.4 L7.4,11.6 L13,11.4 Z").Clone();
        g.Transform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(p.X, p.Y) } };
        dc.DrawGeometry(Br(Colors.White), new Pen(Br(Ink), 1.5), g);
    }

    static void Arrow(DrawingContext dc, Point a, Point b, Color c)
    {
        var pen = new Pen(Br(c, 0.75), 5) { DashStyle = new DashStyle(new double[] { 2, 2 }, 0), StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, a, b);
        double ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
        var head = new Pen(Br(c, 0.75), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(head, b, new Point(b.X - 26 * Math.Cos(ang - 0.5), b.Y - 26 * Math.Sin(ang - 0.5)));
        dc.DrawLine(head, b, new Point(b.X - 26 * Math.Cos(ang + 0.5), b.Y - 26 * Math.Sin(ang + 0.5)));
    }

    // a laptop seen slightly from above: screen (with wallpaper) and a keyboard base
    static void Laptop(DrawingContext dc, Rect screen, bool dim, Action<DrawingContext> onScreen)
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
        Shadow(dc, new Rect(screen.X, screen.Y, screen.Width, screen.Height + 70), 24, 0.25);
        dc.DrawGeometry(Br(Color.FromRgb(0xD9, 0xD2, 0xD0)), null, baseGeo);
        dc.DrawRoundedRectangle(Br(Color.FromRgb(0xB8, 0xB0, 0xAF)), null, new Rect(540 - 70, screen.Bottom + 52, 140, 10), 5, 5);
        var bezel = new Rect(screen.X - 18, screen.Y - 18, screen.Width + 36, screen.Height + 36);
        dc.DrawRoundedRectangle(Br(Color.FromRgb(0x1B, 0x18, 0x1C)), null, bezel, 22, 22);
        dc.PushClip(new RectangleGeometry(screen, 6, 6));
        var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sky.GradientStops.Add(new GradientStop(dim ? Color.FromRgb(0x10, 0x0E, 0x20) : Color.FromRgb(0xFF, 0xD9, 0xC4), 0));
        sky.GradientStops.Add(new GradientStop(dim ? Color.FromRgb(0x24, 0x18, 0x38) : Color.FromRgb(0xFF, 0x9F, 0x8C), 1));
        sky.Freeze();
        dc.DrawRectangle(sky, null, screen);
        dc.DrawEllipse(Br(dim ? Color.FromRgb(0xE8, 0xE4, 0xFF) : Color.FromRgb(0xFF, 0xF1, 0xC9), dim ? 0.8 : 1), null, new Point(screen.X + screen.Width * 0.72, screen.Y + screen.Height * (dim ? 0.3 : 0.62)), screen.Width * 0.09, screen.Width * 0.09);
        var hills = new StreamGeometry();
        using (var s = hills.Open())
        {
            s.BeginFigure(new Point(screen.Left, screen.Bottom), true, true);
            s.LineTo(new Point(screen.Left, screen.Top + screen.Height * 0.72), true, false);
            s.BezierTo(new Point(screen.Left + screen.Width * 0.3, screen.Top + screen.Height * 0.6), new Point(screen.Left + screen.Width * 0.6, screen.Top + screen.Height * 0.85), new Point(screen.Right, screen.Top + screen.Height * 0.7), true, false);
            s.LineTo(new Point(screen.Right, screen.Bottom), true, false);
        }
        hills.Freeze();
        dc.DrawGeometry(Br(dim ? Color.FromRgb(0x14, 0x10, 0x22) : Color.FromRgb(0xE8, 0x72, 0x6A)), null, hills);
        onScreen(dc);
        dc.Pop();
    }

    // ------------------------------------------------------------------ the 8 scenes
    // Almost no text on screen: the pictures tell the story. Only a tiny "hi!" bubble in scene 1
    // and the brand line in the outro. Motion notes live on the sheet, not in the frames.
    static readonly string Slogan = "your desktop buddy.";

    static void Bubble(DrawingContext dc, Point tail, string text)
    {
        var ft = Fmt(text, Bold, 64, Br(Colors.White));
        var r = new Rect(tail.X + 10, tail.Y - 120, ft.Width + 64, 104);
        Shadow(dc, r, 40, 0.15);
        dc.DrawRoundedRectangle(Br(Coral), null, r, 46, 46);
        var g = new StreamGeometry();
        using (var s = g.Open()) { s.BeginFigure(tail, true, true); s.LineTo(new Point(r.X + 30, r.Bottom - 6), true, false); s.LineTo(new Point(r.X + 78, r.Bottom - 6), true, false); }
        g.Freeze();
        dc.DrawGeometry(Br(Coral), null, g);
        dc.DrawText(ft, new Point(r.X + 32, r.Y + (104 - ft.Height) / 2));
    }

    static void Note8th(DrawingContext dc, Point p, double s, double a)
    {
        var ft = Fmt("♪", Bold, 70 * s, Br(Coral, a));
        dc.DrawText(ft, p);
    }

    static void S1(DrawingContext dc)   // the dot drops in, stretches into the pill, opens its eyes: "hi!"
    {
        Bg(dc, Cream, Peach);
        dc.DrawEllipse(Br(Pill, 0.10), null, new Point(540, 420), 40, 40);
        dc.DrawEllipse(Br(Pill, 0.20), null, new Point(540, 620), 44, 40);
        dc.DrawRoundedRectangle(Br(Pill, 0.30), null, new Rect(470, 770, 140, 64), 32, 32);
        Arrow(dc, new Point(650, 420), new Point(650, 760), Coral);
        Face(dc, new Rect(300, 940, 480, 150), "open");
        Bubble(dc, new Point(720, 930), "hi!");
        foreach (var p in new[] { new Point(250, 910), new Point(215, 980), new Point(860, 1110) })
            dc.DrawEllipse(Br(Coral, 0.8), null, p, 9, 9);
    }

    static void S2(DrawingContext dc)   // flies up and docks at the top of a laptop
    {
        Bg(dc, Cream, Peach);
        var screen = new Rect(150, 780, 780, 490);
        dc.PushTransform(new SkewTransform(0, -4, 540, 1020));
        Laptop(dc, screen, false, d => State(d, "pill-clock", 540, screen.Y + 10, 170));
        dc.Pop();
        Face(dc, new Rect(420, 430, 240, 74), "open");
        Arrow(dc, new Point(540, 530), new Point(540, 760), Coral);
    }

    static void S3(DrawingContext dc)   // focus timer close-up
    {
        Bg(dc, Cream, Peach);
        dc.PushTransform(new RotateTransform(-4, 540, 1050));
        Shadow(dc, new Rect(80, 870, 920, 410), 70, 0.22);
        State(dc, "exp-timer", 540, 870, 920);
        dc.Pop();
        Cursor(dc, new Point(470, 1130));
    }

    static void S4(DrawingContext dc)   // a song starts, lyrics type in
    {
        Bg(dc, Cream, Peach);
        State(dc, "pill-music-3", 540, 760, 540, 0.9);
        Arrow(dc, new Point(540, 890), new Point(540, 1040), Coral);
        for (int i = 5; i >= 1; i--) State(dc, "pill-lyric-0", 540 - i * 46, 1080, 960, 0.07);   // whip-pan smear
        Shadow(dc, new Rect(60, 1080, 960, 80), 40, 0.2);
        State(dc, "pill-lyric-0", 540, 1080, 960);
        Note8th(dc, new Point(170, 1250), 1, 0.8);
        Note8th(dc, new Point(820, 1300), 0.8, 0.6);
        Note8th(dc, new Point(300, 1380), 0.6, 0.5);
    }

    static void S5(DrawingContext dc)   // live moments: 4 quick cuts
    {
        Bg(dc, Cream, Peach);
        var cuts = new[] { "hud-download", "hud-screenshot", "hud-volume", "pill-camera-dot" };
        for (int i = 0; i < 4; i++)
        {
            double y = 520 + i * 200, ang = i % 2 == 0 ? -3 : 3;
            dc.PushTransform(new RotateTransform(ang, 540, y + 40));
            Shadow(dc, i == 3 ? new Rect(260, y, 560, 84) : new Rect(140, y, 800, 84), 42, 0.18);
            State(dc, cuts[i], 540, y, i == 3 ? 560 : 800);
            dc.Pop();
        }
    }

    static void S6(DrawingContext dc)   // hover: the big reveal, 3D orbit, a file lands on the Shelf
    {
        Bg(dc, Cream, Peach);
        dc.PushOpacity(0.5);
        State(dc, "exp-weather", 300, 470, 520);
        State(dc, "exp-today", 780, 490, 520);
        dc.Pop();
        dc.PushTransform(new SkewTransform(-6, 3, 540, 900));
        Shadow(dc, new Rect(70, 720, 940, 420), 70, 0.25);
        State(dc, "exp-shelf", 540, 720, 940);
        dc.Pop();
        var card = new Rect(760, 1190, 150, 200);
        dc.PushTransform(new RotateTransform(10, card.X + 75, card.Y + 100));
        Shadow(dc, card, 14, 0.25);
        dc.PushClip(new RectangleGeometry(card, 14, 14)); dc.DrawImage(img["file-poster"], card); dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(Br(Colors.White), 6), card, 14, 14);
        dc.Pop();
        Arrow(dc, new Point(780, 1200), new Point(640, 1030), Coral);
        Cursor(dc, new Point(600, 670));
    }

    static void S7(DrawingContext dc)   // evening: sleepy eyes, then a wink
    {
        Bg(dc, Color.FromRgb(0x2A, 0x22, 0x3A), Color.FromRgb(0x4A, 0x32, 0x4C));
        var screen = new Rect(150, 900, 780, 490);
        Laptop(dc, screen, true, d => { });
        Face(dc, new Rect(240, 520, 360, 112), "sleep");
        var z = Fmt("z z", Bold, 60, Br(Color.FromRgb(0xFF, 0xD9, 0xC4), 0.85));
        dc.DrawText(z, new Point(610, 440));
        Arrow(dc, new Point(610, 600), new Point(700, 680), Color.FromRgb(0xFF, 0xD9, 0xC4));
        Face(dc, new Rect(690, 690, 250, 78), "wink");
    }

    static void S8(DrawingContext dc)   // outro: dot -> app icon, wordmark, brand line, "ding-dong" sound logo
    {
        Bg(dc, Cream, Peach);
        dc.DrawEllipse(Br(Pill, 0.85), null, new Point(250, 470), 40, 40);
        dc.DrawEllipse(Br(Colors.White, 0.5), null, new Point(238, 456), 10, 10);
        Arrow(dc, new Point(310, 480), new Point(410, 560), Coral);
        Glow(dc, new Point(540, 690), 360, Coral, 0.3);
        Shadow(dc, new Rect(390, 540, 300, 300), 70, 0.25);
        dc.DrawImage(icon, new Rect(390, 540, 300, 300));
        // the icon winks back (the character lives in the icon's pill)
        Face(dc, new Rect(434, 599, 214, 66), "wink");
        var name = Fmt("Sapa", Bold, 170, Br(Ink));
        dc.DrawText(name, new Point(540 - name.Width / 2, 890));
        // brand line, casual and lowercase, with a hand-drawn swoosh
        var tag = Fmt(Slogan, Semi, 60, Br(Coral));
        double tx = 540 - tag.Width / 2, ty = 1110;
        dc.DrawText(tag, new Point(tx, ty));
        var sw = new StreamGeometry();
        using (var s = sw.Open()) { s.BeginFigure(new Point(tx + 20, ty + 92), false, false); s.QuadraticBezierTo(new Point(540, ty + 112), new Point(tx + tag.Width - 10, ty + 84), true, true); }
        sw.Freeze();
        dc.DrawGeometry(null, new Pen(Br(Coral, 0.7), 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, sw);
        // sound logo: two rising chime notes
        Note8th(dc, new Point(700, 470), 0.7, 0.7);
        Note8th(dc, new Point(760, 420), 0.9, 0.9);
        var soon = Fmt("Coming soon for Windows", Text, 36, Br(Muted));
        dc.DrawText(soon, new Point(540 - soon.Width / 2, 1300));
    }

    // ------------------------------------------------------------------ output
    static RenderTargetBitmap Draw(int w, int h, Action<DrawingContext> scene)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) scene(dc);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return rtb;
    }

    static void Sheet(List<BitmapSource> frames, string file)
    {
        string[] titles = { "Hi!", "Docks on the laptop", "Focus timer", "Music + lyrics", "Live moments", "Hover: the reveal", "Good night", "Outro: say hi" };
        string[] times = { "0-3 s", "3-6 s", "6-9 s", "9-14 s", "14-18 s", "18-23 s", "23-26 s", "26-31 s" };
        string[] notes =
        {
            "A glossy dot drops in, bounces, stretches into the pill. Two eyes open, blink, and a “hi!” bubble pops. Sound: a soft pop.",
            "Sapa flies up and docks on a tilted laptop; the eyes turn into the clock. Camera pulls back, gentle 3D tilt.",
            "Tight, tilted close-up. The cursor clicks Start; the coral ring counts down 25:00, 24:59… Sound: ticks.",
            "The song starts: the pill stretches for album art and a dancing equalizer, whip pan with motion blur, lyric lines type in on the beat.",
            "Four fast cuts on the beat, each a fresh angle: download done, screenshot, volume up, camera on for a call.",
            "The cursor hovers: the pill opens into the full card. Slow 3D orbit, pages flick past, a file card lands on the Shelf.",
            "Evening: the pill shrinks, the screen dims, the eyes close sleepily (z z)… then one eye winks.",
            "The pill shrinks into the glossy dot, which pops into the app icon; the icon winks. “Sapa” + brand line, with a two-note “ding-dong” sound logo on the wink."
        };
        const double fw = 432, fh = 768, gap = 36, top = 190, labelH = 220;
        int cols = 4, rows = 2;
        double sw = gap + cols * (fw + gap), sh = top + rows * (fh + labelH + gap) + 10;
        var b = Draw((int)sw, (int)sh, dc =>
        {
            dc.DrawRectangle(Br(Color.FromRgb(0xF6, 0xF2, 0xF0)), null, new Rect(0, 0, sw, sh));
            var t = Fmt("Sapa promo storyboard v2  ·  “Say hi to Sapa”  ·  about 30 s, 9:16", Bold, 46, Br(Ink));
            dc.DrawText(t, new Point(gap, 44));
            var t2 = Fmt("Almost no words on screen: the pictures tell the story. Only a “hi!” bubble at the start and the brand line at the end.", Text, 30, Br(Muted));
            dc.DrawText(t2, new Point(gap, 112));
            for (int i = 0; i < frames.Count; i++)
            {
                int c = i % cols, r = i / cols;
                double x = gap + c * (fw + gap), y = top + r * (fh + labelH + gap);
                var rect = new Rect(x, y, fw, fh);
                Shadow(dc, rect, 22, 0.15);
                dc.PushClip(new RectangleGeometry(rect, 22, 22));
                dc.DrawImage(frames[i], rect);
                dc.Pop();
                var lbl = Fmt((i + 1) + "  " + titles[i], Semi, 30, Br(Ink));
                dc.DrawText(lbl, new Point(x + 6, y + fh + 14));
                var tm = Fmt(times[i], Text, 26, Br(Muted));
                dc.DrawText(tm, new Point(x + fw - tm.Width - 6, y + fh + 18));
                var nt = Fmt(notes[i], Text, 22, Br(Muted));
                nt.MaxTextWidth = fw - 12;
                dc.DrawText(nt, new Point(x + 6, y + fh + 60));
            }
        });
        Save(b, file);
    }

    static void Save(BitmapSource b, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using (var fs = File.Create(file)) enc.Save(fs);
    }
}
