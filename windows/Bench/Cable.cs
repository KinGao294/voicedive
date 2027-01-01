namespace VoiceDive;

/// <summary>Windows can “improve” what a microphone hears, which helps people and harms the speech model. This shows what each way of listening does to a recording.</summary>
static class Cable
{
    static readonly (string Name, int Category, int Options)[] Ways = [("for speech", 9, 0), ("for nothing in particular", 0, 0), ("raw", 0, 1), ("for calls", 3, 0), ("for voice typing", 14, 0)];
    public static async Task<int> Run(string[] a)
    {
        var m = Recogniser.In(a[0]); Directory.CreateDirectory(a[1]); Log.Aloud = false;
        foreach (var (name, category, options) in Ways)
        {
            Console.WriteLine($"== {name}");
            foreach (var f in a[2..])
            {
                var played = Recording.Read(f); var heard = new List<float>(); var mic = new Microphone(category, options);
                try { mic.Start(s => { lock (heard) heard.AddRange(s); }); } catch (HearingException e) { Console.WriteLine("   " + e.Message); break; }
                await Task.Delay(300); Drive.PlaySound(f, 0, 0x20000); await Task.Delay(700); mic.Stop(); float[] h; lock (heard) h = [.. heard];
                var b = new byte[h.Length * 2]; for (int i = 0; i < h.Length; i++) BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)Math.Clamp(h[i] * 32767, -32768, 32767)); File.WriteAllBytes(Path.Combine(a[1], $"{category}-{options}-{Path.GetFileNameWithoutExtension(f)}.raw"), b);
                using var s = m.Listen(null); for (int i = 0; i + 320 <= h.Length; i += 320) { s.AcceptWaveform(16000, h[i..(i + 320)]); m.Read(s); } s.AcceptWaveform(16000, new float[12800]); s.InputFinished(); var (same, spread) = Compare(played, h);
                Console.WriteLine($"   {Path.GetFileNameWithoutExtension(f),-14} the same by {same * 100:0} %, loudness off by {spread:0.0} dB: {m.Read(s)}");
            }
        }
        return 0;
    }
    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var x = System.Runtime.InteropServices.MemoryMarshal.Cast<float, System.Numerics.Vector<float>>(a); var y = System.Runtime.InteropServices.MemoryMarshal.Cast<float, System.Numerics.Vector<float>>(b); var s = System.Numerics.Vector<float>.Zero;
        for (int i = 0; i < x.Length && i < y.Length; i++) s += x[i] * y[i]; return System.Numerics.Vector.Sum(s);
    }
    /// <summary>How alike two sounds are once one is moved to where it fits best, and how unevenly the loudness was changed.</summary>
    static (double Same, double Spread) Compare(float[] p, float[] h)
    {
        int best = 0; double most = double.MinValue; var lags = Math.Max(1, h.Length - p.Length);
        Parallel.For(0, lags, k => { double s = Dot(p, h.AsSpan(k, p.Length)); lock (Ways) if (s > most) { most = s; best = k; } });
        var q = h.AsSpan(best, Math.Min(p.Length, h.Length - best)); double pp = 1e-9, hh = 1e-9; var l = new List<double>(); for (int i = 0; i < q.Length; i++) { pp += p[i] * p[i]; hh += q[i] * q[i]; }
        for (int i = 0; i + 960 <= q.Length; i += 960) { double x = 0, y = 1e-9; for (int k = i; k < i + 960; k++) { x += p[k] * p[k]; y += q[k] * q[k]; } if (Math.Sqrt(x / 960) > 0.01) l.Add(10 * Math.Log10(y / x)); }
        var mean = l.Count == 0 ? 0 : l.Average(); return (most / Math.Sqrt(pp * hh), l.Count == 0 ? 0 : Math.Sqrt(l.Average(x => (x - mean) * (x - mean))));
    }
}
