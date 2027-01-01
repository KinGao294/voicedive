import Foundation

/// Time, tokens and money: of one session, or of many together.
public struct Usage: Codable, Sendable, Equatable {
    public var tokens = 0, cost = 0.0, seconds = 0.0, sessions = 0
    public init(tokens: Int = 0, cost: Double = 0, seconds: Double = 0, sessions: Int = 0) { self.tokens = tokens; self.cost = cost; self.seconds = seconds; self.sessions = sessions }
    /// Reads the "usage" part of a model's answer. The two kinds of model name their tokens differently.
    public init(answer: [String: Any]) {
        guard let u = answer["usage"] as? [String: Any] else { return }
        func n(_ k: String) -> Int? { (u[k] as? NSNumber)?.intValue }
        tokens = n("total_tokens") ?? (n("prompt_tokens") ?? n("input_tokens") ?? 0) + (n("completion_tokens") ?? n("output_tokens") ?? 0)
        cost = (u["cost"] as? NSNumber)?.doubleValue ?? 0
    }
    /// Figures that are missing count as zero, so that a file from another version still opens.
    public init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        tokens = try c.decodeIfPresent(Int.self, forKey: .tokens) ?? 0; cost = try c.decodeIfPresent(Double.self, forKey: .cost) ?? 0
        seconds = try c.decodeIfPresent(Double.self, forKey: .seconds) ?? 0; sessions = try c.decodeIfPresent(Int.self, forKey: .sessions) ?? 0
    }
    public static func += (a: inout Usage, b: Usage) { a.tokens += b.tokens; a.cost += b.cost; a.seconds += b.seconds; a.sessions += b.sessions }

    public var money: String { String(format: cost < 1 ? "$%.4f" : "$%.2f", cost) }
    public var amount: String {
        let n = Double(tokens)
        if Lang.current == .zh { return tokens < 10_000 ? "\(tokens)" : String(format: "%.1f 万", n / 10_000) }
        return tokens < 1000 ? "\(tokens)" : tokens < 1_000_000 ? String(format: "%.1fK", n / 1000) : String(format: "%.1fM", n / 1_000_000)
    }
    /// 03:12, or 1:03:12 from an hour on.
    public var clock: String { let s = Int(seconds); return s < 3600 ? String(format: "%02d:%02d", s / 60, s % 60) : String(format: "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) }
    private var span: String {
        let s = Int(seconds), m = s / 60
        return s < 60 ? L("\(s) 秒", "\(s) s") : m < 60 ? L("\(m) 分钟", "\(m) min") : L("\(m / 60) 小时 \(m % 60) 分", "\(m / 60) h \(m % 60) min")
    }
    /// Only OpenRouter says what an answer cost; without a price none is shown.
    private var spent: String { L("\(amount) token", "\(amount) tokens") + (cost > 0 ? " · \(money)" : "") }
    /// The shortest form: what it cost, or how much it was when nobody said the price.
    public var short: String { cost > 0 ? "\(clock) · \(money)" : text }
    /// One session, with a running clock.
    public var text: String { tokens > 0 ? "\(clock) · \(spent)" : clock }
    /// Many sessions.
    public var summary: String { sessions == 0 ? L("还没用过", "Not used") : L("\(sessions) 次 · ", sessions == 1 ? "1 session · " : "\(sessions) sessions · ") + "\(span) · \(spent)" }
}

/// What was used on each day. Figures only; nothing about what was said or done.
public struct Ledger: Sendable, Equatable {
    public private(set) var days: [String: Usage] = [:]
    public init() {}
    static func day(_ d: Date, _ zone: TimeZone) -> String {
        var c = Calendar(identifier: .gregorian); c.timeZone = zone; let p = c.dateComponents([.year, .month, .day], from: d)
        return String(format: "%04d-%02d-%02d", p.year!, p.month!, p.day!)
    }
    public mutating func add(_ u: Usage, on d: Date = .now, zone: TimeZone = .current) { guard u != Usage() else { return }; days[Self.day(d, zone), default: Usage()] += u }
    /// The last so many days, today among them; without a number, everything.
    public func total(days n: Int? = nil, until d: Date = .now, zone: TimeZone = .current) -> Usage {
        var c = Calendar(identifier: .gregorian); c.timeZone = zone
        let first = n.flatMap { c.date(byAdding: .day, value: 1 - $0, to: d) }.map { Self.day($0, zone) } ?? ""
        var t = Usage(); for (k, u) in days where k >= first { t += u }; return t
    }

    /// Reads the file. One that cannot be read is put aside rather than written over.
    public init(file: URL) {
        guard let d = try? Data(contentsOf: file) else { return }
        if let r = try? JSONDecoder().decode([String: Usage].self, from: d) { days = r; return }
        let aside = file.deletingPathExtension().appendingPathExtension("damaged-\(Int(Date.now.timeIntervalSince1970)).json")
        try? FileManager.default.moveItem(at: file, to: aside)
    }
    public func write(to file: URL) throws {
        let e = JSONEncoder(); e.outputFormatting = [.prettyPrinted, .sortedKeys]
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try e.encode(days).write(to: file, options: .atomic)
    }
}
