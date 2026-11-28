using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class IslandGlass {
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);

    // Capturing and blurring run on this background thread so the UI thread never waits on them;
    // the UI just picks up Latest whenever Version changes.
    static int cx, cy, cw, ch;
    static double dipW = 440, dipH = 196;
    static byte tr, tg, tb;
    static double tint = 0.6;
    static volatile bool running;
    static volatile BitmapSource latest;
    static int version;
    static Thread worker;
    static readonly object gate = new object();

    public static BitmapSource Latest { get { return latest; } }
    public static int Version { get { return version; } }

    public static void SetArea(int x, int y, int w, int h, double dw, double dh) {
        lock (gate) { cx = x; cy = y; cw = w; ch = h; dipW = dw; dipH = dh; }
    }
    public static void SetTint(byte r, byte g, byte b, double t) {
        lock (gate) { tr = r; tg = g; tb = b; tint = t; }
    }
    public static void Start() {
        running = true;
        if (worker != null) return;
        worker = new Thread(Loop);
        worker.IsBackground = true;
        worker.Priority = ThreadPriority.BelowNormal;
        worker.Start();
    }
    public static void Stop() { running = false; }

    static void Loop() {
        while (true) {
            if (running) {
                int x, y, w, h; double dw, dh; byte r, g, b; double t;
                lock (gate) { x = cx; y = cy; w = cw; h = ch; dw = dipW; dh = dipH; r = tr; g = tg; b = tb; t = tint; }
                try {
                    var bmp = Capture(x, y, w, h, 6, dw, dh, r, g, b, t);
                    if (bmp != null) { latest = bmp; Interlocked.Increment(ref version); }
                } catch { }
            }
            Thread.Sleep(running ? 110 : 400);
        }
    }

    // WDA_EXCLUDEFROMCAPTURE: the window stays on screen but is left out of every screen capture
    public static bool HideFromCapture(IntPtr h, bool hide) { return SetWindowDisplayAffinity(h, hide ? 0x11u : 0u); }

    static void BoxBlur(byte[] px, int w, int h, int r) {
        byte[] tmp = new byte[px.Length];
        for (int pass = 0; pass < 2; pass++) {
            byte[] src = pass == 0 ? px : tmp, dst = pass == 0 ? tmp : px;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    for (int c = 0; c < 3; c++) {
                        int sum = 0, n = 0;
                        for (int k = -r; k <= r; k++) {
                            int xx = pass == 0 ? Math.Min(w - 1, Math.Max(0, x + k)) : x;
                            int yy = pass == 0 ? y : Math.Min(h - 1, Math.Max(0, y + k));
                            sum += src[(yy * w + xx) * 4 + c]; n++;
                        }
                        dst[(y * w + x) * 4 + c] = (byte)(sum / n);
                    }
        }
    }

    // x,y,w,h: physical screen pixels. dipW/dipH: size the bitmap should have in the island's own units.
    public static BitmapSource Capture(int x, int y, int w, int h, int down, double dipW, double dipH,
                                       byte tr, byte tg, byte tb, double tint) {
        if (w < 8 || h < 8) return null;
        int sw = Math.Max(2, w / down), sh = Math.Max(2, h / down);
        byte[] px = new byte[sw * sh * 4];
        using (var full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        using (var small = new Bitmap(sw, sh, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) {
            using (var g = Graphics.FromImage(full)) g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
            using (var g2 = Graphics.FromImage(small)) {
                g2.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g2.DrawImage(full, 0, 0, sw, sh);
            }
            var data = small.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            small.UnlockBits(data);
        }
        BoxBlur(px, sw, sh, 2);
        // darken toward the theme color so text stays readable on bright backgrounds
        double keep = 1 - tint;
        for (int i = 0; i < px.Length; i += 4) {
            px[i]     = (byte)(px[i]     * keep + tb * tint);
            px[i + 1] = (byte)(px[i + 1] * keep + tg * tint);
            px[i + 2] = (byte)(px[i + 2] * keep + tr * tint);
            px[i + 3] = 255;
        }
        var bs = BitmapSource.Create(sw, sh, sw * 96.0 / dipW, sh * 96.0 / dipH, PixelFormats.Bgr32, null, px, sw * 4);
        bs.Freeze();
        return bs;
    }
}
