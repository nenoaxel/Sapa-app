// Sapa.exe
//   (no args)  runs the notch
//   --keep     keeper mode: started by the "Sapa" scheduled task (sign-in, unlock, every 5 min);
//              relaunches the notch if it isn't running, unless it was closed from its own menu
//              (which leaves user-closed.flag until the next sign-in)
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

static class Program
{
    public const string IslandMutexName = @"Local\" + AppInfo.Id;
    const string KeeperMutexName = @"Local\" + AppInfo.Id + "Keeper";

    public static Mutex IslandMutex;
    public static string ExePath;
    public static string ExeDir;

    [STAThread]
    static int Main(string[] args)
    {
        ExePath = Process.GetCurrentProcess().MainModule.FileName;
        ExeDir = Path.GetDirectoryName(ExePath);
        Migration.CopyOldData();
        if (args.Length > 0 && args[0].Equals("--keep", StringComparison.OrdinalIgnoreCase))
            return Keep();
        if (args.Length > 0 && args[0].Equals("--install", StringComparison.OrdinalIgnoreCase))
        {
            // called by the installer: (re)create the startup task for this exe and start it
            IslandTask.Install();
            return 0;
        }
        if (args.Length > 0 && args[0].Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            // called by the uninstaller before it removes the program files
            Cleanup.All();
            return 0;
        }
        return RunIsland();
    }

    static int RunIsland()
    {
        // per-monitor DPI aware: windows on scaled monitors draw crisp and correct their own size
        IslandNative.SetProcessDpiAwarenessContext((IntPtr)(-4));

        bool created;
        IslandMutex = new Mutex(true, IslandMutexName, out created);
        if (!created) return 0;
        // opened again by hand (e.g. from the Start menu): let the keeper look after it again
        try { File.Delete(Path.Combine(IslandSettings.DataDir, "user-closed.flag")); } catch { }

        // Draw on the CPU: for a window this small it's just as smooth, and it skips the graphics
        // driver's large memory reservation (measured: ~90 MB instead of ~240 MB, CPU no higher).
        // DI_GPU=1 switches back to GPU drawing.
        if (TestHooks.Env("DI_GPU") != "1")
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        AppsEntry.Update();
        ThreadPool.QueueUserWorkItem(delegate { Migration.MoveStartupTask(); });

        Event(AppInfo.Name + " " + AppInfo.Version + " started");
        var app = new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.SessionEnding += delegate (object s, SessionEndingCancelEventArgs e) { Event("Windows is signing out / shutting down (" + e.ReasonSessionEnding + ")"); };
        app.Exit += delegate (object s, ExitEventArgs e) { Event("exited (code " + e.ApplicationExitCode + ")"); };
        // never let one bad event take the whole app down: log it and keep running
        app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e)
        {
            Log(e.Exception.ToString());
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
        {
            Log(e.ExceptionObject.ToString());
        };
        try
        {
            var island = new Island();
            island.Start();
            app.Run();
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            MessageBox.Show(AppInfo.Name + " couldn't start:\n\n" + ex.Message, AppInfo.Name);
            return 1;
        }
        return 0;
    }

    static int Keep()
    {
        bool created;
        using (var keeper = new Mutex(true, KeeperMutexName, out created))
        {
            if (!created) return 0;
            string flag = Path.Combine(IslandSettings.DataDir, "user-closed.flag");
            // a fresh sign-in always brings the notch back
            try { File.Delete(flag); } catch { }
            Event("keeper started");
            AppDomain.CurrentDomain.ProcessExit += delegate { Event("keeper exiting"); };
            while (true)
            {
                if (!File.Exists(flag))
                {
                    Mutex running;
                    if (Mutex.TryOpenExisting(IslandMutexName, out running)) running.Dispose();
                    else
                    {
                        Event("keeper: not running, starting it");
                        try { Process.Start(new ProcessStartInfo(ExePath) { UseShellExecute = false }); } catch (Exception ex) { Event("keeper: start failed: " + ex.Message); }
                    }
                }
                Thread.Sleep(10000);
            }
        }
    }

    static string LogDir
    {
        get { string d = Path.Combine(IslandSettings.DataDir, "logs"); try { Directory.CreateDirectory(d); } catch { } return d; }
    }

    // short history of starts, stops and relaunches (kept under ~100 KB), to explain a missing notch
    public static void Event(string text)
    {
        try
        {
            string f = Path.Combine(LogDir, "events.log");
            if (File.Exists(f) && new FileInfo(f).Length > 100000)
            {
                var keep = File.ReadAllLines(f);
                File.WriteAllLines(f, new System.Collections.Generic.List<string>(keep).GetRange(keep.Length / 2, keep.Length - keep.Length / 2));
            }
            File.AppendAllText(f, DateTime.Now.ToString("s") + "  [" + Process.GetCurrentProcess().Id + "] " + text + Environment.NewLine);
        }
        catch { }
    }

    public static void Log(string text)
    {
        try
        {
            string f = Path.Combine(LogDir, "errors.log");
            if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("s") + "  " + text + Environment.NewLine);
        }
        catch { }
    }
}

// the Settings > Apps entry: name, version, icon, size and how to uninstall
static class AppsEntry
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    // installed with Sapa-Setup.exe: the installer owns the Apps entry and shortcut
    public static bool BySetup { get { return File.Exists(Path.Combine(Program.ExeDir, "unins000.exe")); } }

    public static void Update()
    {
        if (TestHooks.Env("DI_PREVIEW") == "1") return;   // test copies leave it alone
        if (BySetup)
        {
            // an entry left from a script install would show Sapa twice in Settings > Apps
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Root + AppInfo.Id, false); } catch { }
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Root + AppInfo.OldId, false); } catch { }
            return;
        }
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Root + AppInfo.Id))
            {
                k.SetValue("DisplayName", AppInfo.Name);
                k.SetValue("DisplayVersion", AppInfo.Version);
                k.SetValue("Publisher", AppInfo.Name);
                k.SetValue("DisplayIcon", Program.ExePath + ",0");
                k.SetValue("InstallLocation", Program.ExeDir);
                k.SetValue("UninstallString", "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" +
                                              Path.Combine(Program.ExeDir, "Uninstall.ps1") + "\"");
                k.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
                long bytes = 0;
                foreach (var f in Directory.GetFiles(Program.ExeDir, "*", SearchOption.AllDirectories)) bytes += new FileInfo(f).Length;
                k.SetValue("EstimatedSize", (int)(bytes / 1024), Microsoft.Win32.RegistryValueKind.DWord);
            }
            // the entry from the app's earlier name
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Root + AppInfo.OldId, false);
        }
        catch { }
        Shortcut();
    }

    // Start menu shortcut, pointing at this exe
    static void Shortcut()
    {
        try
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            try { File.Delete(Path.Combine(programs, "Dynamic Island.lnk")); } catch { }
            string lnk = Path.Combine(programs, AppInfo.Name + ".lnk");
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            var t = sc.GetType();
            string current = (string)t.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null);
            if (File.Exists(lnk) && string.Equals(current, Program.ExePath, StringComparison.OrdinalIgnoreCase)) return;
            t.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Program.ExePath });
            t.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Program.ExeDir });
            t.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { AppInfo.Name + " - a little helper at the top of your screen" });
            t.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
        }
        catch { }
    }
}

// what uninstalling removes besides the program files: the running copies, the startup task, a
// changed accent colour, Sapa's own Apps entry and shortcut, and its data folder (settings, Shelf
// list, caches, logs, the downloaded lyrics engine). Your own lyrics files and Shelf files stay.
static class Cleanup
{
    public static void All()
    {
        try { IslandTask.Delete(AppInfo.Name); } catch { }
        // stop every other running Sapa (the keeper first, so it can't restart the notch)
        int me = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Program.ExePath)))
        {
            if (p.Id == me) continue;
            try { p.Kill(); p.WaitForExit(3000); } catch { }
        }
        try { IslandTheme.RestoreAccent(); } catch { }
        try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppInfo.Id, false); } catch { }
        try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppInfo.Name + ".lnk")); } catch { }
        try { Directory.Delete(IslandSettings.DataDir, true); } catch { }
    }
}

// carrying things over from the app's earlier name ("Dynamic Island") on this machine
static class Migration
{
    static string Local(string id) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), id); }

    // settings, shelf, cached lyrics, accent backup, exchange rate: copied once (the old folder stays as it was)
    public static void CopyOldData()
    {
        if (!string.IsNullOrEmpty(TestHooks.Env("DI_DATADIR"))) return;
        string oldDir = Local(AppInfo.OldId), newDir = Local(AppInfo.Id);
        if (Directory.Exists(newDir) || !Directory.Exists(oldDir)) return;
        try
        {
            foreach (var f in Directory.GetFiles(oldDir, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(oldDir.Length + 1);
                if (rel.EndsWith(".flag") || rel.EndsWith(".wav")) continue;
                string to = Path.Combine(newDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(f, to, false);
            }
        }
        catch { }
    }

    // replace the old "Dynamic Island" startup task with "Sapa", keeping it on or off as it was
    public static void MoveStartupTask()
    {
        if (TestHooks.Env("DI_PREVIEW") == "1") return;
        try
        {
            bool oldExists, oldOn = IslandTask.IsEnabled(AppInfo.OldTask, out oldExists);
            if (!oldExists) return;
            bool exists;
            IslandTask.IsEnabled(AppInfo.Name, out exists);
            if (!exists && oldOn) IslandTask.SetEnabled(true);
            IslandTask.Delete(AppInfo.OldTask);
            Program.Event("moved the startup task from \"" + AppInfo.OldTask + "\" to \"" + AppInfo.Name + "\"");
        }
        catch (Exception ex) { Program.Log("task move: " + ex); }
    }
}
