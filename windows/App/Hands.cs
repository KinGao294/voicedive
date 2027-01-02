using System.Diagnostics;
using Microsoft.Win32;

namespace VoiceDive;

/// <summary>The only place that sends mouse and keyboard input. Every piece of it is marked as ours and checks the stop counter first.</summary>
sealed class Hands(PC pc) : IHands
{
    readonly Lock gate = new(), busy = new(); readonly HashSet<int> held = []; int epoch; (Pt, bool) put;
    public bool Dry => false;
    public int Current { get { lock (gate) return epoch; } }
    /// <summary>Drops everything that is still to be done and lets go of every key.</summary>
    public void Stop() { int[] keys; lock (gate) { epoch++; keys = [.. held]; held.Clear(); } foreach (var k in keys) Native.Send([Native.Key(k, true)]); }
    bool Live(int e) => e == Current;
    public Pt? Pointer => Native.GetCursorPos(out var p) ? new Pt(p.X, p.Y) : null;
    public Pt? Put { get { lock (gate) return put.Item2 ? put.Item1 : null; } }

    public Task<bool> Perform(Act a, int e) => Task.Run(() => { lock (busy) return Live(e) && Run(a, e); });
    public Task<bool> Scroll(int n, Pt at, double page, int e) => Task.Run(() => { lock (busy) return Wheel(n, at, page, e); });

    bool Run(Act a, int e)
    {
        switch (a)
        {
            case Act.Click { Item: var i }: return Click(i.Center, e);
            case Act.OpenApp o: return Open(o.Name, e);
            case Act.FocusWindow { Window: var w }: return w.Handle != 0 && Native.Front(w.Handle);
            case Act.OpenUrl u: return Visit(u.Url);
            case Act.Key { Combo: var k }: return Press(k, e);
            case Act.Type t: return Type(t.Text, e);
            case Act.Scroll s: return Wheel(s.N, Pointer ?? default, 700, e);
            case Act.Volume v: for (int i = 0; i < Math.Max(1, Math.Abs(v.N) / 2); i++) { Tap(v.N > 0 ? 0xAF : 0xAE); Thread.Sleep(8); } return true;
            case Act.Appearance l: return Look(l.Dark);
            case Act.ClosePage: return Press(new("w", "ctrl"), e);
            case Act.CloseWindow { Window: var w }: return (w ?? pc.Sight.Front()) is { } shut && Close(shut.Handle);
            case Act.Quit q: return pc.Apps.Find(q.App) is { } app && pc.Sight.WindowOf(app) is { } one && pc.Sight.Siblings(one).Keys.Append(one.Handle).Distinct().Count(Close) > 0;
            default: return false;
        }
    }

    // MARK: apps and pages

    /// <summary>Brings the app's window to the front, or starts it and sees to it that its window comes to the front.</summary>
    bool Open(string name, int e)
    {
        if (pc.Apps.Find(name) is not { } app) return false;
        if (pc.Sight.WindowOf(app) is { } w) return Native.Front(w.Handle) || Live(e);
        Native.Send([Native.Mouse(0)]); Native.AllowSetForegroundWindow(-1);
        try { using var p = Process.Start(new ProcessStartInfo(app.Target) { UseShellExecute = true }); }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException) { Log.Note("could not start an app: " + x.GetType().Name); return false; }
        // A program started from the background may come up behind the others.
        _ = Task.Run(async () =>
        {
            for (var end = Clock.Now + 8; Clock.Now < end && Live(e); await Task.Delay(60))
                if (pc.Sight.WindowOf(app) is { } n) { await Task.Delay(120); if (Live(e) && Native.GetForegroundWindow() != n.Handle) Native.Front(n.Handle); return; }
        });
        return true;
    }
    /// <summary>The same as its X button, so it can still ask about unsaved work. Doing that to the desktop or the taskbar would offer to shut the PC down.</summary>
    static bool Close(nint h) => h != 0 && Native.Class(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") && Native.PostMessage(h, 0x112, 0xF060, 0);
    /// <summary>Opens an address in the browser the user has in front, otherwise in the usual one.</summary>
    bool Visit(string s)
    {
        var file = s == Page.CalendarFile; var u = file ? s : Page.Url(s); Native.Send([Native.Mouse(0)]); Native.AllowSetForegroundWindow(-1);
        try
        {
            if (!file && u.StartsWith("http", StringComparison.OrdinalIgnoreCase) && pc.Sight.Front() is { } w && Relay.Browsers.Contains(w.Id) && Native.Process(w.Pid).Path is { Length: > 0 } exe) { var i = new ProcessStartInfo(exe) { UseShellExecute = false }; i.ArgumentList.Add(u); using var p = Process.Start(i); return true; }
            if (!file && !u.StartsWithAny("http://", "https://", "mailto:", "lark://")) return false;
            using var q = Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); return true;
        }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException) { Log.Note("could not open an address: " + x.GetType().Name); return false; }
    }
    /// <summary>Switches the whole PC between light and dark, as the Settings app does it.</summary>
    static bool Look(bool dark)
    {
        try { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); foreach (var n in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) k.SetValue(n, dark ? 0 : 1, RegistryValueKind.DWord); }
        catch (Exception x) when (x is UnauthorizedAccessException or IOException) { return false; }
        Native.SendNotifyMessage(0xFFFF, 0x1A, 0, "ImmersiveColorSet"); return true;
    }

    // MARK: mouse

    void Move(Pt p)
    {
        double x = Native.GetSystemMetrics(76), y = Native.GetSystemMetrics(77), w = Math.Max(1, Native.GetSystemMetrics(78)), h = Math.Max(1, Native.GetSystemMetrics(79));
        Native.Send([Native.Mouse(0x8000 | 0x4000 | 1, 0, (int)((p.X - x + 0.5) * 65536 / w), (int)((p.Y - y + 0.5) * 65536 / h))]); lock (gate) put = (new(Math.Floor(p.X), Math.Floor(p.Y)), true);
    }
    bool Click(Pt p, int e)
    {
        var from = Pointer ?? p;
        for (int s = 1; s <= 6; s++)   // a short glide, so the person sees where it goes
        {
            if (!Live(e)) return false;
            var t = 1 - Math.Pow(1 - s / 6.0, 3); Move(new(from.X + (p.X - from.X) * t, from.Y + (p.Y - from.Y) * t)); Thread.Sleep(9);
        }
        if (!Live(e)) return false;
        var right = Native.GetSystemMetrics(23) != 0;   // the buttons are swapped for left-handed people
        Native.Send([Native.Mouse(right ? 8u : 2u)]); Thread.Sleep(18); Native.Send([Native.Mouse(right ? 16u : 4u)]); return true;
    }
    /// <summary>The wheel turns whatever is under the pointer, so the pointer has to be over the thing that should move.</summary>
    bool Wheel(int n, Pt p, double page, int e)
    {
        if (!Live(e)) return false;
        if (Pointer is not { } c || Math.Abs(c.X - p.X) + Math.Abs(c.Y - p.Y) > 1) { Move(p); Thread.Sleep(25); }
        // One notch moves most windows by about a hundred points.
        var scale = Native.Display(p).Scale; var notches = Math.Clamp((int)Math.Round(page * 0.75 * Math.Abs(n) / 6 / (100 * scale)), 1, 60);
        for (int i = 0; i < notches; i++) { if (!Live(e)) return false; Native.Send([Native.Mouse(0x800, n > 0 ? -120 : 120)]); Thread.Sleep(notches > 20 ? 6 : 12); }
        return true;
    }

    // MARK: keyboard

    public static readonly Dictionary<string, int> Codes = Table();
    static Dictionary<string, int> Table()
    {
        var d = new Dictionary<string, int>
        {
            ["return"] = 0x0D, ["tab"] = 0x09, ["space"] = 0x20, ["backspace"] = 0x08, ["delete"] = 0x2E, ["escape"] = 0x1B, ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27, ["pageup"] = 0x21, ["pagedown"] = 0x22, ["home"] = 0x24, ["end"] = 0x23, ["insert"] = 0x2D,
            ["["] = 0xDB, ["]"] = 0xDD, ["="] = 0xBB, ["+"] = 0xBB, ["plus"] = 0xBB, ["-"] = 0xBD, ["minus"] = 0xBD, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["'"] = 0xDE, ["`"] = 0xC0, ["\\"] = 0xDC, ["win"] = 0x5B, ["menu"] = 0x5D, ["printscreen"] = 0x2C,
            ["volumeup"] = 0xAF, ["volume_up"] = 0xAF, ["volumedown"] = 0xAE, ["volume_down"] = 0xAE, ["volumemute"] = 0xAD, ["volume_mute"] = 0xAD, ["mute"] = 0xAD, ["playpause"] = 0xB3, ["play"] = 0xB3, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1,
        };
        for (var c = 'a'; c <= 'z'; c++) d[c.ToString()] = char.ToUpperInvariant(c);
        for (var c = '0'; c <= '9'; c++) d[c.ToString()] = c;
        for (int f = 1; f <= 12; f++) d["f" + f] = 0x6F + f;
        return d;
    }
    static void Tap(int c) { Native.Send([Native.Key(c, false)]); Thread.Sleep(8); Native.Send([Native.Key(c, true)]); }
    bool Press(KeyCombo k, int e)
    {
        if (k == Act.Minimize) { var w = pc.Sight.Front(); return w != null && Native.ShowWindow(w.Handle, 6); }
        if (!Codes.TryGetValue(k.Key, out var code)) return false;
        var mods = new List<int>(); foreach (var m in k.Each) { var c = m switch { "ctrl" => 0x11, "shift" => 0x10, "alt" => 0x12, "win" => 0x5B, _ => 0 }; if (c == 0) return false; mods.Add(c); }
        foreach (var c in mods.Append(code)) { if (!Live(e)) { Stop(); return false; } lock (gate) held.Add(c); Native.Send([Native.Key(c, false)]); Thread.Sleep(4); }
        Thread.Sleep(10);
        foreach (var c in mods.Append(code).Reverse()) { Native.Send([Native.Key(c, true)]); lock (gate) held.Remove(c); }
        return true;
    }
    /// <summary>Types the characters themselves rather than keys, so a pinyin input method has nothing to intercept. A new line is Shift + Enter, which sends nothing in a chat.</summary>
    bool Type(string t, int e)
    {
        var lines = t.Replace("\r\n", "\n").Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            if (n > 0 && !Press(new("return", "shift"), e)) return false;
            foreach (var part in lines[n].Chunk(16))
            {
                if (!Live(e)) return false;
                var i = new Native.INPUT[part.Length * 2]; for (int c = 0; c < part.Length; c++) { i[c * 2] = Native.Letter(part[c], false); i[c * 2 + 1] = Native.Letter(part[c], true); }
                Native.Send(i); Thread.Sleep(8);
            }
        }
        return true;
    }
}
