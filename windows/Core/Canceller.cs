using System.Numerics;

namespace VoiceDive;

/// <summary>Takes what the PC itself plays out of what the microphone hears, so that the app does not listen to its own voice, and the person can talk over it.
/// It learns, and keeps learning, how the sound travels from the speaker through the room: a Kalman filter on blocks of the spectrum, which hardly moves while somebody talks over the speaker. 16 kHz, one channel.</summary>
public sealed class Canceller
{
    public const int Hop = 256; const int N = 2 * Hop, Bins = Hop + 1, Parts = 25;   // the sound may take 0.4 s from being played to its last echo, which is enough for a Bluetooth speaker
    const float Keep = 0.99f, Unknown = 0.1f;
    readonly float[] xr = new float[Parts * Bins], xi = new float[Parts * Bins], wr = new float[Parts * Bins], wi = new float[Parts * Bins], unsure = new float[Parts * Bins], near = new float[Bins]; int at, turn, wrong, awake, taught;
    readonly float[] played = new float[N], re = new float[N], im = new float[N], speaker = new float[Hop]; readonly Fft fft = new(N);
    double before = 1e-9, after = 1e-9, cross, most;
    /// <param name="drift">how far the two clocks run apart, if that is known from last time</param>
    public Canceller(double drift = 0) { rate = drift / 1e6; Array.Fill(unsure, Unknown); Array.Fill(gain, 1f); }
    /// <summary>Somebody turned the volume up, moved the PC, or a piece of sound went missing: what was learned no longer holds.</summary>
    void Forget() { Array.Clear(wr); Array.Clear(wi); Array.Fill(unsure, Unknown); wrong = taught = 0; cross = most = 0; }
    /// <summary>The energy of the last block before anything was taken out of it: words in the little that is left of it are likely the speaker's. An 80th of it once enough has been learned, because then only a person who is hardly audible, or the last trace of the speaker, is that quiet. 0 while the PC is quiet.</summary>
    public double Before { get; private set; }

    /// <summary>By how many dB the speaker has been turned down since this was last asked, for the log.</summary>
    public double Less { get { var l = 10 * Math.Log10(before / after); before = after = 1e-9; return l; } }

    void Process(ReadOnlySpan<float> mic, Span<float> o)
    {
        // The spectrum of what was played, newest block first.
        played.AsSpan(Hop).CopyTo(played); speaker.CopyTo(played, Hop); played.CopyTo(re, 0); Array.Clear(im); fft.Run(re, im, false);
        at = (at + Parts - 1) % Parts; re.AsSpan(0, Bins).CopyTo(xr.AsSpan(at * Bins)); im.AsSpan(0, Bins).CopyTo(xi.AsSpan(at * Bins));
        // What should arrive of it at the microphone.
        Span<float> yr = stackalloc float[Bins], yi = stackalloc float[Bins], doubt = stackalloc float[Bins]; yr.Clear(); yi.Clear(); doubt.Clear();
        for (int p = 0; p < Parts; p++)
        {
            int x = (at + p) % Parts * Bins, w = p * Bins;
            for (int k = 0; k < Bins; k++) { float a = xr[x + k], b = xi[x + k], c = wr[w + k], d = wi[w + k]; yr[k] += a * c - b * d; yi[k] += a * d + b * c; doubt[k] += unsure[w + k] * (a * a + b * b); }
        }
        Back(yr, yi); Span<float> e = stackalloc float[Hop], y = stackalloc float[Hop]; double heard = 1e-9, left = 1e-9, with = 0, own = 0;
        for (int i = 0; i < Hop; i++) { y[i] = re[Hop + i]; e[i] = mic[i] - y[i]; heard += mic[i] * mic[i]; left += e[i] * e[i]; with += e[i] * y[i]; own += y[i] * y[i]; }
        // What is left over, as a spectrum.
        Span<float> er = stackalloc float[Bins], ei = stackalloc float[Bins]; Ahead(e, er, ei); Ahead(y, yr, yi); Follow(er, ei, yr, yi);
        for (int k = 0; k < Bins; k++) near[k] = 0.8f * near[k] + 0.2f * (er[k] * er[k] + ei[k] * ei[k]);
        // Learn from it: fast where the way of the sound is still unknown, hardly at all where somebody speaks. And not from a speaker that is quiet: Windows lets it hiss too softly to be heard, and what was learned would fade away.
        double now = 0; foreach (var v in speaker) now += v * v; awake = now > Hop * 1e-7 ? Parts : awake - 1; if (awake == Parts) taught++; Before = awake <= 0 ? 0 : taught < Rate * 4 / Hop ? heard : heard / 80;
        for (int p = 0; p < Parts && awake > 0; p++)
        {
            int x = (at + p) % Parts * Bins, w = p * Bins;
            for (int k = 0; k < Bins; k++)
            {
                float a = xr[x + k], b = xi[x + k], mu = unsure[w + k] / (0.5f * doubt[k] + near[k] + 1e-6f);
                wr[w + k] += mu * (a * er[k] + b * ei[k]); wi[w + k] += mu * (a * ei[k] - b * er[k]);
                unsure[w + k] = Keep * Keep * Math.Max(0, 1 - 0.5f * mu * (a * a + b * b)) * unsure[w + k] + (1 - Keep * Keep) * (wr[w + k] * wr[w + k] + wi[w + k] * wi[w + k]) + 1e-9f;
            }
            if ((turn + p) % 4 == 0) { Back(wr.AsSpan(w, Bins), wi.AsSpan(w, Bins)); Array.Clear(re, Hop, Hop); Array.Clear(im); fft.Run(re, im, false); re.AsSpan(0, Bins).CopyTo(wr.AsSpan(w)); im.AsSpan(0, Bins).CopyTo(wi.AsSpan(w)); }
        }
        turn++; if (left > heard) mic.CopyTo(e);   // it would only add something: better leave this piece alone
        cross = 0.95 * cross + with; most = 0.95 * most + own; wrong = -cross > 0.6 * most && most > 1e-2 ? wrong + 1 : 0; if (wrong > 6) Forget();   // what is left over is the expected sound itself, turned round: it is not there any more
        Quieten(e, y, o);
    }

    readonly float[] olde = new float[Hop], oldy = new float[Hop], tail = new float[Hop], gain = new float[Bins], pe = new float[Bins], py = new float[Bins], cr = new float[Bins], ci = new float[Bins];
    static readonly float[] window = [.. Enumerable.Range(0, N).Select(i => (float)Math.Sin(Math.PI * (i + 0.5) / N))];
    /// <summary>No filter is perfect: turns down what still sounds like the speaker.</summary>
    void Quieten(ReadOnlySpan<float> e, ReadOnlySpan<float> y, Span<float> o)
    {
        // Two real signals in one transform.
        for (int i = 0; i < Hop; i++) { re[i] = olde[i] * window[i]; re[Hop + i] = e[i] * window[Hop + i]; im[i] = oldy[i] * window[i]; im[Hop + i] = y[i] * window[Hop + i]; }
        e.CopyTo(olde); y.CopyTo(oldy); fft.Run(re, im, false); Span<float> er = stackalloc float[Bins], ei = stackalloc float[Bins];
        for (int k = 0; k < Bins; k++)
        {
            int m = (N - k) % N; float a = (re[k] + re[m]) / 2, b = (im[k] - im[m]) / 2, c = (im[k] + im[m]) / 2, d = (re[m] - re[k]) / 2; const float s = 0.7f;
            pe[k] = s * pe[k] + (1 - s) * (a * a + b * b); py[k] = s * py[k] + (1 - s) * (c * c + d * d); cr[k] = s * cr[k] + (1 - s) * (a * c + b * d); ci[k] = s * ci[k] + (1 - s) * (b * c - a * d);
            var alike = (cr[k] * cr[k] + ci[k] * ci[k]) / (pe[k] * py[k] + 1e-12f);   // 1 when what is left is nothing but the speaker
            var more = py[k] / (pe[k] + 1e-12f); alike = Math.Max(0, (alike - 0.2f) / 0.8f);   // two sounds that have nothing to do with each other are alike by a fifth over so short a time
            var g = Math.Clamp(1 - Math.Min(alike, more) - 0.06f * more, 0.03f, 1); gain[k] = g < gain[k] ? g : 0.5f * gain[k] + 0.5f * g; er[k] = a * gain[k]; ei[k] = b * gain[k];
            if (py[k] > 1e-4f) { before += py[k]; after += gain[k] * gain[k] * Math.Min(pe[k], py[k]); }
        }
        Back(er, ei); for (int i = 0; i < Hop; i++) { o[i] = tail[i] + re[i] * window[i]; tail[i] = re[Hop + i] * window[Hop + i]; }
    }

    // MARK: two clocks

    const int Rate = 16000, Ring = 32768, Taps = 16, Steps = 128;
    const int Lead = Rate / 50, Patience = Rate * 6 / 100;   // the speaker is read a little ahead, because no clock is exact and an echo cannot come before its sound; and a piece that is late is waited for, but not for long
    readonly float[] ring = new float[Ring], ears = new float[Ring], mic = new float[Hop]; long wrote, got, done, alive = -Ring; (long N, double At) sound, ear; double reads = -1, rate; int off; static readonly float[] between = Between();
    /// <summary>How much faster the clock of the speaker runs than that of the microphone, in parts per million.</summary>
    public double Drift => rate * 1e6;
    /// <summary>What the PC is playing, in pieces of any size, as it comes.</summary><param name="at">the moment of its first sample, in seconds</param>
    public void Play(ReadOnlySpan<float> s, double at) { sound = (wrote, at); alive = got; foreach (var x in s) ring[(int)(wrote++ & (Ring - 1))] = x; }
    /// <summary>What the microphone heard, in pieces of any size, as it comes.</summary><param name="at">the moment of its first sample, by the same clock</param>
    public void Hear(ReadOnlySpan<float> s, double at) { ear = (got, at); foreach (var x in s) ears[(int)(got++ & (Ring - 1))] = x; }
    /// <summary>The next block of Hop samples without what the PC played, if there is one yet. It is one block older than what went into it.</summary>
    public bool Next(Span<float> o)
    {
        if (got - done < Hop) return false;
        // The two sounds arrive in any order, and the speaker often after its own echo. What belongs together is told by the time that each piece carries.
        var gone = got - alive > Rate / 4; var due = sound.N + (ear.At + (double)(done - ear.N) / Rate - sound.At) * Rate + Lead;
        if (!gone)
        {
            if (reads < 0) Place(due);
            if (wrote < reads + Hop * (1 + rate) + Taps / 2 && got - done < Hop + Patience) return false;
            off = Math.Abs(reads - due) > Lead ? off + 1 : 0; if (off > 16 || Math.Abs(reads - due) > Ring / 4) Place(due);   // sound went missing on one of the two sides
        }
        for (int i = 0; i < Hop; i++) mic[i] = ears[(int)(done + i & (Ring - 1))]; done += Hop; if (gone) { Array.Clear(speaker); reads = -1; } else Take(speaker); Process(mic, o); return true;
    }
    void Place(double due) { reads = Math.Max(0, Math.Round(due)); off = 0; Forget(); }
    void Take(Span<float> o)
    {
        for (int i = 0; i < Hop; i++)
        {
            var p = reads + i * (1 + rate); var k = (long)Math.Floor(p); var f = (p - k) * Steps; int s = (int)f; var g = (float)(f - s); float v = 0;
            for (int t = 0; t < Taps; t++) { var j = k + t - (Taps / 2 - 1); if (j < 0 || j >= wrote) continue; var c = between[s * Taps + t]; v += ring[(int)(j & (Ring - 1))] * (c + g * (between[Math.Min(Steps, s + 1) * Taps + t] - c)); }
            o[i] = v;
        }
        reads += Hop * (1 + rate);
    }
    /// <summary>The values between two samples, for every 128th of the way.</summary>
    static float[] Between()
    {
        var t = new float[(Steps + 1) * Taps];
        for (int s = 0; s <= Steps; s++)
        {
            float sum = 0; for (int i = 0; i < Taps; i++) { double x = i - (Taps / 2 - 1) - (double)s / Steps; sum += t[s * Taps + i] = Math.Abs(x) >= Taps / 2 ? 0 : (float)((Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x)) * (0.5 + 0.5 * Math.Cos(Math.PI * x / (Taps / 2)))); }
            for (int i = 0; i < Taps; i++) t[s * Taps + i] /= sum;
        }
        return t;
    }
    readonly float[] lr = new float[Bins], li = new float[Bins], lm = new float[Bins], ly = new float[Bins];
    /// <summary>Speaker and microphone are often two devices, and no two clocks run alike: one part in ten thousand is enough to blur within a second what was learned.
    /// When what was expected keeps coming a little early or late, the speaker is read a little faster or slower.</summary>
    void Follow(ReadOnlySpan<float> er, ReadOnlySpan<float> ei, ReadOnlySpan<float> yr, ReadOnlySpan<float> yi)
    {
        double top = 0, all = 0, loud = 0; const float s = 0.9f;
        for (int k = 4; k < 200; k++)
        {
            float a = er[k] + yr[k], b = ei[k] + yi[k], q = yr[k] * yr[k] + yi[k] * yi[k]; loud += q;
            lr[k] = s * lr[k] + (1 - s) * (a * yr[k] + b * yi[k]); li[k] = s * li[k] + (1 - s) * (b * yr[k] - a * yi[k]); lm[k] = s * lm[k] + (1 - s) * (a * a + b * b); ly[k] = s * ly[k] + (1 - s) * q;
            var alike = (lr[k] * lr[k] + li[k] * li[k]) / (lm[k] * ly[k] + 1e-9); var late = Math.Atan2(li[k], lr[k]); if (alike > 0.3 && Math.Abs(late) < 1.5) { top += alike * k * late; all += alike * k * k; }
        }
        if (loud > 1 && all > 1e5) rate = Math.Clamp(rate + 2e-4 / Hop * top / all * N / (2 * Math.PI), -5e-4, 5e-4);   // otherwise nothing is playing, or not enough is known
    }

    /// <summary>The spectrum of one block, with silence in front of it.</summary>
    void Ahead(ReadOnlySpan<float> s, Span<float> r, Span<float> i) { Array.Clear(re, 0, Hop); Array.Clear(im); s.CopyTo(re.AsSpan(Hop)); fft.Run(re, im, false); re.AsSpan(0, Bins).CopyTo(r); im.AsSpan(0, Bins).CopyTo(i); }
    /// <summary>From half a spectrum to the sound, in re.</summary>
    void Back(ReadOnlySpan<float> r, ReadOnlySpan<float> i) { r.CopyTo(re); i.CopyTo(im); im[0] = im[Hop] = 0; for (int k = 1; k < Hop; k++) { re[N - k] = re[k]; im[N - k] = -im[k]; } fft.Run(re, im, true); }
}

/// <summary>The fast Fourier transform for a power of two, in place.</summary>
sealed class Fft
{
    readonly int n; readonly int[] to; readonly float[] c, s;
    public Fft(int n)
    {
        this.n = n; int bits = BitOperations.Log2((uint)n); to = new int[n]; for (int i = 0; i < n; i++) for (int b = 0; b < bits; b++) to[i] |= (i >> b & 1) << (bits - 1 - b);
        c = [.. Enumerable.Range(0, n / 2).Select(i => (float)Math.Cos(2 * Math.PI * i / n))]; s = [.. Enumerable.Range(0, n / 2).Select(i => (float)Math.Sin(2 * Math.PI * i / n))];
    }
    public void Run(float[] re, float[] im, bool back)
    {
        for (int i = 0; i < n; i++) if (to[i] > i) { (re[i], re[to[i]]) = (re[to[i]], re[i]); (im[i], im[to[i]]) = (im[to[i]], im[i]); }
        for (int len = 2; len <= n; len <<= 1)
        {
            int h = len / 2, step = n / len;
            for (int i = 0; i < n; i += len) for (int k = 0; k < h; k++) { float wr = c[k * step], wi = back ? s[k * step] : -s[k * step]; int a = i + k, b = a + h; float r = re[b] * wr - im[b] * wi, j = re[b] * wi + im[b] * wr; re[b] = re[a] - r; im[b] = im[a] - j; re[a] += r; im[a] += j; }
        }
        if (back) { var f = 1f / n; for (int i = 0; i < n; i++) { re[i] *= f; im[i] *= f; } }
    }
}
