// Preview mode for testing (only when the DI_PREVIEW=1 environment variable is set):
// opens the island, walks through every page, shows the pop-ups, and writes a status report.
//   DI_FORCEPLAY=1          pretend music is playing
//   DI_PREVIEW_SHELF=a;b    put these files on the shelf first
//   DI_PREVIEW_SETTINGS=1   only open the Settings window
//   DI_PREVIEW_SAVE=1       open Settings, change a few fields and press Save
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Island
{
    void StartPreview()
    {
        int step = 0;
        bool saveTest = Environment.GetEnvironmentVariable("DI_PREVIEW_SAVE") == "1";
        string shelfFiles = Environment.GetEnvironmentVariable("DI_PREVIEW_SHELF");
        if (!string.IsNullOrEmpty(shelfFiles)) AddToShelf(shelfFiles.Split(';'));
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += delegate
        {
            step++;
            try { File.WriteAllText(Path.Combine(Program.ExeDir, "preview-step.txt"), step.ToString()); } catch { }
            Safe(() =>
            {
                if (saveTest) { SaveTestStep(step, t); return; }
                string dlDir = Environment.GetEnvironmentVariable("DI_DOWNLOADSDIR");
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_EXTRA") == "1")
                {
                    // screenshot pop-up -> shelf -> today page (home time, rate) -> weather (air) -> air warning
                    if (step == 4 || step == 6 || step == 8 || step == 10 || step == 13) RenderSelf(step);
                    if (step == 1) { fsTimer.Stop(); SetHidden(false); }
                    else if (step == 2)
                    {
                        var dv = new DrawingVisual();
                        using (var dc = dv.RenderOpen())
                        {
                            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x20, 0x90, 0xD0), Color.FromRgb(0xF0, 0xA0, 0x40), 30), null, new Rect(0, 0, 1280, 720));
                            dc.DrawRectangle(Brushes.White, null, new Rect(80, 80, 500, 300));
                        }
                        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(dv);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                        using (var fs = File.Create(Path.Combine(Environment.GetEnvironmentVariable("DI_SHOTSDIR"), "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png"))) enc.Save(fs);
                    }
                    else if (step == 5) Expand();
                    else if (step == 7) ShowPage(4);
                    else if (step == 9) ShowPage(3);
                    else if (step == 11) Collapse();
                    else if (step == 12) WarnAir(135, "Unhealthy (sensitive)");
                    else if (step == 14)
                    {
                        t.Stop();
                        File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                            "home: " + PdHomeLabel.Text + " / " + PdHomeTime.Text + "\nrate: " + PdRate.Text +
                            "\nweather: " + (wx == null ? "none" : wx.City + " AQI " + wx.Aqi + " PM2.5 " + wx.Pm25) +
                            "\nshelf top: " + (shelf.Count > 0 ? Path.GetFileName(shelf[shelf.Count - 1]) : "-") + "\n");
                    }
                    return;
                }
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_MEDIA") == "1")
                {
                    // song -> video -> a finished download
                    Func<int, int, byte[]> art = (w, h) =>
                    {
                        var dv = new DrawingVisual();
                        using (var dc = dv.RenderOpen())
                            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xE0, 0x40, 0x60), Color.FromRgb(0x30, 0x60, 0xE0), 45), null, new Rect(0, 0, w, h));
                        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(dv);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                        using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
                    };
                    // draw the island itself to a picture (works even while the display is off)
                    if (step == 3 || step == 5 || step == 7 || step == 10 || step == 12) RenderSelf(step);
                    if (step == 1)
                    {
                        fsTimer.Stop(); SetHidden(false);   // stay visible for the pictures
                        mediaBusy = true;
                        ApplyMedia(new MediaSnapshot { HasSession = true, Playing = true, Title = "Test Song", Artist = "Test Artist", Album = "Test Album",
                            App = "Spotify.exe", TrackChanged = true, Thumb = art(120, 120),
                            End = TimeSpan.FromSeconds(200), Pos = TimeSpan.FromSeconds(83), At = DateTimeOffset.Now });
                    }
                    else if (step == 2) Expand();
                    else if (step == 4)
                        ApplyMedia(new MediaSnapshot { HasSession = true, Playing = true, Title = "How to cook perfect rice", Artist = "Test Kitchen Channel",
                            App = "Chrome", TrackChanged = true, Thumb = art(480, 270),
                            End = TimeSpan.FromSeconds(754), Pos = TimeSpan.FromSeconds(312), At = DateTimeOffset.Now });
                    else if (step == 6) ShowPage(LyricsPage);
                    else if (step == 7) { ShowPage(0); Collapse(); }
                    else if (step == 8) File.WriteAllBytes(Path.Combine(dlDir, "Course syllabus.pdf.crdownload"), new byte[250000]);
                    else if (step == 9) File.Move(Path.Combine(dlDir, "Course syllabus.pdf.crdownload"), Path.Combine(dlDir, "Course syllabus.pdf"));
                    else if (step == 11) Expand();
                    else if (step == 13)
                    {
                        t.Stop();
                        File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                            "isVideo: " + mediaIsVideo + "  artist line: '" + TArtist.Text + "'\nlyrics page: '" + LyCur.Text + "'\nseek: " + SeekPos.Text + " / " + SeekEnd.Text +
                            "\npage after hover: " + page + " (shelf = " + ShelfPage + ")  shelf top: " + (shelf.Count > 0 ? shelf[shelf.Count - 1] : "-") + "\n");
                    }
                    return;
                }
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_LYRICS") == "1")
                {
                    // pill with lyrics, then the lyrics page, then the pill again
                    string fake = Environment.GetEnvironmentVariable("DI_PREVIEW_SONG");   // "Title|Artist|lengthSec|atSec"
                    if (step == 1 && !string.IsNullOrEmpty(fake))
                    {
                        var p = fake.Split('|');
                        mediaBusy = true;   // keep the real player from replacing the test song
                        ApplyMedia(new MediaSnapshot
                        {
                            HasSession = true, Playing = true, Title = p[0], Artist = p[1], TrackChanged = true,
                            End = TimeSpan.FromSeconds(double.Parse(p[2])), Pos = TimeSpan.FromSeconds(double.Parse(p[3])), At = DateTimeOffset.Now
                        });
                    }
                    string recSecs = Environment.GetEnvironmentVariable("DI_PREVIEW_RECORD");   // recorder check
                    if (!string.IsNullOrEmpty(recSecs))
                    {
                        if (step == 1)
                        {
                            IslandSpectrum.StartRecording();
                            File.WriteAllText(Path.Combine(Program.ExeDir, "rec-started.txt"), DateTime.Now.ToString("o"));
                        }
                        else if (step * 2 >= int.Parse(recSecs) + 2)
                        {
                            t.Stop();
                            var samples = IslandSpectrum.StopRecording();
                            IslandWhisper.WriteWav(Path.Combine(Program.ExeDir, "rec-test.wav"), samples);
                            File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"), "recorded seconds: " + samples.Length / 16000.0 + "\n");
                        }
                        return;
                    }
                    string autoText = Environment.GetEnvironmentVariable("DI_PREVIEW_AUTOSYNC_TEXT");
                    if (!string.IsNullOrEmpty(autoText))
                    {
                        if (step == 2) { OpenSyncLyrics(); syText.Text = autoText.Replace("|", "\n"); }
                        else if (step == 3) BeginAutoSync();
                        else if (step > 4 && (!autoRunning || step > 150))
                        {
                            t.Stop();
                            string f = Path.Combine(IslandLyrics.UserDir, "Weird Genius - Ajeng.lrc");
                            File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                                "seconds: " + step * 2 + "  matched: " + lastAutoMatched + "\nwindow says: " + (syCur != null ? syCur.Text + " / " + syHelp.Text : "") +
                                "\n" + (File.Exists(f) ? File.ReadAllText(f) : "(no file)") + "\n");
                        }
                        return;
                    }
                    if (Environment.GetEnvironmentVariable("DI_PREVIEW_SYNC") == "1")
                    {
                        // placeholder test lines, one "(echo)" line to check joining
                        if (step == 2) { OpenSyncLyrics(); syText.Text = "Test line one\n(echo one)\n\nTest line two\nTest line three\nTest line four"; }
                        else if (step == 3) BeginTapping();
                        else if (step >= 4 && step <= 6) TapLine();
                        else if (step == 7) UndoTap();
                        else if (step == 8) { TapLine(); TapLine(); }
                        else if (step == 11)
                        {
                            t.Stop();
                            string f = Path.Combine(IslandLyrics.UserDir, "Weird Genius - Ajeng.lrc");
                            File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                                "file exists: " + File.Exists(f) + "\n" + (File.Exists(f) ? File.ReadAllText(f) : "") +
                                "\nnotch lines: " + (lyrics == null ? "none" : lyrics.Count.ToString()) + "  pill: '" + CLyric.Text + "'\n");
                        }
                        return;
                    }
                    if (step == 4) Expand();
                    else if (step == 5) ShowPage(LyricsPage);
                    else if (step == 8) { ShowPage(0); Collapse(); }
                    else if (step == 11)
                    {
                        t.Stop();
                        File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                            "song: " + lyricKey + "\nplaying: " + playing + "  position: " + SongPosition().ToString("0.0") +
                            "\nlines: " + (lyrics == null ? "none" : lyrics.Count.ToString()) + "  status: " + lyricStatus +
                            "\npill: '" + CLyric.Text + "' visible=" + CLyric.IsVisible + "\npage: '" + LyCur.Text + "'\n");
                    }
                    return;
                }
                if (step == 1 && Environment.GetEnvironmentVariable("DI_FORCEPLAY") == "1") { playing = true; ApplyPlayState(); }
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_WHISPER") == "1")
                {
                    // the real one-time lyrics engine download, into the test data folder
                    if (step == 1)
                    {
                        t.Stop();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        System.Threading.ThreadPool.QueueUserWorkItem(delegate
                        {
                            string result;
                            double lastP = 0;
                            try { IslandWhisper.Download((p, what) => lastP = p); result = "ok"; }
                            catch (Exception ex) { result = "FAILED: " + ex.Message; }
                            File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                                "download: " + result + " in " + sw.Elapsed.TotalSeconds.ToString("0") + " s, last progress " + lastP.ToString("0.00") +
                                "\ninstalled: " + IslandWhisper.Installed + "\nfolder: " + IslandWhisper.Dir + "\nfiles: " +
                                string.Join(", ", Array.ConvertAll(Directory.GetFiles(IslandWhisper.Dir), f => Path.GetFileName(f))) + "\n");
                        });
                    }
                    return;
                }
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_DIALOGS") == "1")
                {
                    // pictures of the welcome, About and Settings windows, then what the welcome changed
                    if (step == 1) { fsTimer.Stop(); SetHidden(false); OpenWelcome(); }
                    else if (step == 2) { RenderWindow(welcomeWin, "welcome"); }
                    else if (step == 3) { Program.Event("test: pressing Get started"); ((Button)welcomeWin.FindName("WStart")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
                    else if (step == 4) { RenderSelf(4); leaveTimer.Stop(); }
                    else if (step == 5) { OpenAbout(false); }
                    else if (step == 6) { ((ScrollViewer)aboutWin.FindName("AScroll")).ScrollToEnd(); }
                    else if (step == 7) { RenderWindow(aboutWin, "about"); }
                    else if (step == 8)
                    {
                        t.Stop();
                        File.WriteAllText(Path.Combine(Program.ExeDir, "preview-diagnostics.txt"), BuildDiagnostics());
                        File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"),
                            "welcomed: " + settings.Bool("welcomed") + "  tipsLeft: " + settings.Int("tipsLeft", -1) +
                            "  menu items: " + IslandBorder.ContextMenu.Items.Count + "\n");
                    }
                    return;
                }
                if (Environment.GetEnvironmentVariable("DI_PREVIEW_SETTINGS") == "1")
                {
                    if (step == 1) OpenSettings();
                    else if (step == 2)
                    {
                        // picture of the Settings window, then the Today page
                        var el = (FrameworkElement)settingsWin.Content;
                        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(el);
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                        using (var fs = File.Create(Path.Combine(Program.ExeDir, "render-settings.png"))) enc.Save(fs);
                        settingsWin.Close();
                        fsTimer.Stop(); SetHidden(false);
                        Expand(); ShowPage(4);
                    }
                    else if (step == 4) { RenderSelf(4); t.Stop(); File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"), "home: " + PdHomeLabel.Text + " / " + PdHomeTime.Text + " / " + PdRate.Text + "\n"); }
                    return;
                }
                if (step == 2) Expand();
                else if (step >= 3 && step <= 7) ShowPage(step - 2);
                else if (step == 8) ShowPage(0);
                else if (step == 9) Collapse();
                else if (step == 10) ShowHud("", Brushes.White, "", 0.42, "42", accent, 1600);
                else if (step == 11 && Environment.GetEnvironmentVariable("DI_REALPRIV") != "1") { privHold = true; ApplyPrivacy(new List<PrivacyUse> { new PrivacyUse { Camera = true, App = "Zoom Meetings" }, new PrivacyUse { Camera = false, App = "Zoom Meetings" } }); }
                else if (step == 12) Expand();
                else if (step == 13 && Environment.GetEnvironmentVariable("DI_REALPRIV") != "1") { Collapse(); ApplyPrivacy(new List<PrivacyUse> { new PrivacyUse { Camera = false, App = "Discord" } }); }
                else if (step == 14)
                {
                    t.Stop();
                    var sb = new StringBuilder();
                    sb.AppendLine("window: " + win.ActualWidth + "x" + win.ActualHeight + " dip, scale " + islandScale + ", sysDpi " + sysDpi);
                    sb.AppendLine("media: playing=" + playing + " title='" + TTitle.Text + "'");
                    sb.AppendLine("weather: " + (wx != null ? wx.City + " " + wx.Temp.ToString("0") : "(not yet)"));
                    sb.AppendLine("shelf: " + shelf.Count + " items, icons " + shelfIcons.Count + ", tiles " + ShItems.Children.Count);
                    sb.AppendLine("privacy: on=" + privOn + " tag='" + PrivTag.Text + "'");
                    try { sb.AppendLine("real privacy read: " + IslandPrivacy.Read().Count + " in use"); } catch (Exception ex) { sb.AppendLine("privacy read error: " + ex.Message); }
                    var proc = System.Diagnostics.Process.GetCurrentProcess();
                    sb.AppendLine("memory: working set " + proc.WorkingSet64 / 1048576 + " MB, private " + proc.PrivateMemorySize64 / 1048576 + " MB");
                    File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"), sb.ToString());
                }
            });
        };
        t.Start();
    }

    // draw the island itself to a picture (works even while the display is off)
    void RenderSelf(int step)
    {
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x50, 0x58, 0x66)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        rtb.Render(bg);
        rtb.Render(root);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using (var fs = File.Create(Path.Combine(Program.ExeDir, "render-step" + step + ".png"))) enc.Save(fs);
    }

    void RenderWindow(Window w, string name)
    {
        var el = (FrameworkElement)w.Content;
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(el.ActualWidth + 40), (int)(el.ActualHeight + 40), 96, 96, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x50, 0x58, 0x66)), null, new Rect(0, 0, el.ActualWidth + 40, el.ActualHeight + 40));
        rtb.Render(bg);
        rtb.Render(el);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using (var fs = File.Create(Path.Combine(Program.ExeDir, "render-" + name + ".png"))) enc.Save(fs);
    }

    void SaveTestStep(int step, DispatcherTimer t)
    {
        if (step == 1) OpenSettings();
        else if (step == 2)
        {
            ((TextBox)sf["SFocus"]).Text = "30";
            ((TextBox)sf["SCity"]).Text = "Taichung";
        }
        else if (step == 3)
        {
            // press Save the way a click does
            ((Button)sf["SSave"]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        else if (step == 5)
        {
            t.Stop();
            var sb = new StringBuilder();
            sb.AppendLine("settings window still open: " + (settingsWin != null && settingsWin.IsVisible));
            sb.AppendLine("error shown: '" + ((TextBlock)sf["SError"]).Text + "'");
            sb.AppendLine("timer chip: " + TmFocus.Content + "  timer: " + TmTime.Text);
            sb.AppendLine("weather: " + PwCity.Text + " / " + PwDesc.Text);
            sb.AppendLine("settings.json: " + File.ReadAllText(Path.Combine(IslandSettings.DataDir, "settings.json")));
            File.WriteAllText(Path.Combine(Program.ExeDir, "preview-status.txt"), sb.ToString());
        }
    }
}
