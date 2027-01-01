using System.Runtime.InteropServices;

namespace VoiceDive;

/// <summary>
/// Listens for Q + Space wherever the user is, and notices when they press a key or a mouse button themselves.
/// Runs on a thread of its own: Windows waits for the answer on every key, so nothing else may hold it up.
/// </summary>
sealed class Keyboard
{
    readonly Action fire; readonly Action<bool> touched; readonly Chord chord = new(); readonly List<(int Code, uint Scan, bool Up)> kept = []; readonly HashSet<int> down = []; readonly Native.Hook hook; nint handle; nuint timer;
    /// <param name="fire">The shortcut was pressed.</param>
    /// <param name="touched">The user pressed a key; true when it was Esc.</param>
    public Keyboard(Action fire, Action<bool> touched)
    {
        this.fire = fire; this.touched = touched; hook = Heard;
        new Thread(Listen) { IsBackground = true, Name = "keyboard", Priority = ThreadPriority.Highest }.Start();
    }
    void Listen()
    {
        handle = Native.SetWindowsHookEx(13, Marshal.GetFunctionPointerForDelegate(hook), Native.GetModuleHandle(null), 0);
        if (handle == 0) Log.Note("keyboard shortcut not available: " + Marshal.GetLastPInvokeError());
        while (Native.GetMessage(out var m, 0, 0, 0) > 0) if (m.Message == 0x113) Tick(); else Native.DispatchMessage(m);
    }
    static bool Held(int k) => (Native.GetAsyncKeyState(k) & 0x8000) != 0;
    unsafe nint Heard(int code, nint w, nint l)
    {
        var k = (Native.KEY*)l; if (code != 0 || k->Extra == Native.Tag) return Native.CallNextHookEx(handle, code, w, l);
        var c = (int)k->Code; var up = (k->Flags & 0x80) != 0; var t = Clock.Now; var which = c == 'Q' ? Chord.Key.Q : c == 0x20 ? Chord.Key.Space : Chord.Key.Other;
        Chord.Verdict v;
        if (up) { down.Remove(c); v = chord.Lift(which, t); }
        else
        {
            var again = !down.Add(c); var mod = c is >= 0xA0 and <= 0xA5 or 0x5B or 0x5C or 0x10 or 0x11 or 0x12;
            v = chord.Press(which, t, !(Held(0x11) || Held(0x12) || Held(0x10) || Held(0x5B) || Held(0x5C)), again);
            if (!again && !mod && which == Chord.Key.Other) touched(c == 0x1B);
        }
        var keep = v.Fate == Chord.Fate.Keep; var drop = v.Fate != Chord.Fate.Pass;
        if (keep && !v.Release) kept.Add((c, k->Scan, up));
        else if (v.Release && kept.Count > 0)
        {   // what was kept back goes first, so the key at hand has to queue up behind it
            if (!drop || keep) kept.Add((c, k->Scan, up));
            HandOn(); drop = true;
        }
        if (v.Fire) { kept.Clear(); fire(); }
        Wait(); return drop ? 1 : Native.CallNextHookEx(handle, code, w, l);
    }
    void HandOn() { Native.Send([.. kept.Select(x => Native.Key(x.Code, x.Up, x.Scan))]); kept.Clear(); }
    void Wait() { if (timer != 0) { Native.KillTimer(0, timer); timer = 0; } if (chord.Due is { } d) timer = Native.SetTimer(0, 0, (uint)Math.Clamp((d - Clock.Now) * 1000 + 1, 10, 2000), 0); }
    void Tick()
    {
        if (timer != 0) { Native.KillTimer(0, timer); timer = 0; }
        var v = chord.Tick(Clock.Now); if (v.Release) HandOn(); if (v.Fire) { kept.Clear(); fire(); }
        Wait();
    }
}
