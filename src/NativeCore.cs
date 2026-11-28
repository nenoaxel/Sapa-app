using System;
using System.Runtime.InteropServices;
using System.Text;

public static class IslandNative {
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint f);
    struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    public static uint DpiAt(int x, int y) {
        POINT p; p.X = x; p.Y = y; uint dx, dy;
        return GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out dx, out dy) == 0 ? dx : 96;
    }
}

// Keeps a window on the desktop layer: above the wallpaper/icons, below every app window
public static class IslandDesk {
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string c, string w);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    public static void PinAboveDesktop(IntPtr h) {
        IntPtr cur = FindWindow("Progman", null);
        if (cur == IntPtr.Zero) return;
        // older wallpaper setups put WorkerW layers directly above Progman: treat them as desktop too
        while (true) {
            IntPtr prev = GetWindow(cur, 3);
            if (prev == IntPtr.Zero) break;
            StringBuilder sb = new StringBuilder(64); GetClassName(prev, sb, 64);
            if (sb.ToString() != "WorkerW") break;
            cur = prev;
        }
        IntPtr after = GetWindow(cur, 3);
        if (after == h) return;
        SetWindowPos(h, after == IntPtr.Zero ? IntPtr.Zero : after, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
    }
}

public static class IslandShell {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr res);
    public static void BroadcastColorChange() {
        IntPtr r; SendMessageTimeout((IntPtr)0xffff, 0x001A, IntPtr.Zero, "ImmersiveColorSet", 0x0002, 300, out r);
    }
}

// Peak level of whatever is playing on the default speakers (drives the visualizer)
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class IslandMMDeviceEnumerator {}
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandMMDeviceEnumerator {
    int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
    int GetDefaultAudioEndpoint(int flow, int role, out IIslandMMDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandMMDevice {
    int Activate(ref Guid iid, int ctx, IntPtr prm, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandAudioMeter { int GetPeakValue(out float peak); }
public static class IslandAudio {
    static IIslandAudioMeter meter;
    static DateTime lastInit = DateTime.MinValue;
    public static float Peak() {
        try {
            // re-acquire periodically so switching speakers/headphones is picked up
            if (meter != null && (DateTime.Now - lastInit).TotalSeconds > 15) meter = null;
            if (meter == null) {
                if ((DateTime.Now - lastInit).TotalSeconds < 3) return 0;
                lastInit = DateTime.Now;
                var en = (IIslandMMDeviceEnumerator)new IslandMMDeviceEnumerator();
                IIslandMMDevice dev; en.GetDefaultAudioEndpoint(0, 1, out dev);
                Guid g = typeof(IIslandAudioMeter).GUID; object o;
                dev.Activate(ref g, 23, IntPtr.Zero, out o);
                meter = (IIslandAudioMeter)o;
            }
            float p; meter.GetPeakValue(out p); return p;
        } catch { meter = null; return 0; }
    }
}
