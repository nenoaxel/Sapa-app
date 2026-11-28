// Screenshot pop-up: Snipping Tool (Win+Shift+S, Print Screen) saves every capture to
// Pictures\Screenshots. When one appears, the pill shows a small preview and the file goes on the
// Shelf; hovering the island in the next few seconds opens the Shelf so it can be dragged out.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Island
{
    FileSystemWatcher shotWatch;
    Border HudThumb;

    static string ScreenshotsFolder()
    {
        try
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F"), 0, IntPtr.Zero, out p) == 0)
            {
                string s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (Directory.Exists(s)) return s;
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
    }

    void BuildScreenshots()
    {
        HudThumb = F<Border>("HudThumb");
        string dir = Environment.GetEnvironmentVariable("DI_SHOTSDIR");   // testing only
        if (string.IsNullOrEmpty(dir)) dir = ScreenshotsFolder();
        try { Directory.CreateDirectory(dir); } catch { }
        if (!Directory.Exists(dir)) return;
        shotWatch = new FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName };
        FileSystemEventHandler h = (s, e) =>
        {
            string ext = Path.GetExtension(e.FullPath).ToLowerInvariant();
            if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") return;
            string path = e.FullPath;
            win.Dispatcher.BeginInvoke(new Action(() => Safe(() => WaitForFinished(path, 0, AnnounceShot))));
        };
        shotWatch.Created += h;
        shotWatch.Renamed += (s, e) => h(s, e);
        shotWatch.EnableRaisingEvents = true;
    }

    void AnnounceShot(string path, long size)
    {
        DateTime last;
        if (dlSeen.TryGetValue(path, out last) && (DateTime.Now - last).TotalSeconds < 30) return;
        dlSeen[path] = DateTime.Now;
        if (!settings.Bool("screenshots")) return;
        BitmapImage bmp = null;
        try
        {
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;   // read now, don't keep the file open
            bmp.DecodePixelHeight = 72;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
        }
        catch { bmp = null; }
        lastDownloadAt = DateTime.Now;   // hover opens the Shelf
        AddToShelf(new[] { path });
        string dims = bmp != null ? "" : SizeText(size);
        try
        {
            var dec = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            dims = dec.Frames[0].PixelWidth + " × " + dec.Frames[0].PixelHeight;
        }
        catch { }
        ShowHud("", accent, "Screenshot", null, dims, null, 4000);
        if (bmp != null)
        {
            HudThumb.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            HudThumb.Visibility = Visibility.Visible;
            HudIcon.Visibility = Visibility.Collapsed;
        }
    }
}
