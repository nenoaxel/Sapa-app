// Lyrics auto-sync: record the song from the speakers while it plays, let Whisper (whisper.cpp,
// running locally) find when each word is sung, then line the pasted lyrics up with those words.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

class HeardWord
{
    public double T;
    public string W;
}

static class IslandWhisper
{
    // a whisper folder next to Sapa.exe (bundled / older installs), else the one Sapa downloads on first use
    static string BundledDir { get { return Path.Combine(Program.ExeDir, "whisper"); } }
    static string DownloadDir { get { return Path.Combine(IslandSettings.DataDir, "whisper"); } }
    public static string Dir
    {
        get { return File.Exists(Path.Combine(BundledDir, "whisper-cli.exe")) && File.Exists(Path.Combine(BundledDir, "ggml-base.bin")) ? BundledDir : DownloadDir; }
    }
    public static string Cli { get { return Path.Combine(Dir, "whisper-cli.exe"); } }
    public static string Model { get { return Path.Combine(Dir, "ggml-base.bin"); } }
    public static bool Installed { get { return File.Exists(Cli) && File.Exists(Model); } }

    // ---- one-time download (about 150 MB), pinned to exact files and checked against their SHA-256
    const string ZipUrl = "https://github.com/ggml-org/whisper.cpp/releases/download/b5454/whisper-bin-x64.zip";
    const string ZipSha = "6ba69e3482d7826214f90a6a9c84ca07782aec1e1d0c6a7c30c994fd5d816ccb";
    const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin";
    const string ModelSha = "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe";
    public const string SizeText = "about 150 MB";

    static string Sha256(string file)
    {
        using (var s = File.OpenRead(file))
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
    }

    // runs on a background thread; progress(0..1, text). Throws with a readable message on failure.
    public static void Download(Action<double, string> progress)
    {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        string dir = DownloadDir, tmp = Path.Combine(IslandSettings.DataDir, "whisper-download");
        Directory.CreateDirectory(tmp);
        try
        {
            string zip = Path.Combine(tmp, "whisper.zip"), model = Path.Combine(tmp, "ggml-base.bin");
            Fetch(ZipUrl, zip, p => progress(p * 0.06, "program"));
            if (Sha256(zip) != ZipSha) throw new Exception("The download didn't match its expected checksum, so it wasn't used.");
            Fetch(ModelUrl, model, p => progress(0.06 + p * 0.94, "speech model"));
            if (Sha256(model) != ModelSha) throw new Exception("The download didn't match its expected checksum, so it wasn't used.");

            Directory.CreateDirectory(dir);
            using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    string name = e.Name;
                    bool wanted = name == "whisper-cli.exe" || name == "whisper.dll" || (name.StartsWith("ggml") && name.EndsWith(".dll"));
                    if (wanted) System.IO.Compression.ZipFileExtensions.ExtractToFile(e, Path.Combine(dir, name), true);
                }
            File.Copy(model, Path.Combine(dir, "ggml-base.bin"), true);
            progress(1, "done");
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }

    static void Fetch(string url, string file, Action<double> progress)
    {
        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
        req.UserAgent = AppInfo.UserAgent;
        req.Timeout = 30000; req.ReadWriteTimeout = 60000;
        using (var resp = req.GetResponse())
        using (var src = resp.GetResponseStream())
        using (var dst = File.Create(file))
        {
            long total = resp.ContentLength, got = 0;
            var buf = new byte[81920];
            int n; DateTime last = DateTime.MinValue;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                dst.Write(buf, 0, n); got += n;
                if (total > 0 && (DateTime.Now - last).TotalMilliseconds > 250) { last = DateTime.Now; progress((double)got / total); }
            }
        }
        progress(1);
    }

    public static void WriteWav(string path, short[] samples)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = samples.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (var s in samples) w.Write(s);
        }
    }

    // word-level timestamps; the lyrics go in as a hint so it hears the right words
    public static List<HeardWord> Transcribe(string wav, string hint)
    {
        string outBase = Path.Combine(Path.GetDirectoryName(wav), "autosync-result");
        try { File.Delete(outBase + ".json"); } catch { }
        hint = Regex.Replace(hint ?? "", @"\s+", " ").Replace("\"", "'");
        if (hint.Length > 600) hint = hint.Substring(0, 600);
        int threads = Math.Max(4, Math.Min(8, Environment.ProcessorCount / 2));
        var psi = new ProcessStartInfo(Cli,
            // -dtw: precise per-token timing (needs flash attention off); plain timestamps drift by seconds
            "-m \"" + Model + "\" -f \"" + wav + "\" -l auto -dtw base -nfa -ojf -np -t " + threads +
            " -of \"" + outBase + "\"" + (hint != "" ? " --prompt \"" + hint + "\"" : ""))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Dir,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var p = Process.Start(psi))
        {
            p.PriorityClass = ProcessPriorityClass.BelowNormal;   // keep the laptop responsive
            p.StandardOutput.ReadToEndAsync();
            p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(15 * 60 * 1000)) { try { p.Kill(); } catch { } throw new Exception("Whisper took too long"); }
        }
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }
            .DeserializeObject(File.ReadAllText(outBase + ".json", Encoding.UTF8)) as Dictionary<string, object>;
        var words = new List<HeardWord>();
        var segs = json != null && json.ContainsKey("transcription") ? json["transcription"] as object[] : null;
        if (segs == null) return words;
        // tokens are word pieces; a token starting with a space begins a new word, and the word's time
        // is its first piece's DTW time (centiseconds, lands slightly after the word starts)
        HeardWord cur = null;
        foreach (var o in segs.OfType<Dictionary<string, object>>())
        {
            var toks = o.ContainsKey("tokens") ? o["tokens"] as object[] : null;
            if (toks == null) continue;
            foreach (var t in toks.OfType<Dictionary<string, object>>())
            {
                string text = t.ContainsKey("text") ? (t["text"] as string ?? "") : "";
                if (text.StartsWith("[_") || text.StartsWith("<|")) continue;
                double at = t.ContainsKey("t_dtw") ? Convert.ToDouble(t["t_dtw"]) / 100.0 : -1;
                if (at < 0 && t.ContainsKey("offsets")) at = Convert.ToDouble(((Dictionary<string, object>)t["offsets"])["from"]) / 1000.0;
                string piece = Norm(text);
                if (text.StartsWith(" ") || cur == null)
                {
                    if (cur != null && cur.W != "") words.Add(cur);
                    cur = new HeardWord { T = Math.Max(0, at - 0.15), W = piece };
                }
                else cur.W += piece;
            }
        }
        if (cur != null && cur.W != "") words.Add(cur);
        try { File.Delete(outBase + ".json"); } catch { }
        return words;
    }

    public static string Norm(string w) { return Regex.Replace(w.ToLowerInvariant(), @"[^\p{L}\p{N}]", ""); }

    static double Similar(string a, string b)
    {
        if (a == b) return 1;
        if (a.Length < 2 || b.Length < 2) return 0;
        int[,] d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return 1.0 - (double)d[a.Length, b.Length] / Math.Max(a.Length, b.Length);
    }

    // Line the lyric words up with the heard words in order (best-scoring alignment), then give each
    // line the time of its first matched word; lines with no match are spread between their neighbours.
    // Returns line times and how many lines were matched from the audio.
    public static double[] Align(List<string> lines, List<HeardWord> heard, double songLength, out int matchedLines)
    {
        var lw = new List<string>(); var lineOf = new List<int>(); var posInLine = new List<int>();
        for (int i = 0; i < lines.Count; i++)
        {
            int k = 0;
            foreach (var w in lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string n = Norm(w);
                if (n == "") continue;
                lw.Add(n); lineOf.Add(i); posInLine.Add(k++);
            }
        }
        int A = lw.Count, B = heard.Count;
        var score = new double[A + 1, B + 1];
        for (int i = 1; i <= A; i++)
            for (int j = 1; j <= B; j++)
            {
                double best = Math.Max(score[i - 1, j], score[i, j - 1]);
                double sim = Similar(lw[i - 1], heard[j - 1].W);
                if (sim >= 0.67) best = Math.Max(best, score[i - 1, j - 1] + sim);
                score[i, j] = best;
            }
        // walk back to find which lyric word matched which heard word
        var match = new int[A];
        for (int i = 0; i < A; i++) match[i] = -1;
        for (int i = A, j = B; i > 0 && j > 0;)
        {
            double sim = Similar(lw[i - 1], heard[j - 1].W);
            if (sim >= 0.67 && Math.Abs(score[i, j] - (score[i - 1, j - 1] + sim)) < 1e-9) { match[i - 1] = j - 1; i--; j--; }
            else if (score[i - 1, j] >= score[i, j - 1]) i--;
            else j--;
        }

        var times = new double[lines.Count];
        var known = new bool[lines.Count];
        for (int w = 0; w < A; w++)
        {
            int li = lineOf[w];
            if (known[li] || match[w] < 0) continue;
            // first matched word of the line; earlier unmatched words take ~0.3 s each
            times[li] = Math.Max(0, heard[match[w]].T - 0.3 * posInLine[w]);
            known[li] = true;
        }
        // drop matches that would run backwards (a word heard again in a later chorus)
        double last = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (!known[i]) continue;
            if (times[i] <= last) known[i] = false; else last = times[i];
        }
        matchedLines = known.Count(k => k);
        // fill the gaps: spread unmatched lines evenly between known neighbours
        for (int i = 0; i < lines.Count; i++)
        {
            if (known[i]) continue;
            int a = i - 1, b = i;
            while (b < lines.Count && !known[b]) b++;
            double ta = a >= 0 ? times[a] : 0;
            double tb = b < lines.Count ? times[b] : Math.Max(ta + 3 * (b - a), songLength > 0 ? songLength - 2 : ta + 3 * (b - a));
            for (int k = i; k < b; k++) times[k] = ta + (tb - ta) * (k - a) / (b - a);
            i = b - 1;
        }
        return times;
    }
}

partial class Island
{
    DispatcherTimer autoTimer;
    bool autoRunning;

    void BeginAutoSync()
    {
        var lines = PastedLines();
        if (lines.Count == 0) { syText.Focus(); return; }
        if (!IslandWhisper.Installed) { OfferWhisperDownload(); return; }
        syLines = lines;
        syTimes = new List<double>();
        autoRunning = true;
        syPaste.Visibility = Visibility.Collapsed;
        syTap.Visibility = Visibility.Visible;
        syBack.IsEnabled = false; sySave.IsEnabled = false;
        syPrev.Text = ""; syNext.Text = ""; syNext2.Text = "";
        syHelp.Foreground = new SolidColorBrush(Color.FromArgb(0xAA, 255, 255, 255));
        syHelp.Text = "Listening to the song. Keep other sounds quiet; closing this window cancels.";
        syCount.Text = "";

        string testWav = TestHooks.Env("DI_PREVIEW_AUTOSYNC_WAV");
        if (!string.IsNullOrEmpty(testWav)) { RunWhisper(null, testWav, 0); return; }

        IslandMedia.SeekTo(0);
        IslandMedia.Play();
        RequestMediaSoon();
        IslandSpectrum.StartRecording();
        string songAtStart = sySongKey;
        double length = tlEnd.TotalSeconds;
        autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        autoTimer.Tick += delegate
        {
            Safe(() =>
            {
                double heard = IslandSpectrum.RecordedSeconds;
                double pos = SongPosition() - 0.25;
                syCur.Text = "Listening…  " + Clock(heard) + (length > 0 ? " / " + Clock(length) : "");
                bool ended = (length > 0 && pos >= length - 1.2) || (lyricKey != songAtStart && heard > 5);
                if (ended || heard > 20 * 60) FinishRecording(lyricKey == songAtStart ? pos - heard : 0, length);
            });
        };
        autoTimer.Start();
        syncWin.Closed += delegate { if (autoTimer != null) autoTimer.Stop(); if (autoRunning) IslandSpectrum.StopRecording(); autoRunning = false; };
    }

    // Auto-sync needs the lyrics engine: ask once, download it with progress, then carry on
    bool whisperBusy;

    void OfferWhisperDownload()
    {
        if (whisperBusy) return;
        var answer = MessageBox.Show(syncWin,
            "Auto-sync needs a one-time download of the lyrics engine (" + IslandWhisper.SizeText + "):\n\n" +
            "  • whisper.cpp, from its official GitHub release\n" +
            "  • the Whisper speech model, from its official Hugging Face page\n\n" +
            "Both are checked against their published fingerprints before use, and run only on your PC.\n\nDownload now?",
            AppInfo.Name + " – lyrics engine", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        whisperBusy = true;
        syAuto.IsEnabled = false; syBegin.IsEnabled = false;
        var oldHelp = syHelp.Text;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try
            {
                IslandWhisper.Download((p, what) => win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (syncWin != null) syAuto.Content = "Downloading… " + (int)(p * 100) + "%";
                })));
            }
            catch (Exception ex) { error = ex.Message; Program.Log("whisper download: " + ex); }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                whisperBusy = false;
                if (syncWin == null) return;
                syAuto.Content = "Auto-sync";
                syBegin.IsEnabled = true;
                syAuto.IsEnabled = true;
                if (error != null)
                {
                    MessageBox.Show(syncWin, "The lyrics engine couldn't be downloaded:\n\n" + error + "\n\nCheck your internet connection and try again.",
                        AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                Program.Event("lyrics engine downloaded");
                Safe(BeginAutoSync);   // carry straight on with what was asked
            }));
        });
    }

    static string Clock(double s) { return ((int)s / 60) + ":" + ((int)s % 60).ToString("00"); }

    void FinishRecording(double startOffset, double length)
    {
        autoTimer.Stop();
        var samples = IslandSpectrum.StopRecording();
        // where in the song the recording started (song position at the end minus what was recorded)
        if (startOffset < 0 || startOffset > 30) startOffset = 0;
        string wav = Path.Combine(IslandSettings.DataDir, "autosync.wav");
        IslandWhisper.WriteWav(wav, samples);
        RunWhisper(wav, wav, startOffset);
    }

    void RunWhisper(string tempWav, string wav, double startOffset)
    {
        syCur.Text = "Finding the words…";
        syHelp.Text = "This takes about a minute. You can keep using your laptop.";
        var lines = syLines;
        double length = tlEnd.TotalSeconds;
        string hint = string.Join(" ", lines.Take(40));
        ThreadPool.QueueUserWorkItem(delegate
        {
            double[] times = null; int matched = 0; string error = null;
            try
            {
                var heard = IslandWhisper.Transcribe(wav, hint);
                foreach (var h in heard) h.T += startOffset;
                times = IslandWhisper.Align(lines, heard, length, out matched);
            }
            catch (Exception ex) { error = ex.Message; }
            if (tempWav != null) { try { File.Delete(tempWav); } catch { } }
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                autoRunning = false;
                if (syncWin == null) return;
                syBack.IsEnabled = true;
                if (times == null || matched == 0)
                {
                    syCur.Text = "Couldn't hear the lyrics in this recording.";
                    syHelp.Text = error ?? "Try again with other sounds off, or use Tap along instead.";
                    syHelp.Foreground = Brushes.OrangeRed;
                    return;
                }
                syTimes = times.ToList();
                lastAutoMatched = matched;
                Safe(SaveSynced);
            }));
        });
    }

    int lastAutoMatched = -1;
}
