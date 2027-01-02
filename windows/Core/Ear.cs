using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using SherpaOnnx;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>The speech model. It runs on this PC and is kept in memory once it is loaded, which takes about a second.</summary>
public sealed class Recogniser
{
    readonly OnlineRecognizer r; readonly IntPtr handle; readonly HashSet<string> pieces;
    [DllImport("sherpa-onnx-c-api", EntryPoint = "SherpaOnnxCreateOnlineStreamWithHotwords", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr WithWords(IntPtr recogniser, byte[] words);
    static readonly Lock loading = new(); static Recogniser? shared;
    /// <summary>Loads the model in this folder, once.</summary>
    public static Recogniser In(string folder) { lock (loading) return shared ??= new(folder); }

    Recogniser(string folder)
    {
        var c = Clock.Now; if (!Directory.Exists(folder)) throw new HearingException(L("识别模型不在，请重新安装", "the speech model is missing, please install again"));
        static string One(string folder, string pattern) => Path.GetFileName(Directory.GetFiles(folder, pattern).FirstOrDefault() ?? throw new HearingException(L("识别模型不完整，请重新安装", "the speech model is incomplete, please install again")));
        var k = new OnlineRecognizerConfig();
        k.FeatConfig.SampleRate = 16000; k.FeatConfig.FeatureDim = 80;
        k.ModelConfig.Transducer.Encoder = One(folder, "encoder*.onnx"); k.ModelConfig.Transducer.Decoder = One(folder, "decoder*.onnx"); k.ModelConfig.Transducer.Joiner = One(folder, "joiner*.onnx");
        k.ModelConfig.Tokens = "tokens.txt"; k.ModelConfig.NumThreads = 1; k.ModelConfig.Provider = "cpu"; k.ModelConfig.ModelingUnit = "bpe"; k.ModelConfig.BpeVocab = One(folder, "bpe.vocab");
        k.DecodingMethod = "modified_beam_search"; k.MaxActivePaths = 4; k.HotwordsScore = 1.5f; k.EnableEndpoint = 0;
        // Loaded by bare file names from inside the folder: the engine cannot open paths with Chinese characters on every PC.
        var was = Directory.GetCurrentDirectory(); Directory.SetCurrentDirectory(folder);
        try { r = new(k); } finally { Directory.SetCurrentDirectory(was); }
        handle = typeof(OnlineRecognizer).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Select(f => f.GetValue(r)).OfType<HandleRef>().FirstOrDefault().Handle;
        pieces = [.. File.ReadLines(Path.Combine(folder, "bpe.vocab")).Select(l => l.Split('\t')[0])];
        Log.Note($"speech model loaded in {(Clock.Now - c) * 1000:0} ms");
    }
    /// <summary>These words in the form the engine takes. One word with a letter the model does not know, such as a digit, would make it throw away the whole list, so those are left out.</summary>
    public byte[]? Pack(IEnumerable<string> words)
    {
        bool Known(char c) => c is ' ' || (char.IsLetter(c) || c is '-' or '\'') && pieces.Contains(c > 0x2E80 ? "▁" + c : c.ToString());
        // The model knows every Chinese character as a word of its own.
        var s = string.Join("/", words.Where(w => w.Length is > 1 and < 24 && w.All(Known) && w.Any(char.IsLetter)).Distinct().Take(120).Select(w => string.Join(' ', string.Concat(w.Select(c => c > 0x2E80 ? $" {c} " : c.ToString())).Split(' ', StringSplitOptions.RemoveEmptyEntries))));
        return s.Length == 0 ? null : [.. Encoding.UTF8.GetBytes(s), 0];
    }
    /// <summary>A new piece of speech, in which these words are more likely than others.</summary>
    public OnlineStream Listen(byte[]? words)
    {
        if (words != null && handle != IntPtr.Zero && WithWords(handle, words) is var p && p != IntPtr.Zero) return new(p);
        return r.CreateStream();
    }
    public string Read(OnlineStream s) { while (r.IsReady(s)) r.Decode(s); return r.GetResult(s).Text.Trim(); }

    /// <summary>The list of word pieces that goes with the model, in the plain form the engine wants, read out of its packed form.</summary>
    public static void WriteVocabulary(string folder)
    {
        var b = File.ReadAllBytes(Path.Combine(folder, "bpe.model")); var o = new StringBuilder(); int at = 0;
        ulong Number(ref int i) { ulong n = 0; for (int s = 0; ; s += 7) { var x = b[i++]; n |= (ulong)(x & 127) << s; if (x < 128) return n; } }
        void Skip(ref int i, ulong kind) { if (kind == 0) Number(ref i); else if (kind == 1) i += 8; else if (kind == 5) i += 4; else { var n = (int)Number(ref i); i += n; } }
        while (at < b.Length)
        {
            var tag = Number(ref at); if (tag != 10) { Skip(ref at, tag & 7); continue; }   // field 1 is a piece
            var end = (int)Number(ref at) + at; string piece = ""; float score = 0;
            while (at < end) { var t = Number(ref at); if (t == 10) { var n = (int)Number(ref at); piece = Encoding.UTF8.GetString(b, at, n); at += n; } else if (t == 21) { score = BitConverter.ToSingle(b, at); at += 4; } else Skip(ref at, t & 7); }
            o.Append(piece).Append('\t').Append(score.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        }
        File.WriteAllText(Path.Combine(folder, "bpe.vocab"), o.ToString());
    }
}

/// <summary>20 ms of sound: whether it was as loud as a voice, and its energy, as it is and before the PC's own sound was taken out of it.</summary>
public readonly record struct Piece(double At, bool Voice, double Left, double Before)
{
    /// <summary>What the speaker sent into the room counts as a sound too. When nearly all of it has been taken away, the speech model still makes words of the rest.</summary>
    bool Heard => Voice || Before > 320 * 0.0015 * 0.0015;
    /// <summary>Whether this is only what is left of the PC's own sound. Measured: under 1 % of any reply once enough has been learned, and over a third where a person speaks over it.</summary>
    public bool Ours => Left < 0.08 * Before;
    public static bool Loudly(IEnumerable<Piece> all, double from, double to) { int n = 0, v = 0; foreach (var p in all) if (p.At >= from && p.At <= to) { n++; if (p.Heard) v++; } return v >= 4 && v > n / 10; }
    /// <summary>Counted where there was a voice. Where there was hardly any, all of it counts.</summary>
    public static double Share(IEnumerable<Piece> all, double from, double to)
    {
        int n = 0; double left = 0, before = 0, rest = 0, whole = 0;
        foreach (var p in all) if (p.At >= from && p.At <= to) { var b = Math.Max(p.Before, p.Left); rest += p.Left; whole += b; if (p.Voice) { n++; left += p.Left; before += b; } }
        return n >= 4 ? left / before : whole > 0 ? rest / whole : 1;
    }
}

/// <summary>Open microphone plus recognition on this PC while the person speaks. Audio never leaves it.</summary>
public sealed class Ear(IMicrophone microphone, Func<Recogniser> model)
{
    public readonly record struct Heard(string Text, double ChangedAt, double VoiceAt, bool Settled);
    const int Rate = 16000; const double Cut = 0.18;
    readonly Lock gate = new(); string finals = "", partial = ""; double changedAt, voiceAt, cutFor; float floor = 0.002f, peak, loud, quiet; int age; double since; readonly Queue<Piece> lately = new();
    readonly record struct Frame(float[] Sound, bool Voice, bool Ours, bool Cut, int Age);
    Channel<Frame>? queue; volatile string[] expected = [];
    public bool Running { get; private set; }
    public volatile bool Muted;
    /// <summary>The user's own words, which the recogniser should expect.</summary>
    public IReadOnlyList<string> Expected
    {
        get => expected;
        set => expected = [.. value];
    }

    public Heard Now { get { lock (gate) return new(Punctuation.Tidy(Punctuation.Spoken(Punctuation.Join(finals, partial)).TrimStart([.. "，。！？、,.!?;；：: "])), changedAt, voiceAt, partial.Length == 0 && finals.Length > 0); } }
    /// <summary>How loud it is right now, from 0 to 1, for the moving bars.</summary>
    public float Loud { get { lock (gate) return Running && !Muted ? loud : 0; } }
    /// <summary>Loudest input since the last utterance and the noise floor, for the log.</summary>
    public (float Peak, float Floor) Level { get { lock (gate) return (peak, floor); } }
    /// <summary>When the present text began.</summary>
    public double Since { get { lock (gate) return since; } }
    /// <summary>Whether there was any sound worth the name between two moments of the last half minute.</summary>
    public bool Loudly(double from, double to) { lock (gate) return Piece.Loudly(lately, from, to); }
    /// <summary>How much was left of what the microphone heard between two moments once the PC's own sound had been taken out. All of it, 1, when a person was speaking or the PC was quiet.</summary>
    public double Left(double from, double to) { lock (gate) return Piece.Share(lately, from, to); }
    /// <summary>Forget the current utterance; later results for the same audio are ignored.</summary>
    public void Consume() { lock (gate) { finals = partial = ""; changedAt = since = Clock.Now; peak = 0; age++; } }

    public async Task Start(CancellationToken ct)
    {
        if (Running) return;
        var m = await Task.Run(model, ct); ct.ThrowIfCancellationRequested();   // closed meanwhile: do not switch the microphone on at all
        lock (gate) { finals = partial = ""; floor = 0.002f; peak = loud = 0; cutFor = 0; voiceAt = 0; since = Clock.Now; lately.Clear(); age++; }
        var q = queue = Channel.CreateUnbounded<Frame>(new() { SingleReader = true });
        new Thread(() => Work(m, q.Reader)) { IsBackground = true, Name = "hearing", Priority = ThreadPriority.AboveNormal }.Start();
        try { await Task.Run(() => microphone.Start(Push), ct); } catch { q.Writer.TryComplete(); queue = null; throw; }
        Running = true; Log.Note("mic on");
    }
    public void Stop()
    {
        if (!Running) return;
        Running = false; microphone.Stop(); queue?.Writer.TryComplete(); queue = null;
        lock (gate) { finals = partial = ""; loud = 0; age++; }
        Log.Note("mic off");
    }

    /// <summary>Takes 20 ms of sound: how loud it is, whether somebody speaks, and whether this is a pause to finish a piece at.</summary>
    void Push(float[] s)
    {
        if (Muted || queue is not { } q) return;
        double e = 0; foreach (var x in s) e += x * x; var rms = (float)Math.Sqrt(e / Math.Max(1, s.Length)); var now = Clock.Now; Frame f;
        lock (gate)
        {
            floor = rms < floor ? floor * 0.9f + rms * 0.1f : floor * 0.9998f + rms * 0.0002f;   // slow, so long speech does not raise its own bar
            peak = Math.Max(peak, rms); var bar = Math.Clamp((20 * MathF.Log10(Math.Max(rms, 1e-6f)) + 52) / 34, 0, 1);   // quiet room to clear speech
            loud += (bar - loud) * (bar > loud ? 0.6f : 0.18f);
            var voice = rms > Math.Max(0.0015f, floor * 3); var p = new Piece(now, voice, e, microphone.Before); lately.Enqueue(p); while (lately.Count > 1500) lately.Dequeue();
            voice &= !p.Ours; if (voice) voiceAt = now; quiet = voice ? 0 : quiet + (float)s.Length / Rate;   // what is left of our own voice is nobody speaking
            // Words can arrive from speech too quiet for the level check; then their arrival marks the voice.
            var last = partial.Length > 0 && changedAt > voiceAt + 1 ? changedAt : voiceAt;
            var cut = last > cutFor && now - last > Cut && quiet > Cut; if (cut) cutFor = last;   // a busy PC hands the sound over late: then only the clock sees a pause
            f = new(s, voice, p.Ours, cut, age);
        }
        q.Writer.TryWrite(f);
    }

    /// <summary>Feeds the model. It rests while nobody speaks, and every piece begins with the sound from just before the voice, so that no first syllable is lost.</summary>
    void Work(Recogniser m, ChannelReader<Frame> q)
    {
        OnlineStream? s = null; var before = new Queue<(float[] Sound, bool Ours)>(); int mine = 0; bool spoken = false; string[]? packed = null; byte[]? words = null;
        try
        {
            while (q.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
                while (q.TryRead(out var f))
                {
                    if (f.Age != mine) { mine = f.Age; s?.Dispose(); s = null; }
                    before.Enqueue((f.Sound, f.Ours)); while (before.Count > (spoken ? 9 : 20)) before.Dequeue();   // behind a piece that was just finished only its silence is left to give
                    if (s == null) { if (!f.Voice) { if (f.Cut) Take("", true, mine); continue; } if (packed != expected) words = m.Pack(packed = expected); s = m.Listen(words); foreach (var b in Opening(before)) s.AcceptWaveform(Rate, b); spoken = true; }
                    else s.AcceptWaveform(Rate, f.Sound);
                    if (!f.Cut) { Take(m.Read(s), false, mine); continue; }
                    s.AcceptWaveform(Rate, new float[Rate * 8 / 10]); s.InputFinished(); Take(m.Read(s), true, mine); s.Dispose(); s = null;
                }
        }
        catch (Exception e) { Log.Note("recogniser stopped: " + e.GetType().Name); }
        finally { s?.Dispose(); }
    }
    /// <summary>The sound from just before the voice. What is left of our own voice in it becomes silence, or else the "I" of a reply and the person's "Scroll down" are heard as "Like scroll down". Not in the last 0.16 s, where a soft first consonant may be.</summary>
    public static IEnumerable<float[]> Opening(IReadOnlyCollection<(float[] Sound, bool Ours)> before) => before.Select((b, i) => b.Ours && i < before.Count - 8 ? new float[b.Sound.Length] : b.Sound);
    void Take(string s, bool final, int mine)
    {
        lock (gate)
        {
            if (mine != age) return;   // belongs to an utterance already handled
            var was = finals + "|" + partial;
            // At a forced end the recogniser may drop words it had already reported: then those words stand.
            if (final && !s.Any(char.IsLetterOrDigit) && partial.Any(char.IsLetterOrDigit)) s = partial;
            if (final) { finals = Punctuation.Join(finals, s); partial = ""; } else partial = s;
            if (finals + "|" + partial != was && finals + partial != was.Replace("|", "")) changedAt = Clock.Now;
        }
    }
}
