import Foundation

/// Tells a deliberate Q + Space from ordinary typing, where a Q is often followed by a space: in pinyin that picks the first word.
///
/// A Q in the middle of typing goes straight through. A Q after a pause is kept back until it is clear what it is.
/// Both keys down together for a moment, or one of them tapped while the other stays down, is the shortcut;
/// anything else is typing, and is handed on complete and in the order it came.
public struct Chord: Sendable {
    public enum Key: Sendable { case q, space, other }
    public enum Fate: Sendable { case pass, keep, drop }
    /// `fate` is for the event at hand. `release` hands on what was kept back, before it; `fire` throws that away and is the shortcut.
    public struct Verdict: Equatable, Sendable {
        public var fate: Fate, release: Bool, fire: Bool
        public init(fate: Fate = .pass, release: Bool = false, fire: Bool = false) { self.fate = fate; self.release = release; self.fire = fire }
    }

    /// Fast typists press the next key before letting go of the last; the overlap is shorter than this.
    static let together = 0.12
    /// How soon after another key a Q still counts as typing.
    static let typing = 0.45
    /// How long a Q alone is kept back.
    static let patience = 0.8
    /// Two keys meant to go down at once can land in the wrong order by this much.
    static let slip = 0.04

    private var q: Double?, both: Double?          // when Q was kept back, and since when Space has been down with it
    private var space: Double?, calm = false       // when Space went down, and whether that was after a pause
    private var given = false                      // Space came first and has already been handed on
    private var fired: Double?, down: Set<Key> = []
    private var typed = -Double.infinity
    public init() {}

    /// When to call `tick`, if nothing else happens before.
    public var due: Double? { both.map { $0 + Self.together } ?? q.map { $0 + Self.patience } }

    /// `plain` means without ⌘, ⌥, ⌃, ⇧ or fn; `again` is a key repeating because it is held.
    public mutating func press(_ k: Key, plain: Bool = true, again: Bool = false, at t: Double) -> Verdict {
        if let f = fired {
            if k == .other { return Verdict() }
            if again || (t - f < 1.5 && !(k == .q && down.contains(.q))) { return Verdict(fate: .drop) }
            fired = nil; down = []; given = false   // the end of the last one was missed
        }
        guard k != .other, plain else { if plain { typed = t }; return handOn() }
        if again { if q != nil { return Verdict(fate: .drop) }; typed = t; return Verdict() }
        if k == .q {
            if q != nil { typed = t; return handOn() }
            let slipped = space.map { calm && t - $0 < Self.slip } ?? false
            guard slipped || t - typed > Self.typing else { typed = t; return Verdict() }
            q = t; given = slipped; both = slipped ? t : nil
            return Verdict(fate: .keep)
        }
        if q != nil { both = t; return Verdict(fate: .keep) }
        calm = t - typed > Self.typing; space = t; typed = t
        return Verdict()
    }

    public mutating func lift(_ k: Key, at t: Double) -> Verdict {
        if fired != nil, k != .other {
            down.remove(k); if down.isEmpty { fired = nil }
            if k == .space, given { given = false; return Verdict() }
            return Verdict(fate: .drop)
        }
        if k == .space { space = nil }
        guard q != nil, k != .other else { return Verdict() }
        if let b = both, t >= b + Self.together || (k == .q) == given {   // long enough, or the second key was let go first
            let v = fire(at: t); down.remove(k); if k == .space, given { given = false; return Verdict(fate: .pass, fire: v.fire) }
            return v
        }
        typed = t; return handOn()
    }

    public mutating func tick(at t: Double) -> Verdict {
        if let b = both, t >= b + Self.together { return fire(at: t) }   // the same sum as in `due`, or rounding keeps it waiting
        if both == nil, let q, t >= q + Self.patience { typed = t; return handOn() }
        return Verdict()
    }

    private mutating func fire(at t: Double) -> Verdict { q = nil; both = nil; space = nil; fired = t; down = [.q, .space]; return Verdict(fate: .drop, fire: true) }
    private mutating func handOn() -> Verdict { let r = q != nil; q = nil; both = nil; given = false; return Verdict(release: r) }
}
