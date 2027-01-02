using System.Runtime.CompilerServices;
using VoiceDive;
using Xunit;

namespace Tests;

[CollectionDefinition("heavy", DisableParallelization = true)] public class Heavy;   // other tests watch the clock

/// <summary>Made-up rooms with real recordings in them: what the PC says comes back to the microphone, late, from the walls as well, and the person talks at the same time.</summary>
[Collection("heavy")]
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
    /// <summary>As the pieces come on a real PC: what the speaker plays is told later than what the microphone heard at the same time, and never evenly.</summary>
    static float[] Run(Canceller c, float[] mic, float[] far, double ppm = 0, Func<int, bool>? arrives = null, double late = 0.018)
    {
        var o = new List<float>(); var b = new float[Canceller.Hop]; var r = new Random(5); int sent = 0; double rate = 16000 * (1 + ppm * 1e-6), wait = late;
        for (int i = 0; i + 160 <= mic.Length; i += 160)
        {
            for (; sent + 160 <= far.Length && (sent + 160) / rate + wait <= (i + 160) / 16000.0; sent += 160, wait = late + r.NextDouble() * 0.01) if (arrives?.Invoke(sent) != false) c.Play(far.AsSpan(sent, 160), 100 + sent / rate + r.NextDouble() * 0.001);
            c.Hear(mic.AsSpan(i, 160), 100 + i / 16000.0 + r.NextDouble() * 0.001); while (c.Next(b)) o.AddRange(b);
        }
        while (o.Count < mic.Length + Canceller.Hop) o.Add(0); return [.. o];
    }

    [Theory, InlineData(0, 1, 0), InlineData(300, 0.5, 0), InlineData(900, 1.5, 0), InlineData(3600, 0.6, 0), InlineData(700, 0.6, 80), InlineData(700, 0.6, -120)]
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
        var person = Wav("zh/question.wav"); var o = Run(new(), person, new float[person.Length]); for (int i = Canceller.Hop; i < person.Length - 1600; i++) Assert.Equal(person[i - Canceller.Hop], o[i], 1e-3f);
        var alone = Run(new(), person, [], arrives: _ => false); Assert.True(Decibel(Power(alone), Power(person)) > -0.5);   // no speaker at all
    }
    /// <summary>With headphones on, what is played never reaches the microphone: there is nothing to take away, and as little as possible may be taken by mistake.</summary>
    [Theory, InlineData(0, 0.88), InlineData(100_000, 0.93)] public void HeadphonesDoNotHurt(int from, double least)
    {
        var far = talk.Value; var person = Wav("zh/question.wav"); var said = new float[far.Length]; person.CopyTo(said, from); var same = Same(said, Run(new(), said, far), from, from + person.Length); Assert.True(same > least, $"the same by {same * 100:0.0} %");
    }
    /// <summary>It tells how loud everything was, so that the little it leaves is not taken for a person; much less once it has learned, because then a person may be softer than the speaker.</summary>
    [Fact] public void ItTellsHowLoudItWas()
    {
        var far = talk.Value; var mic = Echo(far, 500, 0.5); var c = new Canceller(); Run(c, mic[..16_000], far[..16_000]); var early = c.Before; c = new(); Run(c, mic[..128_000], far[..128_000]);
        var loud = Power(mic.AsSpan(128_000 - 1024, 1024)) * Canceller.Hop; Assert.True(early > 0); Assert.InRange(c.Before, loud / 800, loud / 8);
        c = new(); Run(c, Wav("zh/question.wav"), new float[200_000]); Assert.Equal(0, c.Before);
    }
    /// <summary>Really happened, and was answered: of "I am only a stand-in" one piece in thirty was still as loud as a voice, and the speech model made 为什么 of the rest.</summary>
    [Fact] public void TheLastTraceOfTheSpeakerIsNobody()
    {
        static Piece At(int i, double rms, double before, bool sure) => new(i * 0.02, rms > 0.0015, 320 * rms * rms, 320 * before * before / (sure ? 80 : 1));
        Piece[] trace = [.. Enumerable.Range(0, 50).Select(i => At(i, i == 20 ? 0.0019 : 0.0005, 0.1, true))]; Assert.True(Piece.Loudly(trace, 0, 1)); Assert.True(Piece.Share(trace, 0, 1) < 0.08);
        Piece[] person = [.. Enumerable.Range(0, 50).Select(i => At(i, i > 15 ? 0.015 : 0.0005, 0.1, true))]; Assert.True(Piece.Share(person, 0, 1) > 0.35);   // 16 dB softer than the speaker
        Piece[] alone = [.. Enumerable.Range(0, 50).Select(i => At(i, 0.0005, 0, true))]; Assert.False(Piece.Loudly(alone, 0, 1)); Assert.Equal(1, Piece.Share(alone, 0, 1)); Assert.Equal(1, Piece.Share([], 0, 1));   // a whisper while the PC is quiet
        Assert.All(trace, p => Assert.True(p.Ours)); Assert.All(person.Skip(16), p => Assert.False(p.Ours)); Assert.All(alone, p => Assert.False(p.Ours));
        (float[] Sound, bool Ours)[] before = [.. Enumerable.Range(0, 20).Select(i => (new[] { 1f }, i != 3))]; Assert.Equal([0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1], Ear.Opening(before).Select(x => x[0]));
        Piece[] ears = [.. Enumerable.Range(0, 50).Select(i => At(i, 0.0005, 0.0006, true))]; Assert.False(Piece.Loudly(ears, 0, 1));   // headphones
    }
    /// <summary>A reply, a minute without one, and the next. Windows lets the speaker hiss by one step in between, and learning from that is how everything was forgotten on a real PC.</summary>
    [Fact] public void ItRemembersThroughThePauses()
    {
        var r = new Random(7); var far = new float[1_120_000]; talk.Value.AsSpan(0, 64_000).CopyTo(far); talk.Value.AsSpan(64_000, 48_000).CopyTo(far.AsSpan(1_040_000)); for (int i = 0; i < far.Length; i++) far[i] += (r.Next(3) - 1) / 32768f;
        var mic = Echo(far, 200, 0.5); for (int i = 0; i < mic.Length; i++) mic[i] += (r.Next(3) - 1) / 32768f; var o = Run(new(), mic, far); var less = Decibel(Power(mic.AsSpan(1_040_000, 48_000)), Power(o.AsSpan(1_040_000, 48_000))); Assert.True(less > 20, $"{less:0} dB less");
    }
    [Theory, InlineData("volume"), InlineData("quieter"), InlineData("moved"), InlineData("gap")]
    public void ItLearnsAnew(string what)
    {
        var far = talk.Value; int at = far.Length / 2; var mic = Echo(far, 800, 0.4); var other = what switch { "volume" => Echo(far, 800, 1.2), "quieter" => Echo(far, 800, 0.1), "moved" => Echo(far, 1900, 0.4), _ => mic }; for (int i = at; i < mic.Length; i++) mic[i] = other[i];
        var o = Run(new(), mic, far, arrives: i => what != "gap" || i < at || i >= at + 4800); int late = at + 64_000; Assert.True(Decibel(Power(mic.AsSpan(late)), Power(o.AsSpan(late))) > 20, $"{Decibel(Power(mic.AsSpan(late)), Power(o.AsSpan(late))):0} dB less");
    }
}
