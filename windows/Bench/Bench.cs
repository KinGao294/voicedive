using System.Diagnostics;
using VoiceDive;

// Tools for working on the app: none of this is in the app itself.
//   vocabulary <model folder>                        writes the word-piece list that the recogniser needs
//   hear [-q <decibels>] <model folder> <wav>...     plays recordings through the recogniser in real time and tells when the words arrived
//   rehearse [-en] <sentence>...                     runs sentences against a made-up screen with the real models; the key comes on the standard input
//   drive <app> <recordings> <pictures> [zh]         speaks to the app on a real Windows desktop and checks what it does, with made-up models
//   cable <model> <folder> <wav>...                  plays recordings to a microphone that hears the speaker, and tells how each way of listening changes them
//   setup <app> <pictures>                           goes through the first pages with a made-up key
//   display <width> <height> <percent>               another size and enlargement for the screen
//   welcome <app> <pictures>                         opens the app for the first time and takes pictures of its first pages
switch (args.FirstOrDefault())
{
    case "vocabulary": Recogniser.WriteVocabulary(args[1]); return 0;
    case "hear": return await Hear.Run([.. args.Skip(1)]);
    case "rehearse": var en = args.ElementAtOrDefault(1) == "-en"; Lang.Current = en ? Tongue.En : Tongue.Zh; return Rehearse.Run(args[(en ? 2 : 1)..], Console.ReadLine());
    case "welcome": return await Drive.Welcome(args[1], args[2]);
    case "display": return Drive.Display(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
    case "dpi": return Drive.Dpi();
    case "cable": return await Cable.Run([.. args.Skip(1)]);
    case "setup": return await Drive.SetUp(args[1], args[2]);
    case "drive": return await Drive.Run([.. args.Skip(1)]);
    default: Console.Error.WriteLine("vocabulary | hear | rehearse | drive | welcome"); return 2;
}

/// <summary>A recording in place of a microphone: 16 kHz mono, 20 ms at a time, in real time.</summary>
sealed class Recording(string file, double quieter = 0) : IMicrophone
{
    volatile bool on; public double Seconds;
    public static float[] Read(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file)); r.ReadBytes(12); int rate = 0, channels = 1, bits = 16; byte[] data = [];
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length) { var id = new string(r.ReadChars(4)); var n = r.ReadInt32(); if (id == "fmt ") { var b = r.ReadBytes(n); channels = BitConverter.ToInt16(b, 2); rate = BitConverter.ToInt32(b, 4); bits = BitConverter.ToInt16(b, 14); } else if (id == "data") { data = r.ReadBytes(n); break; } else r.ReadBytes(n); }
        if (bits != 16) throw new InvalidDataException($"{bits} bits"); var x = new float[data.Length / 2 / channels];
        for (int i = 0; i < x.Length; i++) { float s = 0; for (int c = 0; c < channels; c++) s += BitConverter.ToInt16(data, (i * channels + c) * 2); x[i] = s / channels / 32768; }
        if (rate == 16000) return x;
        // Enough for a test: every new sample is the mean of the old ones it covers, or lies between two of them.
        var o = new float[(int)((long)x.Length * 16000 / rate)]; double k = rate / 16000.0;
        for (int i = 0; i < o.Length; i++) { double a = i * k, b = a + k; if (k > 1) { double s = 0, w = 0; for (int j = (int)a; j < b && j < x.Length; j++) { var h = Math.Min(j + 1, b) - Math.Max(j, a); s += x[j] * h; w += h; } o[i] = (float)(s / Math.Max(w, 1e-9)); } else { int j = (int)a; o[i] = (float)(x[j] + (a - j) * ((j + 1 < x.Length ? x[j + 1] : x[j]) - x[j])); } }
        return o;
    }
    public void Start(Action<float[]> frame)
    {
        on = true; var x = Read(file); var g = (float)Math.Pow(10, -quieter / 20); var rng = new Random(0); float N() => (float)((rng.NextDouble() + rng.NextDouble() - 1) * 6e-4);
        float[] all = [.. Enumerable.Range(0, 6400).Select(_ => N()), .. x.Select(v => v * g + N()), .. Enumerable.Range(0, 24000).Select(_ => N())]; Seconds = all.Length / 16000.0;
        new Thread(() => { var t0 = Clock.Now; for (int i = 0; on && i + 320 <= all.Length; i += 320) { var wait = t0 + (i + 320) / 16000.0 - Clock.Now; if (wait > 0) Thread.Sleep((int)(wait * 1000)); frame(all[i..(i + 320)]); } }) { IsBackground = true }.Start();
    }
    public void Stop() => on = false;
}

static class Hear
{
    public static async Task<int> Run(string[] a)
    {
        double quieter = 0; if (a[0] == "-q") { quieter = double.Parse(a[1]); a = a[2..]; }
        var folder = a[0]; var m = Recogniser.In(folder); Log.Aloud = false; var lags = new List<double>(); var p = Process.GetCurrentProcess(); double cpu0 = p.TotalProcessorTime.TotalSeconds, secs = 0;
        // Several at once, or an hour of recordings would take an hour.
        await Parallel.ForEachAsync(a[1..], new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (f, ct) =>
        {
            var mic = new Recording(f, quieter); var ear = new Ear(mic, () => m) { Expected = [.. Relay.Agents.Select(x => x.Name), "YouTube", "B站", "飞书", "往下滑", "抢红包", "Rtools45 Bash"] }; await ear.Start(ct);
            var t0 = Clock.Now; var ends = new Endpointer(); double? over = null; string text = "";
            while (Clock.Now - t0 < mic.Seconds + 0.2) { var h = ear.Now; if (over == null && h.Text.Length > 0) { var now = Clock.Now; var quiet = now - h.VoiceAt; if (ends.Judge(h.Text, now - h.ChangedAt + (h.Settled && quiet > 0.15 ? 0.12 : 0), quiet, finished: 0.95) == Endpointer.Verdict.Commit) { over = quiet; text = h.Text; } } await Task.Delay(15, ct); }
            var e = ear.Now; ear.Stop(); lock (lags) { secs += mic.Seconds; if (e.Text.Length > 0) lags.Add((e.ChangedAt - e.VoiceAt) * 1000); Console.WriteLine($"{Path.GetFileNameWithoutExtension(f)}|{e.Text}|{(e.ChangedAt - e.VoiceAt) * 1000:0} ms|{(over is { } o ? $"{o:0.00} s" : "-")}{(text == e.Text ? "" : "|taken early: " + text)}"); }
        });
        p.Refresh(); lags.Sort(); if (lags.Count > 0) Console.WriteLine($"last words {lags[lags.Count / 2]:0} ms after the voice (middle), {lags[^1]:0} ms at worst; computing {100 * (p.TotalProcessorTime.TotalSeconds - cpu0) / secs:0.0}% of real time"); return 0;
    }
}
