using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Media.SpeechSynthesis;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>The default microphone, whichever it is at the moment. Windows converts the sound to what the speech model wants.</summary>
sealed class Microphone : IMicrophone
{
    const int Rate = 16000, Piece = 320; volatile bool on; Thread? thread; int turn;
    public void Start(Action<float[]> frame)
    {
        on = true; var mine = ++turn; var ready = new TaskCompletionSource<Exception?>();
        thread = new(() => Work(frame, mine, ready)) { IsBackground = true, Name = "microphone", Priority = ThreadPriority.Highest }; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
        if (!ready.Task.Wait(6000)) { on = false; throw new HearingException(L("麦克风没有反应", "the microphone does not respond")); }
        if (ready.Task.Result is { } e) { on = false; throw e; }
    }
    public void Stop() { on = false; turn++; }
    bool Mine(int t) => on && turn == t;

    void Work(Action<float[]> frame, int mine, TaskCompletionSource<Exception?> ready)
    {
        // The microphone can be pulled out, or a headset put on, in the middle of a session: then it starts again with the new one.
        while (true)
        {
            try { Listen(frame, mine, ready); if (!Mine(mine)) return; }
            catch (Exception e)
            {
                var why = e switch
                {
                    HearingException h => h, _ when e.HResult == unchecked((int)0x80070005) => new(L("麦克风没有权限，到 设置 → 隐私和安全性 → 麦克风，把“让桌面应用访问麦克风”打开", "microphone access is off. Turn on “Let desktop apps access your microphone” in Settings → Privacy & security → Microphone")),
                    _ when e.HResult == unchecked((int)0x80070490) => new(L("没找到麦克风", "no microphone was found")), _ when e.HResult == unchecked((int)0x8889000A) => new(L("麦克风被别的软件独占了", "another app is using the microphone exclusively")), _ => new HearingException(L("麦克风打不开", "the microphone could not be opened")),
                };
                Log.Note("microphone: " + e.HResult.ToString("X")); if (ready.TrySetResult(why)) return;
            }
            for (int i = 0; i < 20 && Mine(mine); i++) Thread.Sleep(50); if (!Mine(mine)) return;
        }
    }
    unsafe void Listen(Action<float[]> frame, int mine, TaskCompletionSource<Exception?> ready)
    {
        var all = (Com.IDevices)new Com.Devices(); var device = all.Default(1, 0); var id = device.Id(); var client = (Com.IClient)device.Activate(typeof(Com.IClient).GUID, 23, 0);
        // Asks for the sound meant for speech: where the PC has an echo canceller of its own, it comes with that.
        try { var p = new Com.Properties { Size = 16, Category = 9 }; client.SetClientProperties(ref p); } catch (COMException) { }
        var format = new Com.Format { Tag = 1, Channels = 1, Rate = Rate, Bytes = Rate * 2, Block = 2, Bits = 16 };
        client.Initialize(0, 0x80000000 | 0x08000000 | 0x00040000, 1_000_000, 0, ref format, 0); using var tick = new AutoResetEvent(false); client.SetEventHandle(tick.SafeWaitHandle.DangerousGetHandle());
        var capture = (Com.ICapture)client.GetService(typeof(Com.ICapture).GUID); client.Start(); ready.TrySetResult(null); var piece = new float[Piece]; int n = 0; var looked = Clock.Now;
        try
        {
            while (Mine(mine))
            {
                tick.WaitOne(200);
                while (capture.GetNextPacketSize() > 0)
                {
                    capture.GetBuffer(out var data, out var count, out var flags, out _, out _); var s = (short*)data;
                    for (int i = 0; i < count; i++) { piece[n++] = (flags & 2) != 0 ? 0 : s[i] / 32768f; if (n == Piece) { frame(piece); piece = new float[Piece]; n = 0; } }
                    capture.ReleaseBuffer(count);
                }
                if (Clock.Now - looked > 2) { looked = Clock.Now; if (all.Default(1, 0).Id() != id) { Log.Note("another microphone is the usual one now"); return; } }
            }
        }
        finally { try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(capture); Marshal.ReleaseComObject(client); }
    }
}

/// <summary>The sound interfaces of Windows, as far as they are needed here.</summary>
static class Com
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] public class Devices;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDevices { void Enum(int flow, int mask, out nint l); IDevice Default(int flow, int role); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDevice { [return: MarshalAs(UnmanagedType.IUnknown)] object Activate([MarshalAs(UnmanagedType.LPStruct)] Guid what, int context, nint p); nint Store(int access); [return: MarshalAs(UnmanagedType.LPWStr)] string Id(); }
    [ComImport, Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IClient
    {
        void Initialize(int mode, uint flags, long buffer, long period, ref Format f, nint session); uint GetBufferSize(); long GetStreamLatency(); uint GetCurrentPadding(); [PreserveSig] int IsFormatSupported(int mode, ref Format f, out nint closest); nint GetMixFormat(); void GetDevicePeriod(out long usual, out long least);
        void Start(); void Stop(); void Reset(); void SetEventHandle(nint h); [return: MarshalAs(UnmanagedType.IUnknown)] object GetService([MarshalAs(UnmanagedType.LPStruct)] Guid what);
        int IsOffloadCapable(int category); void SetClientProperties(ref Properties p); void GetBufferSizeLimits(ref Format f, int events, out long least, out long most);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICapture { void GetBuffer(out nint data, out int count, out uint flags, out long at, out long clock); void ReleaseBuffer(int count); int GetNextPacketSize(); }
    [StructLayout(LayoutKind.Sequential)] public struct Properties { public int Size, Offload, Category, Options; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] public struct Format { public ushort Tag, Channels; public int Rate, Bytes; public ushort Block, Bits, More; }
}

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
