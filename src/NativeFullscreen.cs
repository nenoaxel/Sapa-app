using System;
using System.Runtime.InteropServices;
using System.Text;

public static class IslandFullscreen {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    struct RECT { public int L, T, R, B; }

    public static bool CoversScreen(int x, int y, int w, int h, uint ownPid) {
        IntPtr f = GetForegroundWindow();
        if (f == IntPtr.Zero || !IsWindowVisible(f)) return false;
        uint pid; GetWindowThreadProcessId(f, out pid);
        if (pid == ownPid) return false;
        var sb = new StringBuilder(64); GetClassName(f, sb, 64);
        string c = sb.ToString();
        // the desktop, taskbar and Start/search surfaces are not full-screen apps
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "Windows.UI.Core.CoreWindow") return false;
        int cloaked;
        if (DwmGetWindowAttribute(f, 14, out cloaked, 4) == 0 && cloaked != 0) return false;   // DWMWA_CLOAKED
        RECT r;
        if (!GetWindowRect(f, out r)) return false;
        return r.L <= x && r.T <= y && r.R >= x + w && r.B >= y + h;
    }
}
