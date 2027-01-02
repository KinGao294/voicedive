using System.Runtime.CompilerServices;
using VoiceDive;
using Xunit;

namespace Tests;

/// <summary>Made-up rooms with real recordings in them: what the PC says comes back to the microphone, late, from the walls as well, and the person talks at the same time.</summary>
public class CancellerTests
{
    static string Here([CallerFilePath] string f = "") => Path.Combine(Path.GetDirectoryName(f)!, "voices");
    static float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(Here(), f)); int at = 12; while (b[at] != 'd' || b[at + 1] != 'a') at += 8 + BitConverter.ToInt32(b, at + 4); return [.. Enumerable.Range(0, Math.Min(BitConverter.ToInt32(b, at + 4), b.Length - at - 8) / 2).Select(i => BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f)]; }
    static double Power(ReadOnlySpan<float> x) { double s = 1e-12; foreach (var v in x) s += v * v; return s / x.Length; }
    static double Decibel(double a, double b) => 10 * Math.Log10(a / b);

    /// <summary>How alike a sound is to what comes out one block later, whatever its loudness.</summary>
    static double Same(float[] x, float[] o, int from, int to) { double ab = 0, aa = 1e-12, bb = 1e-12; for (int i = from; i < to; i++) { ab += x[i] * o[i + Canceller.Hop]; aa += x[i] * x[i]; bb += o[i + Canceller.Hop] * o[i + Canceller.Hop]; } return ab / Math.Sqrt(aa * bb); }

    /// <summary>About twelve seconds of the PC talking without a break.</summary>
    static readonly Lazy<float[]> talk = new(() => { var l = new List<float>(); while (l.Count < 200_000) foreach (var f in Directory.GetFiles(Path.Combine(Here(), "zh"), "*.wav").Order()) { var w = Wav(f); var k = 0.1 / Math.Sqrt(Power(w)); l.AddRange(w.Select(v => (float)(v * k))); } return [.. l]; });
    /// <param name="ppm">how much faster the clock of the speaker runs</param>
    static float[] Echo(float[] far, int delay, double loud, double ppm = 0)
    {
        var r = new Random(3); var h = new float[2400]; h[0] = 1; for (int i = 30; i < h.Length; i++) h[i] = (float)((r.NextDouble() * 2 - 1) * 0.12 * Math.Exp(-i / 500.0));
        var s = Enumerable.Range(0, far.Length).Select(i => { var t = i * (1 + ppm * 1e-6); var k = (int)t; var f = (float)(t - k); return k + 1 < far.Length ? far[k] * (1 - f) + far[k + 1] * f : 0; }).ToArray();
        var o = new float[far.Length]; Parallel.For(delay, o.Length, n => { float v = 0; for (int k = 0; k < h.Length && n - delay - k >= 0; k++) v += h[k] * s[n - delay - k]; o[n] = (float)(v * loud); }); return o;
    }
    static float[] Run(Canceller c, float[] mic, float[] far, double ppm = 0, Func<int, bool>? arrives = null)
    {
        var o = new float[mic.Length]; int sent = 0;
        for (int i = 0; i + Canceller.Hop <= mic.Length; i += Canceller.Hop) { for (var now = Math.Min(far.Length, (int)((i + Canceller.Hop) * (1 + ppm * 1e-6))) / 160 * 160; sent < now; sent += 160) if (arrives?.Invoke(sent) != false) c.Play(far.AsSpan(sent, 160)); c.Process(mic.AsSpan(i, Canceller.Hop), o.AsSpan(i, Canceller.Hop)); }
        return o;
    }

    [Theory, InlineData(300, 0.5, 0), InlineData(900, 1.5, 0), InlineData(3600, 0.6, 0), InlineData(700, 0.6, 80), InlineData(700, 0.6, -120)]
    public void ItsOwnVoiceGoesAway(int delay, double loud, double ppm)
    {
        var far = talk.Value; var mic = Echo(far, delay, loud, ppm); var c = new Canceller(); var o = Run(c, mic, far, ppm); var late = mic.Length * 2 / 3; var less = Decibel(Power(mic.AsSpan(late)), Power(o.AsSpan(late)));
        Assert.True(less > (ppm == 0 ? 25 : 18), $"{less:0} dB less");   // with two clocks, a part of the time goes into finding out how far they run apart if (ppm != 0) Assert.InRange(c.Drift, ppm - 15, ppm + 15);
    }
    [Fact] public void ThePersonStays()
    {
        var far = talk.Value; var mic = Echo(far, 800, 0.8); var person = Wav("zh/write.wav"); var k = 0.07 / Math.Sqrt(Power(person)); int from = 130_000; var said = new float[mic.Length]; for (int i = 0; i < person.Length; i++) said[from + i] = (float)(person[i] * k);
        var o = Run(new(), [.. mic.Zip(said, (a, b) => a + b)], far); var same = Same(said, o, from, from + person.Length); Assert.True(same > 0.9, $"the same by {same * 100:0} %");
    }
    [Fact] public void NothingIsChangedWhileThePcIsQuiet()
    {
        var person = Wav("zh/question.wav"); var o = Run(new(), person, new float[person.Length]); for (int i = Canceller.Hop; i + Canceller.Hop < person.Length / Canceller.Hop * Canceller.Hop; i++) Assert.Equal(person[i - Canceller.Hop], o[i], 1e-3f);
        var alone = Run(new(), person, [], arrives: _ => false); Assert.True(Decibel(Power(alone), Power(person)) > -0.5);   // no speaker at all
    }
    /// <summary>With headphones on, what is played never reaches the microphone: there is nothing to take away, and as little as possible may be taken by mistake.</summary>
    [Theory, InlineData(0, 0.88), InlineData(100_000, 0.93)] public void HeadphonesDoNotHurt(int from, double least)
    {
        var far = talk.Value; var person = Wav("zh/question.wav"); var said = new float[far.Length]; person.CopyTo(said, from); var same = Same(said, Run(new(), said, far), from, from + person.Length); Assert.True(same > least, $"the same by {same * 100:0.0} %");
    }
    [Theory, InlineData("volume"), InlineData("quieter"), InlineData("moved"), InlineData("gap")]
    public void ItLearnsAnew(string what)
    {
        var far = talk.Value; int at = far.Length / 2; var mic = Echo(far, 800, 0.4); var other = what switch { "volume" => Echo(far, 800, 1.2), "quieter" => Echo(far, 800, 0.1), "moved" => Echo(far, 1900, 0.4), _ => mic }; for (int i = at; i < mic.Length; i++) mic[i] = other[i];
        var o = Run(new(), mic, far, arrives: i => what != "gap" || i < at || i >= at + 4800); int late = at + 64_000; Assert.True(Decibel(Power(mic.AsSpan(late)), Power(o.AsSpan(late))) > 20, $"{Decibel(Power(mic.AsSpan(late)), Power(o.AsSpan(late))):0} dB less");
    }
}
