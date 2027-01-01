namespace VoiceDive;

/// <summary>
/// Tells a deliberate Q + Space from ordinary typing, where a Q is often followed by a space: in pinyin that picks the first word.
///
/// A Q in the middle of typing goes straight through. A Q after a pause is kept back until it is clear what it is.
/// Both keys down together for a moment, or one of them tapped while the other stays down, is the shortcut;
/// anything else is typing, and is handed on complete and in the order it came.
/// </summary>
public sealed class Chord
{
    public enum Key { Q, Space, Other }
    public enum Fate { Pass, Keep, Drop }
    /// <summary>Fate is for the event at hand. Release hands on what was kept back, before it; Fire throws that away and is the shortcut.</summary>
    public readonly record struct Verdict(Fate Fate = Fate.Pass, bool Release = false, bool Fire = false);

    /// <summary>Fast typists press the next key before letting go of the last; the overlap is shorter than this.</summary>
    const double Together = 0.12;
    /// <summary>How soon after another key a Q still counts as typing.</summary>
    const double Typing = 0.45;
    /// <summary>How long a Q alone is kept back.</summary>
    const double Patience = 0.8;
    /// <summary>Two keys meant to go down at once can land in the wrong order by this much.</summary>
    const double Slip = 0.04;

    double? q, both;                  // when Q was kept back, and since when Space has been down with it
    double? space; bool calm;         // when Space went down, and whether that was after a pause
    bool given;                       // Space came first and has already been handed on
    double? fired; bool downQ, downSpace;
    double typed = double.NegativeInfinity;

    /// <summary>When to call Tick, if nothing else happens before.</summary>
    public double? Due => both is { } b ? b + Together : q is { } t ? t + Patience : null;

    /// <param name="plain">Without Ctrl, Alt, Shift or Win.</param>
    /// <param name="again">A key repeating because it is held.</param>
    public Verdict Press(Key k, double t, bool plain = true, bool again = false)
    {
        if (fired is { } f)
        {
            if (k == Key.Other) return default;
            if (again || t - f < 1.5 && !(k == Key.Q && downQ)) return new(Fate.Drop);
            fired = null; downQ = downSpace = false; given = false;   // the end of the last one was missed
        }
        if (k == Key.Other || !plain) { if (plain) typed = t; return HandOn(); }
        if (again) { if (q != null) return new(Fate.Drop); typed = t; return default; }
        if (k == Key.Q)
        {
            if (q != null) { typed = t; return HandOn(); }
            var slipped = space is { } s && calm && t - s < Slip;
            if (!slipped && !(t - typed > Typing)) { typed = t; return default; }
            q = t; given = slipped; both = slipped ? t : null;
            return new(Fate.Keep);
        }
        if (q != null) { both = t; return new(Fate.Keep); }
        calm = t - typed > Typing; space = t; typed = t;
        return default;
    }

    public Verdict Lift(Key k, double t)
    {
        if (fired != null && k != Key.Other)
        {
            Up(k); if (!downQ && !downSpace) fired = null;
            if (k == Key.Space && given) { given = false; return default; }
            return new(Fate.Drop);
        }
        if (k == Key.Space) space = null;
        if (q == null || k == Key.Other) return default;
        if (both is { } b && (t >= b + Together || k == Key.Q == given))   // long enough, or the second key was let go first
        {
            var v = Fire(t); Up(k);
            if (k == Key.Space && given) { given = false; return new(Fate.Pass, Fire: v.Fire); }
            return v;
        }
        typed = t; return HandOn();
    }

    public Verdict Tick(double t)
    {
        if (both is { } b && t >= b + Together) return Fire(t);   // the same sum as in Due, or rounding keeps it waiting
        if (both == null && q is { } s && t >= s + Patience) { typed = t; return HandOn(); }
        return default;
    }

    void Up(Key k) { if (k == Key.Q) downQ = false; else downSpace = false; }
    Verdict Fire(double t) { q = null; both = null; space = null; fired = t; downQ = downSpace = true; return new(Fate.Drop, Fire: true); }
    Verdict HandOn() { var r = q != null; q = null; both = null; given = false; return new(Release: r); }
}
