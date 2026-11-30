// Soundtrack for "Sapa - your desktop buddy" (31 s): a light, bouncy 120 BPM track in C major
// (C - G - Am - F) with marimba-like plucks, plus every sound effect of the video and the
// two-note "ding-dong" sound logo on the final wink. Pure synthesis, no samples.
//   Music2.exe out.wav
using System;
using System.IO;

static class Music2
{
    const int SR = 44100;
    const double Len = 31.0, Beat = 0.5, Bar = 2.0;
    static readonly Random rnd = new Random(11);
    static int N = (int)(SR * Len);
    static double[] music = new double[N], drums = new double[N], sfx = new double[N], duck = new double[N];

    static double Hz(double midi) { return 440 * Math.Pow(2, (midi - 69) / 12.0); }
    static readonly int[][] Chords = { new[] { 60, 64, 67 }, new[] { 55, 59, 62 }, new[] { 57, 60, 64 }, new[] { 53, 57, 60 } };   // C G Am F
    static readonly int[] Roots = { 36, 43, 45, 41 };

    static int Main(string[] args)
    {
        for (int i = 0; i < N; i++) duck[i] = 1;
        Func<double, int> chordAt = t => (int)(t / Bar) % 4;

        // ---------------------------------------------------------------- music
        // pad (soft, always there; warmer in the evening part)
        for (double t = 0; t < Len; t += Bar)
        {
            int c = t >= 26 ? 0 : chordAt(t);
            double dur = t >= 26 ? Len - t : Bar + 0.25;
            double vol = t < 3 ? 0.05 : t >= 23 && t < 26 ? 0.11 : 0.07;
            foreach (int n in Chords[c])
                for (int d = -1; d <= 1; d += 2)
                    Tone(music, t, dur, Hz(n) * Math.Pow(2, d * 6 / 1200.0), 0.25, 0.5, Saw, vol);
        }
        LowPass(music, 1100);

        // marimba-ish plucks: 8th-note pattern over the chord, busier from 9 s
        var pluck = new double[N];
        int[] pat = { 0, 2, 1, 2, 0, 2, 1, 3 };
        int step = 0;
        for (double t = 0; t < 26; t += Beat / 2, step++)
        {
            bool busy = t >= 9 && t < 23;
            if (!busy && step % 2 == 1) continue;              // sparser outside the main part
            if (t >= 23 && step % 4 != 0) continue;            // evening: very sparse
            var ch = Chords[chordAt(t)];
            int idx = pat[step % 8];
            int note = idx == 3 ? ch[0] + 12 : ch[idx];
            note += 12;
            double vel = t < 3 ? 0.18 : busy ? 0.24 : 0.2;
            Marimba(pluck, t, Hz(note), vel);
        }
        Echo(pluck, 0.375, 0.25);
        Add(music, pluck, 1);

        // bass (from 9 s): root on 1 and the "and" of 2, a bouncy pattern
        for (double t = 9; t < 23; t += Bar)
        {
            int c = chordAt(t);
            foreach (var off in new[] { 0.0, 0.75, 1.0, 1.5 })
                Tone(music, t + off, 0.2, Hz(Roots[c] + 12), 0.004, 0.05, Triangle, 0.3);
        }

        // ---------------------------------------------------------------- drums (3 - 23 s, lighter at first)
        for (double t = 3; t < 23; t += Beat)
        {
            bool full = t >= 9;
            if (!full && ((int)Math.Round(t / Beat)) % 2 == 1) continue;   // half-time kick at first
            Kick(t, full ? 0.9 : 0.6);
        }
        for (double t = 9; t < 23; t += Beat)
        {
            int b = (int)Math.Round((t % Bar) / Beat);
            if (b == 1 || b == 3) NoiseHit(drums, t, 0.14, 26, 900, 0.28);        // soft clap
        }
        for (double t = 3; t < 23; t += Beat / 4)
        {
            int s = (int)Math.Round(t / (Beat / 4)) % 4;
            NoiseHit(drums, t, 0.035, 90, 6000, s == 2 ? 0.12 : 0.05);           // soft shaker
        }

        // ---------------------------------------------------------------- sound effects
        // soft, rounded effects in the song's key (C major), re-timed to the softer motion
        Air(0.15, 0.6, false, 0.16);                   // the dot floats down
        SoftThump(0.7, 0.4);                           // lands
        Bloop(0.92, 0.3, 220, 330, 0.12);              // tiny bounce
        Bloop(1.25, 0.55, 260, 520, 0.14);             // stretches into the pill
        Mar(2.0, 76, 0.26); Mar(2.09, 79, 0.26);       // "hi!"
        Mar(2.45, 96, 0.05);                           // blink
        Air(3.05, 1.1, true, 0.18);                    // floats up to the laptop
        Mar(4.3, 72, 0.26); SoftThump(4.3, 0.15);      // docks
        Air(5.9, 0.5, true, 0.1);                      // dissolve to the timer
        Mar(7.3, 79, 0.24);                            // Start
        for (double t = 7.55; t < 9.0; t += 0.25) Mar(t, ((int)(t * 4) % 2 == 0) ? 84 : 91, 0.045);   // gentle ticking
        Air(8.95, 0.8, false, 0.14);                   // slide to the music
        Bloop(10.5, 0.6, 300, 600, 0.12);              // stretches for the lyrics
        Mar(14.0, 72, 0.2); Mar(14.08, 76, 0.2);       // download done
        Mar(15.0, 79, 0.2); Air(15.0, 0.15, true, 0.05);   // screenshot
        for (int i = 0; i < 3; i++) Mar(16.0 + i * 0.08, 72 + i * 2, 0.13);   // volume up
        Bell(17.0, 79, 0.18, 1.0);                     // camera on
        Air(19.0, 0.7, true, 0.14); Bloop(19.0, 0.6, 250, 500, 0.1);   // opens
        foreach (var t in new[] { 20.05, 20.85, 21.65 }) Air(t, 0.5, false, 0.08);   // pages slide
        SoftThump(22.7, 0.25); Mar(22.72, 84, 0.12);   // the file lands
        Bloop(23.0, 0.8, 600, 300, 0.1);               // evening
        Bloop(24.3, 0.9, 420, 280, 0.07);              // sleepy
        Mar(25.6, 88, 0.16); Bell(25.62, 96, 0.08, 1.0);   // wink + sparkle
        SoftThump(26.85, 0.25); Bloop(26.85, 0.5, 300, 700, 0.1);   // pops into the icon
        Bell(27.75, 79, 0.36, 1.2);                    // sound logo: "ding"
        Bell(28.0, 84, 0.4, 1.2);                      //             "dong"        for (double t = 26.6; t < Len; t += Bar) foreach (int n in Chords[0]) Tone(music, t, Bar + 0.3, Hz(n + 12), 0.3, 0.6, Triangle, 0.05);

        // ---------------------------------------------------------------- mix
        Room(sfx, 0.22);
        var L = new double[N]; var R = new double[N];
        int haas = (int)(0.011 * SR);
        for (int i = 0; i < N; i++)
        {
            double t = i / (double)SR;
            double fade = Math.Min(1, t / 0.2) * Math.Min(1, (Len - t) / 1.2);
            double m = music[i] * duck[i];
            double mR = (i >= haas ? music[i - haas] : 0) * duck[i];
            L[i] = (m + drums[i] * 0.75 + sfx[i] * 0.8) * fade;
            R[i] = (mR + drums[i] * 0.75 + sfx[i] * 0.8) * fade;
        }
        double peak = 0;
        for (int i = 0; i < N; i++) peak = Math.Max(peak, Math.Max(Math.Abs(L[i]), Math.Abs(R[i])));
        double g = 1.4 / peak;
        using (var w = new BinaryWriter(File.Create(args.Length > 0 ? args[0] : "music2.wav")))
        {
            int bytes = N * 4;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16);
            w.Write((short)1); w.Write((short)2); w.Write(SR); w.Write(SR * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            for (int i = 0; i < N; i++) { w.Write((short)(Math.Tanh(L[i] * g) * 30500)); w.Write((short)(Math.Tanh(R[i] * g) * 30500)); }
        }
        return 0;
    }

    // ---------------------------------------------------------------- instruments
    static double Saw(double ph) { return 2 * (ph - Math.Floor(ph + 0.5)); }
    static double Triangle(double ph) { return 1 - 4 * Math.Abs(ph - Math.Floor(ph + 0.5)); }

    static void Tone(double[] buf, double t0, double dur, double f, double atk, double rel, Func<double, double> wave, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)((dur + rel) * SR);
        double ph = rnd.NextDouble();
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            double env = tt < atk ? tt / atk : tt < dur ? 1 : Math.Max(0, 1 - (tt - dur) / rel);
            ph += f / SR;
            buf[s0 + j] += wave(ph) * env * amp;
        }
    }

    // wooden, marimba-like: a sine with a quickly fading 4th partial and a fast decay
    static void Marimba(double[] buf, double t0, double f, double amp)
    {
        int s0 = (int)(t0 * SR);
        for (int j = 0; j < SR * 0.6 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            double v = Math.Sin(2 * Math.PI * f * tt) * Math.Exp(-tt * 9) + 0.5 * Math.Sin(2 * Math.PI * f * 4 * tt) * Math.Exp(-tt * 40);
            buf[s0 + j] += v * amp * Math.Min(1, j / 40.0);
        }
    }

    // a bright FM bell, used for the sound logo
    static void Bell(double t0, int midi, double amp, double index = 2.2)
    {
        double f = Hz(midi);
        int s0 = (int)(t0 * SR);
        for (int j = 0; j < SR * 2.2 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            double mod = Math.Sin(2 * Math.PI * f * 3.5 * tt) * index * Math.Exp(-tt * 6);
            sfx[s0 + j] += Math.Sin(2 * Math.PI * f * tt + mod) * Math.Exp(-tt * 1.8) * amp * Math.Min(1, j / 220.0);
        }
    }

    static void Kick(double t0, double amp)
    {
        int s0 = (int)(t0 * SR);
        double ph = 0;
        for (int j = 0; j < SR * 0.35 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            ph += 2 * Math.PI * (50 + 100 * Math.Exp(-tt * 30)) / SR;
            drums[s0 + j] += Math.Sin(ph) * Math.Exp(-tt * 9) * amp;
            duck[s0 + j] = Math.Min(duck[s0 + j], 1 - 0.45 * Math.Exp(-tt * 10));
        }
    }

    static void NoiseHit(double[] buf, double t0, double dur, double decay, double hp, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR);
        double a = Math.Exp(-2 * Math.PI * hp / SR), lp = 0;
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double x = rnd.NextDouble() * 2 - 1;
            lp = a * lp + (1 - a) * x;
            buf[s0 + j] += (x - lp) * Math.Exp(-j / (double)SR * decay) * amp;
        }
    }

    // ---------------------------------------------------------------- effects
    static void Whoosh(double t0, double dur, bool up, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR);
        double lp = 0;
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double p = j / (double)len;
            double cut = up ? 400 + 5000 * p : 5400 - 5000 * p;
            double a = Math.Exp(-2 * Math.PI * cut / SR);
            lp = a * lp + (1 - a) * (rnd.NextDouble() * 2 - 1);
            sfx[s0 + j] += lp * Math.Sin(Math.PI * p) * amp * 1.6;
        }
    }

    static void Thump(double t0, double amp)
    {
        int s0 = (int)(t0 * SR); double ph = 0;
        for (int j = 0; j < SR * 0.25 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            ph += 2 * Math.PI * (90 + 160 * Math.Exp(-tt * 40)) / SR;
            sfx[s0 + j] += Math.Sin(ph) * Math.Exp(-tt * 16) * amp;
        }
        NoiseHit(sfx, t0, 0.02, 200, 2000, amp * 0.4);
    }

    static void Boing(double t0, double amp)
    {
        int s0 = (int)(t0 * SR); double ph = 0;
        for (int j = 0; j < SR * 0.3 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            ph += 2 * Math.PI * (220 + 180 * Math.Sin(tt * 40) * Math.Exp(-tt * 8)) / SR;
            sfx[s0 + j] += Math.Sin(ph) * Math.Exp(-tt * 10) * amp;
        }
    }

    static void Sweep(double t0, double dur, double f0, double f1, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR); double ph = 0;
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double p = j / (double)len;
            ph += 2 * Math.PI * (f0 + (f1 - f0) * p * p) / SR;
            sfx[s0 + j] += Math.Sin(ph) * Math.Sin(Math.PI * p) * amp;
        }
    }

    static void Chirp(double t0, int[] notes, double each, double amp)
    {
        for (int k = 0; k < notes.Length; k++)
        {
            int s0 = (int)((t0 + k * each) * SR);
            double f = Hz(notes[k]);
            for (int j = 0; j < SR * 0.18 && s0 + j < N; j++)
            {
                double tt = j / (double)SR;
                sfx[s0 + j] += Math.Sin(2 * Math.PI * f * tt) * Math.Exp(-tt * 22) * amp * Math.Min(1, j / 20.0);
            }
        }
    }

    static void Tick(double t0, double amp) { NoiseHit(sfx, t0, 0.015, 300, 4000, amp); }
    static void Click(double t0, double amp) { NoiseHit(sfx, t0, 0.02, 250, 2500, amp); Chirp(t0, new[] { 88 }, 0.05, amp * 0.25); }
    static void Pop(double t0, double amp)
    {
        int s0 = (int)(t0 * SR);
        for (int j = 0; j < SR * 0.08 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            sfx[s0 + j] += Math.Sin(2 * Math.PI * (600 + 900 * Math.Exp(-tt * 60)) * tt) * Math.Exp(-tt * 45) * amp;
        }
    }

    // ---------------------------------------------------------------- soft effects
    // a marimba note on the effects track
    static void Mar(double t0, int midi, double amp) { Marimba(sfx, t0, Hz(midi), amp); }

    // a round low "pat": a sine falling from 130 to 70 Hz with a soft attack, no click
    static void SoftThump(double t0, double amp)
    {
        int s0 = (int)(t0 * SR); double ph = 0;
        for (int j = 0; j < SR * 0.3 && s0 + j < N; j++)
        {
            double tt = j / (double)SR;
            ph += 2 * Math.PI * (70 + 60 * Math.Exp(-tt * 25)) / SR;
            sfx[s0 + j] += Math.Sin(ph) * Math.Exp(-tt * 14) * Math.Min(1, tt / 0.006) * amp;
        }
    }

    // a gentle gliding "bloop"
    static void Bloop(double t0, double dur, double f0, double f1, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR); double ph = 0;
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double p = j / (double)len;
            ph += 2 * Math.PI * (f0 + (f1 - f0) * (1 - Math.Pow(1 - p, 2))) / SR;
            sfx[s0 + j] += Math.Sin(ph) * Math.Pow(Math.Sin(Math.PI * p), 1.5) * amp;
        }
    }

    // a soft, airy whoosh: filtered noise that never gets bright
    static void Air(double t0, double dur, bool up, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR);
        double lp = 0, lp2 = 0;
        for (int j = 0; j < len && s0 + j < N; j++)
        {
            double p = j / (double)len;
            double cut = up ? 250 + 1500 * p : 1750 - 1500 * p;
            double a = Math.Exp(-2 * Math.PI * cut / SR);
            lp = a * lp + (1 - a) * (rnd.NextDouble() * 2 - 1);
            lp2 = a * lp2 + (1 - a) * lp;
            sfx[s0 + j] += lp2 * Math.Pow(Math.Sin(Math.PI * p), 2) * amp * 3;
        }
    }

    // a little room: a few soft, darkened echoes
    static void Room(double[] buf, double wet)
    {
        var src = (double[])buf.Clone();
        foreach (var d in new[] { 0.043, 0.071, 0.109, 0.157 })
        {
            int n = (int)(d * SR); double lp = 0, g = wet * (0.2 / d) * 0.05;
            for (int i = n; i < buf.Length; i++) { lp = 0.7 * lp + 0.3 * src[i - n]; buf[i] += lp * g; }
        }
    }
    // ---------------------------------------------------------------- utilities
    static void Add(double[] dst, double[] src, double g) { for (int i = 0; i < N; i++) dst[i] += src[i] * g; }
    static void LowPass(double[] buf, double cut)
    {
        double a = Math.Exp(-2 * Math.PI * cut / SR), y = 0, y2 = 0;
        for (int i = 0; i < buf.Length; i++) { y = a * y + (1 - a) * buf[i]; y2 = a * y2 + (1 - a) * y; buf[i] = y2; }
    }
    static void Echo(double[] buf, double delay, double fb)
    {
        int d = (int)(delay * SR);
        for (int i = d; i < buf.Length; i++) buf[i] += buf[i - d] * fb;
    }
}
