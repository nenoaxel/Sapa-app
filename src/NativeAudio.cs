using System;
using System.Runtime.InteropServices;
using System.Threading;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class IslandSpecEnumCo {}
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandSpecEnum {
    [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IIslandSpecDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandSpecDevice {
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr prm, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandAudioClient {
    [PreserveSig] int Initialize(int shareMode, uint flags, long bufferDuration, long periodicity, IntPtr format, IntPtr session);
    [PreserveSig] int GetBufferSize(out uint frames);
    [PreserveSig] int GetStreamLatency(out long latency);
    [PreserveSig] int GetCurrentPadding(out uint padding);
    [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
    [PreserveSig] int GetMixFormat(out IntPtr format);
    [PreserveSig] int GetDevicePeriod(out long def, out long min);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr h);
    [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandCaptureClient {
    [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpcPos);
    [PreserveSig] int ReleaseBuffer(uint frames);
    [PreserveSig] int GetNextPacketSize(out uint frames);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IIslandEndpointVolume {
    [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
    [PreserveSig] int GetMasterVolumeLevel(out float db);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
    [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
    [PreserveSig] int SetMute(int mute, ref Guid ctx);
    [PreserveSig] int GetMute(out int mute);
}

// Master volume of the default speakers (for the volume pop-up). Returns -1 when unavailable.
public static class IslandVolume {
    static IIslandEndpointVolume ep;
    static DateTime lastInit = DateTime.MinValue;
    public static float Read(out bool muted) {
        muted = false;
        try {
            // re-acquire now and then so switching to headphones/speakers is followed
            if (ep != null && (DateTime.Now - lastInit).TotalSeconds > 20) ep = null;
            if (ep == null) {
                lastInit = DateTime.Now;
                var en = (IIslandSpecEnum)new IslandSpecEnumCo();
                IIslandSpecDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) < 0) return -1;
                Guid iid = typeof(IIslandEndpointVolume).GUID; object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) < 0) return -1;
                ep = (IIslandEndpointVolume)o;
            }
            float level; int m;
            if (ep.GetMasterVolumeLevelScalar(out level) < 0 || ep.GetMute(out m) < 0) { ep = null; return -1; }
            muted = m != 0;
            return level;
        } catch { ep = null; return -1; }
    }
}

public static class IslandSpectrum {
    const int N = 1024;
    static readonly float[] ring = new float[N];
    static int ringPos;
    static readonly object gate = new object();
    static DateTime lastData = DateTime.MinValue;
    static int rate = 48000;
    static volatile bool ok;
    static Thread worker;
    static float[] smooth = new float[0];

    public static bool Available { get { return ok; } }

    // ---- recording what the speakers play (for lyrics auto-sync): 16 kHz mono, 16-bit
    static volatile bool recording;
    static System.Collections.Generic.List<short> rec;
    static System.Diagnostics.Stopwatch recClock;
    static double recAcc; static int recAccN; static long recPhase;

    public static void StartRecording() {
        Start();
        lock (gate) {
            rec = new System.Collections.Generic.List<short>(16000 * 300);
            recAcc = 0; recAccN = 0; recPhase = 0;
            recClock = System.Diagnostics.Stopwatch.StartNew();
            recording = true;
        }
    }

    public static double RecordedSeconds { get { lock (gate) { return rec == null ? 0 : rec.Count / 16000.0; } } }

    public static short[] StopRecording() {
        lock (gate) {
            recording = false;
            PadToClock();
            var r = rec == null ? new short[0] : rec.ToArray();
            rec = null;
            return r;
        }
    }

    // loopback delivers nothing while nothing plays: fill those gaps with silence to keep time
    static void PadToClock() {
        if (rec == null || recClock == null) return;
        long expected = (long)(recClock.Elapsed.TotalSeconds * 16000);
        while (rec.Count < expected - 1600) rec.Add(0);
    }

    // called under gate for each mono sample at the device rate; box-filter down to 16 kHz
    static void RecSample(float s) {
        if (rec == null) return;
        recAcc += s; recAccN++;
        recPhase += 16000;
        if (recPhase >= rate) {
            recPhase -= rate;
            double v = recAcc / recAccN * 32767.0;
            rec.Add((short)Math.Max(-32768, Math.Min(32767, v)));
            recAcc = 0; recAccN = 0;
        }
    }

    public static void Start() {
        if (worker != null) return;
        worker = new Thread(Run);
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    static void Run() {
        while (true) {
            try { Capture(); } catch { }
            ok = false;
            Thread.Sleep(3000);
        }
    }

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    static void Capture() {
        var en = (IIslandSpecEnum)new IslandSpecEnumCo();
        IIslandSpecDevice dev;
        Check(en.GetDefaultAudioEndpoint(0, 1, out dev));          // speakers, multimedia
        Guid iid = typeof(IIslandAudioClient).GUID; object o;
        Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o));
        var client = (IIslandAudioClient)o;
        IntPtr fmt;
        Check(client.GetMixFormat(out fmt));
        int channels = Marshal.ReadInt16(fmt, 2);
        rate = Marshal.ReadInt32(fmt, 4);
        int bits = Marshal.ReadInt16(fmt, 14);
        Check(client.Initialize(0, 0x00020000, 1000000, 0, fmt, IntPtr.Zero));   // shared, LOOPBACK, 100 ms
        Marshal.FreeCoTaskMem(fmt);
        Guid cid = typeof(IIslandCaptureClient).GUID; object co;
        Check(client.GetService(ref cid, out co));
        var cap = (IIslandCaptureClient)co;
        Check(client.Start());
        ok = true;
        DateTime started = DateTime.Now;
        float[] fbuf = new float[0];
        short[] sbuf = new short[0];
        try {
            while (true) {
                Thread.Sleep(10);
                uint packet;
                Check(cap.GetNextPacketSize(out packet));
                while (packet > 0) {
                    IntPtr data; uint frames, flags; ulong p1, p2;
                    Check(cap.GetBuffer(out data, out frames, out flags, out p1, out p2));
                    int total = (int)frames * channels;
                    bool silent = (flags & 2) != 0;
                    if (!silent) {
                        if (bits == 32) { if (fbuf.Length < total) fbuf = new float[total]; Marshal.Copy(data, fbuf, 0, total); }
                        else            { if (sbuf.Length < total) sbuf = new short[total]; Marshal.Copy(data, sbuf, 0, total); }
                    }
                    lock (gate) {
                        if (recording) PadToClock();
                        for (int f = 0; f < frames; f++) {
                            float s = 0;
                            if (!silent) {
                                for (int c = 0; c < channels; c++)
                                    s += bits == 32 ? fbuf[f * channels + c] : sbuf[f * channels + c] / 32768f;
                                s /= channels;
                            }
                            ring[ringPos] = s;
                            ringPos = (ringPos + 1) % N;
                            if (recording) RecSample(s);
                        }
                        lastData = DateTime.Now;
                    }
                    Check(cap.ReleaseBuffer(frames));
                    Check(cap.GetNextPacketSize(out packet));
                }
                // reconnect now and then while quiet, so switching speakers/headphones is followed
                if ((DateTime.Now - started).TotalSeconds > 30 && (DateTime.Now - lastData).TotalSeconds > 2) break;
            }
        } finally {
            try { client.Stop(); } catch { }
            Marshal.ReleaseComObject(cap);
            Marshal.ReleaseComObject(client);
        }
    }

    static void Fft(double[] re, double[] im) {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++) {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
        }
        for (int len = 2; len <= n; len <<= 1) {
            double ang = -2 * Math.PI / len;
            double wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len) {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++) {
                    int a = i + k, b = i + k + len / 2;
                    double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - xr; im[b] = im[a] - xi;
                    re[a] += xr; im[a] += xi;
                    double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                }
            }
        }
    }

    // count log-spaced bands from ~50 Hz to 16 kHz, each 0..1, smoothed (fast rise, slower fall)
    public static float[] Bands(int count) {
        if (!ok) return null;
        double[] re = new double[N], im = new double[N];
        lock (gate) {
            if ((DateTime.Now - lastData).TotalMilliseconds < 250)
                for (int i = 0; i < N; i++)
                    re[i] = ring[(ringPos + i) % N] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1)));
        }
        Fft(re, im);
        if (smooth.Length != count) smooth = new float[count];
        double fMin = 50, fMax = Math.Min(16000, rate / 2.0);
        var res = new float[count];
        for (int b = 0; b < count; b++) {
            double f0 = fMin * Math.Pow(fMax / fMin, (double)b / count);
            double f1 = fMin * Math.Pow(fMax / fMin, (double)(b + 1) / count);
            int k0 = Math.Max(1, (int)(f0 * N / rate));
            int k1 = Math.Min(N / 2, Math.Max(k0 + 1, (int)Math.Ceiling(f1 * N / rate)));
            double m = 0;
            for (int k = k0; k < k1; k++) m = Math.Max(m, Math.Sqrt(re[k] * re[k] + im[k] * im[k]));
            double db = 20 * Math.Log10(m / (N / 4.0) + 1e-9);
            db += 3.0 * Math.Log(Math.Sqrt(f0 * f1) / 1000.0, 2);     // treble is naturally quieter: tilt it up
            float v = (float)Math.Max(0, Math.Min(1, (db + 60) / 50));
            smooth[b] = v > smooth[b] ? v : smooth[b] * 0.80f + v * 0.20f;
            res[b] = smooth[b];
        }
        return res;
    }
}
