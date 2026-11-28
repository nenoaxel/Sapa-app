// Live lyrics for whatever is playing (Spotify or any app in Windows' media controls).
// Time-synced lyrics come from LRCLIB (lrclib.net, a free community lyrics database, no account
// needed); the current line follows the song's playback position. Found lyrics are cached on disk.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

class LyricLine
{
    public double T;      // seconds
    public string Text;
}

class LyricsResult
{
    public List<LyricLine> Lines;   // synced lines, or null
    public bool Instrumental;
    public bool PlainOnly;           // lyrics exist but without timing
    public bool Offline;             // not looked up: online lyrics are off
}

static class IslandLyrics
{
    static readonly string CacheDir = Path.Combine(IslandSettings.DataDir, "lyrics");

    // your own .lrc files win over the database; DI_LYRICSDIR (testing only) points elsewhere
    public static readonly string UserDir =
        !string.IsNullOrEmpty(TestHooks.Env("DI_LYRICSDIR")) ? TestHooks.Env("DI_LYRICSDIR") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Lyrics");

    static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]", ""); }

    // "Artist - Title.lrc", "Title - Artist.lrc" or just "Title.lrc" (any capitalization / punctuation)
    static string FindUserFile(string title, string artist)
    {
        if (!Directory.Exists(UserDir)) return null;
        string t = Norm(title), a = Norm(artist), a1 = Norm(artist.Split(new[] { ",", "&" }, StringSplitOptions.None)[0]);
        var wanted = new[] { a + t, t + a, a1 + t, t + a1, t };
        string best = null; int bestRank = int.MaxValue;
        foreach (var f in Directory.GetFiles(UserDir, "*.lrc", SearchOption.AllDirectories))
        {
            int rank = Array.IndexOf(wanted, Norm(Path.GetFileNameWithoutExtension(f)));
            if (rank >= 0 && rank < bestRank) { best = f; bestRank = rank; }
        }
        return best;
    }

    public static LyricsResult Fetch(string title, string artist, double durSec, bool online)
    {
        try
        {
            string mine = FindUserFile(title, artist);
            if (mine != null)
            {
                var lines = Parse(File.ReadAllText(mine, Encoding.UTF8));
                return lines.Count > 0 ? new LyricsResult { Lines = lines } : new LyricsResult { PlainOnly = true };
            }
        }
        catch { }

        string cacheFile = Path.Combine(CacheDir, Hash(title + "|" + artist) + ".lrc");
        try
        {
            if (File.Exists(cacheFile))
            {
                string cached = File.ReadAllText(cacheFile, Encoding.UTF8);
                if (cached == "[instrumental]") return new LyricsResult { Instrumental = true };
                return new LyricsResult { Lines = Parse(cached) };
            }
        }
        catch { }

        if (!online) return new LyricsResult { Offline = true };   // online lookups switched off in Settings
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var js = new JavaScriptSerializer();
        Dictionary<string, object> hit = null;
        using (var wc = new WebClient())
        {
            wc.Encoding = Encoding.UTF8;
            wc.Headers["User-Agent"] = AppInfo.UserAgent;
            // 1) exact match on title + artist (+ duration when known)
            string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                         "&artist_name=" + Uri.EscapeDataString(artist) +
                         (durSec > 0 ? "&duration=" + Math.Round(durSec).ToString(CultureInfo.InvariantCulture) : "");
            try { hit = js.DeserializeObject(wc.DownloadString(url)) as Dictionary<string, object>; }
            catch (WebException) { hit = null; }   // 404 = not found

            // 2) search with a cleaned-up title ("Song - Remastered 2011", "Song (feat. X)")
            if (hit == null || (Str(hit, "syncedLyrics") == "" && !IsTrue(hit, "instrumental")))
            {
                string clean = Regex.Replace(title, @"\s*[\(\[](feat|ft|with)\.?[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
                clean = Regex.Replace(clean, @"\s+-\s+.*$", "").Trim();
                string firstArtist = artist.Split(new[] { ",", "&", " feat", " x " }, StringSplitOptions.None)[0].Trim();
                var arr = js.DeserializeObject(wc.DownloadString("https://lrclib.net/api/search?track_name=" +
                          Uri.EscapeDataString(clean) + "&artist_name=" + Uri.EscapeDataString(firstArtist))) as object[];
                if (arr != null)
                {
                    var cands = arr.OfType<Dictionary<string, object>>().Where(d => Str(d, "syncedLyrics") != "").ToList();
                    // prefer the version whose length matches the song
                    var best = durSec > 0 ? cands.OrderBy(d => Math.Abs(Num(d, "duration") - durSec)).FirstOrDefault() : cands.FirstOrDefault();
                    if (best != null && (durSec <= 0 || Math.Abs(Num(best, "duration") - durSec) <= 8)) hit = best;
                    else if (hit == null) hit = arr.OfType<Dictionary<string, object>>().FirstOrDefault();
                }
            }
        }

        if (hit == null) return new LyricsResult();
        if (IsTrue(hit, "instrumental"))
        {
            Save(cacheFile, "[instrumental]");
            return new LyricsResult { Instrumental = true };
        }
        string synced = Str(hit, "syncedLyrics");
        if (synced != "")
        {
            Save(cacheFile, synced);
            return new LyricsResult { Lines = Parse(synced) };
        }
        return new LyricsResult { PlainOnly = Str(hit, "plainLyrics") != "" };
    }

    // "[01:23.45] line" (a line can carry several time stamps)
    static readonly Regex Stamp = new Regex(@"\[(\d+):(\d+(?:[.:]\d+)?)\]");

    public static List<LyricLine> Parse(string lrc)
    {
        var list = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var ms = Stamp.Matches(raw);
            if (ms.Count == 0) continue;
            string text = raw.Substring(ms[ms.Count - 1].Index + ms[ms.Count - 1].Length).Trim();
            foreach (Match m in ms)
            {
                double sec = int.Parse(m.Groups[1].Value) * 60 +
                             double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);
                list.Add(new LyricLine { T = sec, Text = text });
            }
        }
        return list.OrderBy(l => l.T).ToList();
    }

    static void Save(string file, string text)
    {
        try
        {
            Directory.CreateDirectory(CacheDir);
            File.WriteAllText(file, text, new UTF8Encoding(false));
            // keep the cache small: newest 300 songs
            var old = new DirectoryInfo(CacheDir).GetFiles("*.lrc").OrderByDescending(f => f.LastWriteTimeUtc).Skip(300);
            foreach (var f in old) f.Delete();
        }
        catch { }
    }

    static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : ""; }
    static bool IsTrue(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
    static double Num(Dictionary<string, object> d, string k) { object v; try { return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v) : 0; } catch { return 0; } }

    static string Hash(string s)
    {
        using (var sha = SHA1.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s.ToLowerInvariant()))).Replace("-", "").Substring(0, 20);
    }
}

partial class Island
{
    const int LyricsPage = 1;
    TextBlock CLyric, LyHead, LyPrev, LyCur, LyNext;
    List<LyricLine> lyrics;
    string lyricKey, lyricStatus = "Play a song to see its lyrics";
    int lyricIdx = -2;
    DateTimeOffset tlLocalAt;
    readonly DispatcherTimer lyricTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };

    void BuildLyrics()
    {
        CLyric = F<TextBlock>("CLyric"); LyHead = F<TextBlock>("LyHead");
        LyPrev = F<TextBlock>("LyPrev"); LyCur = F<TextBlock>("LyCur"); LyNext = F<TextBlock>("LyNext");
        foreach (var t in new[] { LyHead, LyPrev, LyNext }) t.Foreground = subBrush;
        lyricTimer.Tick += delegate { Safe(LyricTick); };
        RenderLyricPage();

        // drop a .lrc into the Lyrics folder and the song playing now picks it up right away
        try
        {
            Directory.CreateDirectory(IslandLyrics.UserDir);
            lyricWatch = new FileSystemWatcher(IslandLyrics.UserDir, "*.lrc") { IncludeSubdirectories = true };
            FileSystemEventHandler changed = delegate { win.Dispatcher.BeginInvoke(new Action(() => Safe(ReloadLyrics))); };
            lyricWatch.Created += changed;
            lyricWatch.Changed += changed;
            lyricWatch.Renamed += delegate { win.Dispatcher.BeginInvoke(new Action(() => Safe(ReloadLyrics))); };
            lyricWatch.EnableRaisingEvents = true;
        }
        catch { }
    }

    FileSystemWatcher lyricWatch;
    MediaSnapshot lyricSnap;
    DispatcherTimer reloadDelay;

    // files are often written in a few bursts: wait for it to settle, then look again
    void ReloadLyrics()
    {
        if (reloadDelay == null)
        {
            reloadDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            reloadDelay.Tick += delegate
            {
                reloadDelay.Stop();
                if (lyricSnap == null) return;
                lyricKey = "(reload)";
                Safe(() => OnMediaForLyrics(lyricSnap));
            };
        }
        reloadDelay.Stop();
        reloadDelay.Start();
    }

    void OpenLyricsFolder()
    {
        Directory.CreateDirectory(IslandLyrics.UserDir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(IslandLyrics.UserDir) { UseShellExecute = true });
    }

    bool LyricMode
    {
        get { return settings.Bool("lyrics") && playing && !tm.Active && lyrics != null && lyrics.Count > 0; }
    }

    // called for every media snapshot
    void OnMediaForLyrics(MediaSnapshot s)
    {
        tlLocalAt = DateTimeOffset.Now;
        lyricSnap = s;
        string key = s.HasSession && s.Title != "" ? s.Title + "|" + s.Artist : null;
        if (key != null && mediaIsVideo) key = "video|" + key;
        if (key == lyricKey) return;
        lyricKey = key;
        lyrics = null;
        lyricIdx = -2;
        if (key != null && mediaIsVideo)
        {
            // videos don't get a lyrics lookup
            LyHead.Text = "▶  " + s.Title;
            lyricStatus = "This is a video, so there are no lyrics to show";
            RenderLyricPage();
            UpdateLyricMode();
            return;
        }
        if (key == null) { lyricStatus = "Play a song to see its lyrics"; LyHead.Text = ""; RenderLyricPage(); UpdateLyricMode(); return; }

        LyHead.Text = "♪  " + s.Title + (s.Artist != "" ? "  ·  " + s.Artist : "");
        lyricStatus = "Finding lyrics…";
        RenderLyricPage();
        UpdateLyricMode();
        string title = s.Title, artist = s.Artist;
        double dur = s.End.TotalSeconds;
        bool online = Welcomed && settings.Bool("lyricsOnline");
        ThreadPool.QueueUserWorkItem(delegate
        {
            LyricsResult r = null;
            try { r = IslandLyrics.Fetch(title, artist, dur, online); } catch { }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (lyricKey != key) return;   // the song changed meanwhile
                if (r == null) lyricStatus = "Couldn't load lyrics (offline?)";
                else if (r.Instrumental) lyricStatus = "♪  Instrumental";
                else if (r.Lines != null && r.Lines.Count > 0) { lyrics = r.Lines; lyricStatus = null; }
                else if (r.PlainOnly) lyricStatus = "Lyrics for this song aren't time-synced";
                else if (r.Offline) lyricStatus = "Online lyrics are off. Turn them on in Settings, or add a .lrc file";
                else lyricStatus = "No lyrics found. Add a .lrc file to Documents\\Lyrics";
                lyricIdx = -2;
                Safe(RenderLyricPage);
                Safe(UpdateLyricMode);
            }));
        });
    }

    // where the song is right now, from the last timeline report
    double SongPosition()
    {
        var at = tlAt.Year > 2000 ? tlAt : tlLocalAt;
        double pos = tlPos.TotalSeconds;
        if (playing) pos += (DateTimeOffset.Now - at).TotalSeconds;
        if (tlEnd.TotalSeconds > 0) pos = Math.Min(pos, tlEnd.TotalSeconds);
        return pos + 0.25;   // show a line a hair early, like Spotify does
    }

    void LyricTick()
    {
        if (lyrics == null || lyrics.Count == 0) return;
        double pos = SongPosition();
        int i = -1;
        for (int k = 0; k < lyrics.Count; k++) { if (lyrics[k].T <= pos) i = k; else break; }
        if (i == lyricIdx) return;
        lyricIdx = i;
        RenderLyricPage();
        string line = i >= 0 ? lyrics[i].Text : "";
        CLyric.Text = line == "" ? "♪" : line;
        CLyric.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, new Duration(TimeSpan.FromMilliseconds(260))));
    }

    void RenderLyricPage()
    {
        if (lyrics == null || lyrics.Count == 0)
        {
            LyPrev.Text = ""; LyNext.Text = "";
            LyCur.Text = lyricStatus ?? "";
            LyCur.FontSize = 14;
            return;
        }
        int i = lyricIdx;
        LyCur.FontSize = 18;
        Func<int, string> at = k => k >= 0 && k < lyrics.Count ? (lyrics[k].Text == "" ? "♪" : lyrics[k].Text) : "";
        LyPrev.Text = i >= 0 ? at(i - 1) : "";
        LyCur.Text = i >= 0 ? at(i) : "♪";
        LyNext.Text = at(i + 1);
        LyCur.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.3, 1, new Duration(TimeSpan.FromMilliseconds(260))));
    }

    // the pill switches between the clock and the current lyric line
    void UpdateLyricMode()
    {
        bool on = LyricMode;
        CLyric.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        CTime.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        bool tick = playing && lyrics != null && lyrics.Count > 0;
        if (tick) { if (!lyricTimer.IsEnabled) { lyricIdx = -2; lyricTimer.Start(); } }
        else lyricTimer.Stop();
        if (!isExpanded && !hudOn) SetIslandSize(CompactWidth(), 36);
    }
}
