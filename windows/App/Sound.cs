using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Media.SpeechSynthesis;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>Says things with the voices that come with Windows. Short phrases are kept, so they start at once the next time.</summary>
sealed unsafe partial class Loudspeaker : IVoice
{
    [StructLayout(LayoutKind.Sequential)] struct Block { public nint Data; public uint Size, Recorded; public nuint User; public uint Flags, Loops; public nint Next; public nuint Spare; }
    [LibraryImport("winmm")] internal static partial uint waveOutOpen(out nint h, uint device, in Com.Format f, nint call, nint p, uint flags);
    [LibraryImport("winmm")] internal static partial uint waveOutPrepareHeader(nint h, nint b, uint size);
    [LibraryImport("winmm")] internal static partial uint waveOutUnprepareHeader(nint h, nint b, uint size);
    [LibraryImport("winmm")] internal static partial uint waveOutWrite(nint h, nint b, uint size);
    [LibraryImport("winmm")] internal static partial uint waveOutReset(nint h);
    [LibraryImport("winmm")] internal static partial uint waveOutClose(nint h);

    readonly Lock gate = new(); readonly Queue<(string Text, bool Zh, int Turn, double Asked)> queue = []; readonly SemaphoreSlim more = new(0); readonly Dictionary<(string, bool), byte[]> kept = []; readonly Dictionary<bool, SpeechSynthesizer?> voices = []; int turn, busy; double ended = -10; Thread? thread;
    public bool Speaking { get { lock (gate) return busy > 0; } }
    public double QuietSince { get { lock (gate) return busy > 0 ? Clock.Now : ended; } }
    public void Speak(string text, bool chinese)
    {
        lock (gate) { queue.Enqueue((text, chinese, turn, Clock.Now)); busy++; if (thread == null) { thread = new(Work) { IsBackground = true, Name = "voice", Priority = ThreadPriority.AboveNormal }; thread.SetApartmentState(ApartmentState.MTA); thread.Start(); } }
        more.Release();
    }
    /// <summary>Gets a phrase ready that will be needed soon.</summary>
    public void Prepare(string text, bool chinese) => Task.Run(() => { try { Sound(text, chinese); } catch (Exception e) { Log.Note("voice: " + e.GetType().Name); } });
    public void Stop() { lock (gate) { if (busy == 0) return; turn++; queue.Clear(); busy = 0; ended = Clock.Now; } }
    void Work()
    {
        while (true)
        {
            more.Wait(); (string Text, bool Zh, int Turn, double Asked) x; lock (gate) if (!queue.TryDequeue(out x)) continue;
            try { if (Sound(x.Text, x.Zh) is { } s) Play(s, x.Turn, x.Asked); } catch (Exception e) { Log.Note($"voice: {e.GetType().Name} {e.HResult:X}"); }
            lock (gate) if (x.Turn == turn) { busy = Math.Max(0, busy - 1); if (busy == 0) ended = Clock.Now; }
        }
    }
    SpeechSynthesizer? Voice(bool chinese)
    {
        lock (voices)
        {
            if (voices.TryGetValue(chinese, out var s)) return s;
            var all = SpeechSynthesizer.AllVoices; var v = (chinese ? all.Where(x => x.Language.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase)).Concat(all.Where(x => x.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))) : all.Where(x => x.Language.StartsWith("en-US", StringComparison.OrdinalIgnoreCase)).Concat(all.Where(x => x.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase)))).FirstOrDefault();
            if (v == null) Log.Note($"no {(chinese ? "Chinese" : "English")} voice on this PC"); s = v == null && chinese ? null : new SpeechSynthesizer(); if (s != null) { if (v != null) s.Voice = v; s.Options.SpeakingRate = 1.15; s.Options.AppendedSilence = SpeechAppendedSilence.Min; } return voices[chinese] = s;
        }
    }
    byte[]? Sound(string text, bool chinese)
    {
        lock (kept) if (kept.TryGetValue((text, chinese), out var old)) return old;
#if TESTING
        if (Environment.GetEnvironmentVariable("VOICEDIVE_VOICE") is { Length: > 0 } ready && Path.Combine(ready, text + ".wav") is var file && File.Exists(file)) return File.ReadAllBytes(file);   // the test machine has no Chinese voice
#endif
        if (Voice(chinese) is not { } v) return null;
        byte[] b; lock (v) { using var s = v.SynthesizeTextToStreamAsync(text).AsTask().GetAwaiter().GetResult(); using var m = new MemoryStream(); s.AsStreamForRead().CopyTo(m); b = m.ToArray(); }
        if (text.Length <= 24) lock (kept) { if (kept.Count > 40) kept.Clear(); kept[(text, chinese)] = b; }
        return b;
    }
    void Play(byte[] wav, int mine, double asked)
    {
        int at = 12, from = 0, size = 0; Com.Format f = default;
        while (at + 8 <= wav.Length) { var n = BitConverter.ToInt32(wav, at + 4); if (wav[at] == 'f') fixed (byte* p = &wav[at + 8]) { f = *(Com.Format*)p; f.More = 0; } else if (wav[at] == 'd') { from = at + 8; size = Math.Min(n < 0 ? int.MaxValue : n, wav.Length - from); break; } at += 8 + n + (n & 1); }
        if (size == 0 || f.Rate == 0) return;
        if (waveOutOpen(out var h, 0xFFFFFFFF, f, 0, 0, 0) is var bad && bad != 0) { Log.Note($"no sound output: {bad}"); return; }
        fixed (byte* d = wav)
        {
            var b = new Block { Data = (nint)(d + from), Size = (uint)size }; var p = (nint)(&b); waveOutPrepareHeader(h, p, (uint)sizeof(Block)); waveOutWrite(h, p, (uint)sizeof(Block)); Log.Note($"reply starts {(Clock.Now - asked) * 1000:0} ms after it was ready");
            while ((Volatile.Read(ref b.Flags) & 1) == 0 && Volatile.Read(ref turn) == mine) Thread.Sleep(8);
            waveOutReset(h); waveOutUnprepareHeader(h, p, (uint)sizeof(Block));
        }
        waveOutClose(h);
    }
}
