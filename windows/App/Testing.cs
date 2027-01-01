#if TESTING
namespace VoiceDive;

/// <summary>For tests on PCs without a microphone: says every recording that is put into a folder, and is quiet otherwise. Not in the app that people get.</summary>
sealed class Recordings(string folder) : IMicrophone
{
    volatile int turn;
    public void Start(Action<float[]> frame)
    {
        var mine = ++turn; var rng = new Random(1);
        new Thread(() =>
        {
            var todo = new Queue<float>(); var t = Clock.Now;
            while (turn == mine)
            {
                if (todo.Count == 0 && Directory.GetFiles(folder, "*.wav").Order().FirstOrDefault() is { } f) try { var b = File.ReadAllBytes(f); File.Delete(f); Log.Note("test recording begins"); for (int i = 44; i + 1 < b.Length; i += 2) todo.Enqueue(BitConverter.ToInt16(b, i) / 32768f); } catch (IOException) { }
                var s = new float[320]; for (int i = 0; i < 320; i++) s[i] = (todo.Count > 0 ? todo.Dequeue() : 0) + (float)(rng.NextDouble() - 0.5) * 4e-4f;
                frame(s); t += 0.02; var wait = t - Clock.Now; if (wait > 0) Thread.Sleep((int)(wait * 1000)); else if (wait < -1) t = Clock.Now;
            }
        }) { IsBackground = true }.Start();
    }
    public void Stop() => turn++;
}
/// <summary>Also keeps what the microphone heard, to listen to it when a test went wrong.</summary>
sealed class Keeping(IMicrophone of, string file) : IMicrophone
{
    FileStream? o;
    public void Start(Action<float[]> frame)
    {
        o ??= new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read); var last = Clock.Now;
        of.Start(s => { var b = new byte[s.Length * 2]; for (int i = 0; i < s.Length; i++) BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)Math.Clamp(s[i] * 32767, -32768, 32767)); o.Write(b); var now = Clock.Now; if (now - last > 0.15) Log.Note($"test: {(now - last) * 1000:0} ms without sound"); last = now; frame(s); });
    }
    public void Stop() => of.Stop();
}
#endif
