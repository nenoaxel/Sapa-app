// Downloads pop-up: when a download finishes (Chrome/Edge rename ".crdownload" to the real name,
// Firefox finishes a ".part"), the pill shows it and the file lands on the Shelf. Hovering the
// island in the next few seconds opens straight to the Shelf so it can be dragged out right away.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

partial class Island
{
    FileSystemWatcher dlWatch;
    readonly Dictionary<string, DateTime> dlSeen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> dlPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    DateTime lastDownloadAt = DateTime.MinValue;

    static readonly string[] TempExt = { ".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload", ".!ut", ".aria2" };

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    static string DownloadsFolder()
    {
        try
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0)
            {
                string s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (Directory.Exists(s)) return s;
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    void BuildDownloads()
    {
        string dir = Environment.GetEnvironmentVariable("DI_DOWNLOADSDIR");   // testing only
        if (string.IsNullOrEmpty(dir)) dir = DownloadsFolder();
        if (!Directory.Exists(dir)) return;
        dlWatch = new FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size };
        dlWatch.Created += (s, e) => Seen(e.FullPath);
        dlWatch.Renamed += (s, e) => Seen(e.FullPath);
        dlWatch.EnableRaisingEvents = true;
    }

    void Seen(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        string name = Path.GetFileName(path);
        if (Array.IndexOf(TempExt, ext) >= 0 || name.StartsWith(".") || name.StartsWith("~$") ||
            name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return;
        win.Dispatcher.BeginInvoke(new Action(() => Safe(() => WaitForFinished(path, 0, Announce))));
    }

    // only announce once the file is complete: it exists, its size has stopped changing and nobody holds it open
    void WaitForFinished(string path, int tries, Action<string, long> done)
    {
        if (tries == 0 && !dlPending.Add(path)) return;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        long size0 = -1;
        try { size0 = new FileInfo(path).Length; } catch { }
        t.Tick += delegate
        {
            t.Stop();
            Safe(() =>
            {
                if (!File.Exists(path)) { dlPending.Remove(path); return; }   // was a temporary file after all
                long size1 = new FileInfo(path).Length;
                bool free = false;
                try { using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) free = true; } catch { }
                if ((size1 != size0 || !free) && tries < 50) { WaitForFinished(path, tries + 1, done); return; }   // still being written
                dlPending.Remove(path);
                done(path, size1);
            });
        };
        t.Start();
    }

    void Announce(string path, long size)
    {
        DateTime last;
        if (dlSeen.TryGetValue(path, out last) && (DateTime.Now - last).TotalSeconds < 30) return;
        dlSeen[path] = DateTime.Now;
        if (!settings.Bool("downloads")) return;
        lastDownloadAt = DateTime.Now;
        AddToShelf(new[] { path });
        ShowHud("", accent, Path.GetFileName(path), null, SizeText(size), null, 4000);
    }

    static string SizeText(long b)
    {
        if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0") + " GB";
        if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0.0") + " MB";
        if (b >= 1L << 10) return (b / 1024.0).ToString("0") + " KB";
        return b + " B";
    }
}
