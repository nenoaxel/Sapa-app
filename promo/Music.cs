// Original soundtrack for the Sapa promo: 120 BPM, A minor (Am - F - C - G), 55 seconds.
// Pure synthesis, no samples: pad, plucky arpeggio with echo, bass, kick, clap, hats, risers.
//   Music.exe out.wav
using System;
using System.IO;

static class Music
{
    const int SR = 44100;
    const double Len = 55.0, Beat = 0.5, Bar = 2.0;
    static readonly Random rnd = new Random(3);

    static double Hz(double midi) { return 440 * Math.Pow(2, (midi - 69) / 12.0); }

    // chords per bar (MIDI notes): Am, F, C, G
    static readonly int[][] Chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 55, 59, 62 } };
    static readonly int[] Roots = { 45, 41, 48, 43 };

    static int Main(string[] args)
    {
        int n = (int)(SR * Len);
        var pad = new double[n]; var arp = new double[n]; var bass = new double[n];
        var kick = new double[n]; var clap = new double[n]; var hat = new double[n]; var fx = new double[n];
        var duck = new double[n];
        for (int i = 0; i < n; i++) duck[i] = 1;

        Func<double, bool> drums = t => (t >= 4 && t < 46) || (t >= 50 && t < 50.05);

        // ---- kick + sidechain ducking
        for (double t = 4; t < Len; t += Beat)
        {
            if (!drums(t)) continue;
            int s0 = (int)(t * SR);
            double ph = 0;
            for (int j = 0; j < SR * 0.45 && s0 + j < n; j++)
            {
                double tt = j / (double)SR;
                double f = 48 + 110 * Math.Exp(-tt * 28);
                ph += 2 * Math.PI * f / SR;
                kick[s0 + j] += Math.Sin(ph) * Math.Exp(-tt * 7) + (j < 60 ? 0.3 * (rnd.NextDouble() - 0.5) : 0);
                duck[s0 + j] = Math.Min(duck[s0 + j], 1 - 0.65 * Math.Exp(-tt * 9));
            }
        }
        // the final hit at 50 s rings longer
        // ---- clap on beats 2 and 4 (from 8 s), hats on the off-beats
        for (double t = 8; t < 46; t += Beat)
        {
            int beatInBar = (int)Math.Round((t % Bar) / Beat);
            if (beatInBar == 1 || beatInBar == 3) Noise(clap, t, 0.18, 22, 1200, 0.9);
        }
        for (double t = 4.25; t < 46; t += Beat) Noise(hat, t, 0.05, 70, 7000, 0.35);
        for (double t = 20.125; t < 46; t += Beat) Noise(hat, t, 0.03, 90, 8000, 0.15);   // extra shuffle later on

        // ---- crashes and risers (section changes)
        foreach (var t in new[] { 4.0, 20.0, 34.0, 50.0 }) Noise(fx, t, 2.2, 2.2, 5000, 0.35);
        foreach (var t in new[] { 2.0, 44.0, 48.0 }) Riser(fx, t, 2.0);

        // ---- pad: detuned saws per chord tone, slow attack, one bar per chord
        for (double t = 0; t < Len; t += Bar)
        {
            int c = (int)(t / Bar) % 4;
            if (t >= 50) c = 0;   // ending sits on A minor
            double dur = t >= 50 ? Len - t : Bar + 0.3;
            foreach (int note in Chords[c])
                for (int d = -1; d <= 1; d++)
                    Tone(pad, t, dur, Hz(note + 12) * Math.Pow(2, d * 7 / 1200.0), 0.28, 0.4, Saw, 0.09);
        }
        LowPass(pad, 1400);

        // ---- arpeggio: 16ths over chord tones, two octaves, echo
        int[] pattern = { 0, 1, 2, 3, 2, 1, 3, 4 };
        int step = 0;
        for (double t = 0; t < Len - 0.1; t += Beat / 4, step++)
        {
            if (t >= 50 && t < 51) continue;
            int c = (int)(t / Bar) % 4;
            var ch = Chords[c];
            int idx = pattern[step % 8];
            int note = ch[idx % 3] + 12 * (1 + idx / 3);
            double vel = t < 8 ? 0.35 : t >= 46 && t < 50 ? 0.45 : 0.55;
            if (step % 4 == 0) vel *= 1.2;
            Tone(arp, t, 0.22, Hz(note), 0.003, 0.004, Triangle, vel * 0.22, 9);
        }
        Echo(arp, 0.375, 0.35);

        // ---- bass: off-beat 8ths on the root (from 4 s)
        for (double t = 4.25; t < 46; t += Beat)
        {
            int c = (int)(t / Bar) % 4;
            Tone(bass, t, 0.22, Hz(Roots[c]), 0.005, 0.06, Saw, 0.35);
        }
        Tone(bass, 50, 3, Hz(45), 0.005, 1.5, Saw, 0.4);
        LowPass(bass, 420);

        // ---- mix: drums, ducked music, fade in/out
        var left = new double[n]; var right = new double[n];
        int haas = (int)(0.012 * SR);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)SR;
            double fade = Math.Min(1, t / 0.6) * Math.Min(1, (Len - t) / 3.0);
            double music = (pad[i] * 0.55 + bass[i] * 0.9) * duck[i];
            double padR = (i >= haas ? pad[i - haas] * 0.55 : 0) * duck[i];
            double dr = kick[i] * 0.95 + clap[i] * 0.4 + hat[i] * 0.5 + fx[i] * 0.45;
            left[i] = (music + arp[i] * 0.9 + dr) * fade;
            right[i] = (padR + bass[i] * 0.9 * duck[i] + (i >= haas / 2 ? arp[i - haas / 2] : 0) * 0.9 + dr) * fade;
        }
        double peak = 0;
        for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
        double g = 0.92 / peak * 1.25;
        using (var w = new BinaryWriter(File.Create(args.Length > 0 ? args[0] : "music.wav")))
        {
            int bytes = n * 4;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16);
            w.Write((short)1); w.Write((short)2); w.Write(SR); w.Write(SR * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            for (int i = 0; i < n; i++)
            {
                w.Write((short)(Math.Tanh(left[i] * g) * 32000));    // gentle soft clip
                w.Write((short)(Math.Tanh(right[i] * g) * 32000));
            }
        }
        return 0;
    }

    static double Saw(double ph) { return 2 * (ph - Math.Floor(ph + 0.5)); }
    static double Triangle(double ph) { return 1 - 4 * Math.Abs(ph - Math.Floor(ph + 0.5)); }

    // adds a note: attack, hold for dur, release; decay>0 gives a plucky exponential fall
    static void Tone(double[] buf, double t0, double dur, double f, double atk, double rel, Func<double, double> wave, double amp, double decay = 0)
    {
        int s0 = (int)(t0 * SR), len = (int)((dur + rel) * SR);
        double ph = rnd.NextDouble();
        for (int j = 0; j < len && s0 + j < buf.Length; j++)
        {
            double tt = j / (double)SR;
            double env = tt < atk ? tt / atk : tt < dur ? 1 : Math.Max(0, 1 - (tt - dur) / rel);
            if (decay > 0) env *= Math.Exp(-tt * decay);
            ph += f / SR;
            buf[s0 + j] += wave(ph) * env * amp;
        }
    }

    // filtered noise burst (high-passed above ~hp Hz), exponential decay
    static void Noise(double[] buf, double t0, double dur, double decay, double hp, double amp)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR);
        double a = Math.Exp(-2 * Math.PI * hp / SR), lp = 0;
        for (int j = 0; j < len && s0 + j < buf.Length; j++)
        {
            double x = rnd.NextDouble() * 2 - 1;
            lp = a * lp + (1 - a) * x;
            buf[s0 + j] += (x - lp) * Math.Exp(-j / (double)SR * decay) * amp;
        }
    }

    // white noise sweeping up in brightness and volume, ending on the downbeat
    static void Riser(double[] buf, double t0, double dur)
    {
        int s0 = (int)(t0 * SR), len = (int)(dur * SR);
        double lp = 0;
        for (int j = 0; j < len && s0 + j < buf.Length; j++)
        {
            double p = j / (double)len;
            double cut = 300 + 9000 * p * p;
            double a = Math.Exp(-2 * Math.PI * cut / SR);
            lp = a * lp + (1 - a) * (rnd.NextDouble() * 2 - 1);
            buf[s0 + j] += lp * p * p * 0.5;
        }
    }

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
