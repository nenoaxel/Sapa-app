// Now-playing info from Windows' media controls (Spotify, browsers, ...). Read() runs on a
// background thread; WinRT calls are waited on directly (await needs metadata this machine lacks).
using System;
using System.Diagnostics;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

class MediaSnapshot
{
    public bool HasSession;
    public bool Playing;
    public string Title = "";
    public string Artist = "";
    public string App = "";
    public string Key;
    public TimeSpan Pos, End;
    public DateTimeOffset At;
    public byte[] Thumb;
    public bool TrackChanged;
    public string Album = "";
    public string Kind = "";   // what the app says it is playing: "Music", "Video" or "" (unknown)
}

static class IslandMedia
{
    static GlobalSystemMediaTransportControlsSessionManager mgr;
    static GlobalSystemMediaTransportControlsSession session;
    static string lastKey;
    static byte[] lastThumb;

    static T Wait<T>(IAsyncOperation<T> op, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (op.Status == AsyncStatus.Started)
        {
            if (sw.ElapsedMilliseconds > ms) return default(T);
            Thread.Sleep(5);
        }
        return op.Status == AsyncStatus.Completed ? op.GetResults() : default(T);
    }

    public static MediaSnapshot Read()
    {
        var snap = new MediaSnapshot();
        try
        {
            if (mgr == null) mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 3000);
            if (mgr == null) return snap;
            var s = mgr.GetCurrentSession();
            session = s;
            if (s == null)
            {
                if (lastKey != null) { lastKey = null; lastThumb = null; snap.TrackChanged = true; }
                return snap;
            }
            snap.HasSession = true;
            snap.App = s.SourceAppUserModelId ?? "";
            try
            {
                var info = s.GetPlaybackInfo();
                snap.Playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var kind = info.PlaybackType;
                if (kind.HasValue && kind.Value == Windows.Media.MediaPlaybackType.Video) snap.Kind = "Video";
                else if (kind.HasValue && kind.Value == Windows.Media.MediaPlaybackType.Music) snap.Kind = "Music";
            }
            catch { }
            try
            {
                var tl = s.GetTimelineProperties();
                snap.Pos = tl.Position; snap.End = tl.EndTime; snap.At = tl.LastUpdatedTime;
            }
            catch { }
            var p = Wait(s.TryGetMediaPropertiesAsync(), 2000);
            if (p != null)
            {
                snap.Title = p.Title ?? "";
                snap.Artist = p.Artist ?? "";
                snap.Album = p.AlbumTitle ?? "";
                snap.Key = snap.Title + "|" + snap.Artist;
                if (snap.Key != lastKey)
                {
                    lastKey = snap.Key;
                    lastThumb = null;
                    snap.TrackChanged = true;
                    if (p.Thumbnail != null)
                    {
                        try
                        {
                            var st = Wait(p.Thumbnail.OpenReadAsync(), 3000);
                            if (st != null)
                            {
                                var reader = new DataReader(st.GetInputStreamAt(0));
                                uint n = Wait(reader.LoadAsync((uint)st.Size), 3000);
                                var buf = new byte[n];
                                reader.ReadBytes(buf);
                                lastThumb = buf;
                            }
                        }
                        catch { }
                    }
                }
                snap.Thumb = lastThumb;
            }
        }
        catch { mgr = null; }
        return snap;
    }

    public static bool HasSession { get { return session != null; } }
    public static void TogglePlayPause() { var s = session; if (s != null) try { s.TryTogglePlayPauseAsync(); } catch { } }
    public static void Next() { var s = session; if (s != null) try { s.TrySkipNextAsync(); } catch { } }
    public static void SeekTo(double seconds)
    {
        var s = session;
        if (s != null) try { s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks); } catch { }
    }
    public static void Play() { var s = session; if (s != null) try { s.TryPlayAsync(); } catch { } }
    public static void Previous() { var s = session; if (s != null) try { s.TrySkipPreviousAsync(); } catch { } }
}
