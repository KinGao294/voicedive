using System.Diagnostics;
using System.Runtime.InteropServices;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>The default microphone, whichever it is at the moment. Windows converts the sound to what the speech model wants.</summary>
/// <param name="category">what Windows is told the sound is for, 0 for nothing in particular</param><param name="options">1 for the sound as it comes out of the microphone</param>
/// <param name="cancel">take out what the PC itself is playing</param>
sealed class Microphone(int category = 0, int options = 0, bool cancel = true) : IMicrophone
{
    public double Before { get; private set; }
    const int Rate = 16000, Piece = 320; (string Mic, string Speaker, double Drift) clocks;
#if TESTING
    /// <summary>A voice in the room that does not come from the speaker.</summary>
    public Func<float>? Mix;
#endif
    volatile bool on; Thread? thread; int turn;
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
    /// <summary>The moment of the first sample of a piece, in seconds. Where a driver does not tell, or tells nonsense, it is the moment when the piece came.</summary>
    public static double When(long clock, uint flags, int count) { double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, at = clock / 1e7; return (flags & 4) != 0 || at > now + 0.1 || at < now - 1 ? now - (double)count / Rate : at; }
#if TESTING
    /// <summary>Everything that came from the microphone and from the speaker, in the order in which it came, to go through it again elsewhere.</summary>
    public static BinaryWriter? Trace;
    public static unsafe void Traced(char from, long clock, short* s, int count, bool quiet) { if (Trace == null) return; Trace.Write((byte)from); Trace.Write(clock); Trace.Write(Stopwatch.GetTimestamp()); Trace.Write(count); if (quiet) Trace.Write(new byte[count * 2]); else Trace.Write(new ReadOnlySpan<byte>(s, count * 2)); }
#endif
    unsafe void Listen(Action<float[]> frame, int mine, TaskCompletionSource<Exception?> ready)
    {
        var all = (Com.IDevices)new Com.Devices(); var device = all.Default(1, 0); var id = device.Id(); var client = (Com.IClient)device.Activate(typeof(Com.IClient).GUID, 23, 0);
        // Not the sound “for speech”: Windows makes that one nicer for people, with a changing loudness and blurred first syllables, and the model then hears other words.
        try { var p = new Com.Properties { Size = 16, Category = category, Options = options }; client.SetClientProperties(ref p); } catch (COMException) { }
        var format = new Com.Format { Tag = 1, Channels = 1, Rate = Rate, Bytes = Rate * 2, Block = 2, Bits = 16 };
        client.Initialize(0, 0x80000000 | 0x08000000 | 0x00040000, 1_000_000, 0, ref format, 0); using var tick = new AutoResetEvent(false); client.SetEventHandle(tick.SafeWaitHandle.DangerousGetHandle());
        var capture = (Com.ICapture)client.GetService(typeof(Com.ICapture).GUID); client.Start(); ready.TrySetResult(null); var piece = new float[Piece]; int n = 0; var looked = Clock.Now;
        Speaker? speaker = null; Canceller? echo = null; float[] heard = new float[1600], clean = new float[Canceller.Hop]; double told = Clock.Now; var deaf = false;
        double before = 0; void Give(float x) { piece[n++] = x; if (n == Piece) { Before = before; before = 0; frame(piece); piece = new float[Piece]; n = 0; } }
        void Connect()
        {
            speaker?.Dispose(); speaker = null; if (!cancel) return;
            try { speaker = new(all); echo = new(clocks.Mic == id && clocks.Speaker == speaker.Id ? clocks.Drift : 0); clocks = (id, speaker.Id, 0); } catch (Exception e) when (e is COMException or InvalidCastException) { if (!deaf) Log.Note("no speaker to take out of the sound: " + e.HResult.ToString("X")); deaf = true; }
        }
        Connect();
        void Tell() { told = Clock.Now; if (echo == null) return; clocks.Drift = echo.Drift; if (echo.Less is > 1 and var less) Log.Note($"own sound turned down by {less:0} dB, clocks {echo.Drift:0} ppm apart"); }
        try
        {
            while (Mine(mine))
            {
                tick.WaitOne(200);
                if (speaker != null) try { speaker.Read(echo!); } catch (COMException) { speaker.Dispose(); speaker = null; }   // pulled out; the next look finds the new one
                while (capture.GetNextPacketSize() > 0)
                {
                    capture.GetBuffer(out var data, out var count, out var flags, out _, out var clock); var s = (short*)data;
#if TESTING
                    Traced('M', clock, s, count, (flags & 2) != 0);
#endif
                    if (heard.Length < count) heard = new float[count];
                    for (int i = 0; i < count; i++) heard[i] = (flags & 2) != 0 ? 0 : s[i] / 32768f;
#if TESTING
                    if (Mix != null) for (int i = 0; i < count; i++) heard[i] += Mix();
#endif
                    if (echo != null) echo.Hear(heard.AsSpan(0, count), When(clock, flags, count)); else for (int i = 0; i < count; i++) Give(heard[i]);
                    capture.ReleaseBuffer(count);
                }
                while (echo?.Next(clean) == true) { before += echo.Before; foreach (var x in clean) Give(x); }
                if (Clock.Now - looked > 2) { looked = Clock.Now; if (all.Default(1, 0).Id() != id) { Log.Note("another microphone is the usual one now"); return; } if (cancel && Speaker.Usual(all) != (speaker?.Id ?? "")) Connect(); }
                if (echo != null && Clock.Now - told > 20) Tell();
            }
        }
        finally { Tell(); speaker?.Dispose(); try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(capture); Marshal.ReleaseComObject(client); }
    }
}

/// <summary>What the PC is playing at the moment, whichever app it comes from, taken from the sound system itself.</summary>
sealed class Speaker : IDisposable
{
    readonly Com.IClient play, listen; readonly Com.IRender render; readonly Com.ICapture capture; readonly int room; float[] s = new float[1600]; public string Id { get; }
    /// <summary>The usual speaker, or "" when there is none.</summary>
    public static string Usual(Com.IDevices all) { try { return all.Default(0, 0).Id(); } catch (COMException) { return ""; } }
    public Speaker(Com.IDevices all)
    {
        var d = all.Default(0, 0); Id = d.Id(); var f = new Com.Format { Tag = 1, Channels = 1, Rate = 16000, Bytes = 32000, Block = 2, Bits = 16 };
        // Windows hands nothing over while nothing is playing. So silence plays all the time, and the speaker and the microphone stay in step.
        play = (Com.IClient)d.Activate(typeof(Com.IClient).GUID, 23, 0); play.Initialize(0, 0x80000000 | 0x08000000, 4_000_000, 0, ref f, 0); room = (int)play.GetBufferSize(); render = (Com.IRender)play.GetService(typeof(Com.IRender).GUID);
        listen = (Com.IClient)d.Activate(typeof(Com.IClient).GUID, 23, 0); listen.Initialize(0, 0x00020000 | 0x80000000 | 0x08000000, 10_000_000, 0, ref f, 0); capture = (Com.ICapture)listen.GetService(typeof(Com.ICapture).GUID);
        Fill(); listen.Start(); play.Start();
    }
    void Fill() { var n = room - (int)play.GetCurrentPadding(); if (n > 0) { render.GetBuffer(n); render.ReleaseBuffer(n, 2); } }
    public unsafe void Read(Canceller c)
    {
        Fill();
        while (capture.GetNextPacketSize() > 0)
        {
            capture.GetBuffer(out var data, out var count, out var flags, out _, out var clock); if (s.Length < count) s = new float[count];
#if TESTING
            Microphone.Traced('S', clock, (short*)data, count, (flags & 2) != 0);
#endif
            for (int i = 0; i < count; i++) s[i] = (flags & 2) != 0 ? 0 : ((short*)data)[i] / 32768f; c.Play(s.AsSpan(0, count), Microphone.When(clock, flags, count)); capture.ReleaseBuffer(count);
        }
    }
    public void Dispose() { foreach (var c in new[] { play, listen }) try { c.Stop(); } catch (COMException) { } foreach (var o in new object[] { render, capture, play, listen }) Marshal.ReleaseComObject(o); }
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
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRender { nint GetBuffer(int count); void ReleaseBuffer(int count, uint flags); }
    [StructLayout(LayoutKind.Sequential)] public struct Properties { public int Size, Offload, Category, Options; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] public struct Format { public ushort Tag, Channels; public int Rate, Bytes; public ushort Block, Bits, More; }
}
