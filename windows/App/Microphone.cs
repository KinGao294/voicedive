using System.Runtime.InteropServices;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>The default microphone, whichever it is at the moment. Windows converts the sound to what the speech model wants.</summary>
/// <param name="category">what Windows is told the sound is for, 0 for nothing in particular</param><param name="options">1 for the sound as it comes out of the microphone</param>
sealed class Microphone(int category = 0, int options = 0) : IMicrophone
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
        // Not the sound “for speech”: Windows makes that one nicer for people, with a changing loudness and blurred first syllables, and the model then hears other words.
        try { var p = new Com.Properties { Size = 16, Category = category, Options = options }; client.SetClientProperties(ref p); } catch (COMException) { }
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
