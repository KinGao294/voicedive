import Foundation
import NaturalLanguage

/// The memory document: a plain Markdown file the user can read and edit.
/// A bullet "听到的 = 正确写法" is a word; every other bullet is something to keep in mind. Other lines are left alone.
public struct Notebook: Equatable, Sendable {
    public struct Word: Equatable, Sendable {
        public var heard: String, means: String
        public init(_ heard: String, _ means: String) { self.heard = heard; self.means = means }
    }
    public private(set) var text: String
    public private(set) var words: [Word] = []
    public private(set) var facts: [String] = []
    /// What is said the moment a request is heard: the bullet "应声：…".
    public private(set) var ack: String?
    /// Seconds of quiet that end a sentence: the bullet "停顿：1.0 秒".
    public private(set) var pause: Double?
    private var sounds: [[String]] = []

    public static var blank: String { L("""
    # VoiceDive 的记忆

    这份文档可以直接改，保存后下一句话就生效。说“记住……”会往这里加一条，说“忘掉……”会删掉一条。
    每次请教模型时，这里的内容会一起发过去，所以不要写密码。

    ## 常用词（听到的 = 正确写法）

    ## 记住的事

    """, """
    # VoiceDive’s memory

    You can edit this document; changes take effect with your next sentence. Say “Remember …” to add a line and “Forget …” to remove one.
    Everything here is sent along whenever a model is asked, so do not write passwords in it.

    ## Words (heard = correct)

    ## Things to remember

    """) }
    /// The sections entries go into, by either name: a document may have been started in the other language.
    private enum Section { case words, facts, manner
        var names: [String] { switch self { case .words: ["常用词", "Words"]; case .facts: ["记住的事", "Things to remember"]; case .manner: ["说话方式", "Manner"] } }
        var name: String { L(names[0], names[1]) }
    }
    /// Chinese says in twelve characters what takes English thirty.
    private static func short(_ s: String) -> Bool { !s.isEmpty && s.count <= (s.isEastAsian ? 12 : 30) }

    public init(_ text: String = Notebook.blank) { self.text = text; parse() }

    private static func bullet(_ line: String) -> String? {
        let l = line.trimmingCharacters(in: .whitespaces)
        // TextEdit turns a typed hyphen into a dash.
        guard l.hasPrefix("- ") || l.hasPrefix("* ") || ["—", "–", "•"].contains(where: l.hasPrefix) else { return nil }
        let b = l.drop { "-*—–•".contains($0) }.trimmingCharacters(in: .whitespaces)
        return b.isEmpty ? nil : b
    }
    private static func word(_ b: String) -> Word? {
        let p = b.replacingOccurrences(of: "＝", with: "=").components(separatedBy: "=").map { $0.trimmingCharacters(in: .whitespaces) }
        return p.count == 2 && short(p[0]) && (1...40).contains(p[1].count) ? Word(p[0], p[1]) : nil
    }
    private static func ackLine(_ b: String) -> String? { afterAck(b).flatMap { short($0) && !vague($0) ? $0 : nil } }
    private static func afterAck(_ b: String) -> String? { ["应声：", "应声:", "Acknowledge with:"].first(where: b.hasPrefix).map { b.dropFirst($0.count).trimmingCharacters(in: .whitespaces) } }
    /// "语音回复要说话" asks for a voice; it does not name "话" as the thing to say.
    private static func vague(_ a: String) -> Bool { ["话", "说话", "句话", "一句话", "一句", "一声", "一下", "一遍", "出来", "什么", "语音", "声音", "出声", "回复", "回话", "我", "给我听", "something", "out loud", "a word"].contains(a.lowercased().trimmingCharacters(in: Reflex.punctuation)) }
    /// "收到指令后，立即语音回复「奴才遵旨」", also when the user wrote it into the document by hand.
    private static func ackRule(_ s: String) -> String? {
        guard let a = groups(s, #"^(?:以后|每次|你|请|记住|，|,|\s)*(?:收到|听到|接到|听见)[^「“"『]{0,16}?(?:回复|回答|回应|应声|回话|说|答|应)(?:我|一声|一句|道)?[：:，,\s]*[「“"『]([^」”"』]{1,12})[」”"』](?:就行|即可)?[。.！!]?$"#)?[1] else { return nil }
        return short(a) && !vague(a) ? a : nil
    }
    private static func pauseLine(_ b: String) -> Double? {
        guard let p = ["停顿：", "停顿:", "Pause:"].first(where: b.hasPrefix) else { return nil }
        return Double(b.dropFirst(p.count).filter { $0.isNumber || $0 == "." }).map { min(3, max(0.4, $0)) }
    }
    private mutating func parse() {
        words = []; facts = []; ack = nil; pause = nil
        var rule: String?
        for b in text.components(separatedBy: "\n").compactMap(Self.bullet) { if let a = Self.ackLine(b) { ack = a } else if let a = Self.ackRule(b) { rule = a } else if Self.afterAck(b).map(Self.vague) == true { continue } else if let p = Self.pauseLine(b) { pause = p } else if let w = Self.word(b) { words.append(w) } else { facts.append(b) } }
        ack = ack ?? rule
        words.sort { $0.heard.count > $1.heard.count }
        sounds = words.map { Self.sounds($0.heard) }
    }

    // MARK: changing

    static let secrets = ["密码", "口令", "验证码", "密钥", "私钥", "银行卡号", "password", "passcode", "api key", "secret", "token", "pin code", "card number"]
    public static func isSecret(_ s: String) -> Bool { let l = s.lowercased(); return secrets.contains { l.contains($0) } }

    private mutating func insert(_ line: String, under section: Section) {
        var l = text.components(separatedBy: "\n")
        if let h = l.firstIndex(where: { l in l.hasPrefix("##") && section.names.contains { l.contains($0) } }) {
            let end = l[(h + 1)...].firstIndex { $0.hasPrefix("#") } ?? l.count
            let at = (l[(h + 1)..<end].lastIndex { !$0.trimmingCharacters(in: .whitespaces).isEmpty } ?? h) + 1
            l.insert("- " + line, at: at)
        } else { l += ["", "## \(section.name)", "- " + line] }
        text = l.joined(separator: "\n"); parse()
    }
    /// Adds a word, replacing what the same sound meant before.
    @discardableResult public mutating func learn(_ w: Word) -> Bool {
        guard Self.word("\(w.heard) = \(w.means)") == w, !Self.isSecret(w.heard + w.means) else { return false }
        drop { Self.word($0)?.heard == w.heard }
        insert("\(w.heard) = \(w.means)", under: .words); return true
    }
    @discardableResult public mutating func wait(_ seconds: Double) -> Bool {
        drop { Self.pauseLine($0) != nil }
        insert(String(format: L("停顿：%.1f 秒", "Pause: %.1f s"), min(3, max(0.4, seconds))), under: .manner); return true
    }
    @discardableResult public mutating func answer(with a: String) -> Bool {
        guard Self.ackLine("应声：\(a)") == a, !a.contains("\n"), !Self.isSecret(a) else { return false }
        drop { Self.afterAck($0) != nil || Self.ackRule($0) != nil }
        insert(L("应声：\(a)", "Acknowledge with: \(a)"), under: .manner); return true
    }
    @discardableResult public mutating func remember(_ fact: String) -> Bool {
        let f = fact.replacingOccurrences(of: "\n", with: " ").trimmingCharacters(in: .whitespaces)
        guard !f.isEmpty, f.count <= 200, !Self.isSecret(f) else { return false }
        if let w = Self.word(f) { return learn(w) }
        if let a = Self.ackLine(f) ?? Self.ackRule(f) { return answer(with: a) }
        if !facts.contains(f) { insert(f, under: .facts) }
        return true
    }
    private mutating func drop(_ match: (String) -> Bool) {
        text = text.components(separatedBy: "\n").filter { Self.bullet($0).map { !match($0) } ?? true }.joined(separator: "\n"); parse()
    }
    /// Removes the one entry that fits best and returns it.
    public mutating func forget(_ about: String) -> String? {
        let g = Candidates.bigrams(about), low = about.lowercased(), all = words.map { "\($0.heard) = \($0.means)" } + facts
        let best = all.map { b in (b, b.lowercased().contains(low) || low.contains(b.lowercased()) ? 2 : Double(g.intersection(Candidates.bigrams(b)).count) / Double(max(1, min(g.count, Candidates.bigrams(b).count)))) }.max { $0.1 < $1.1 }
        guard let best, best.1 >= 0.5 else { return nil }
        let w = Self.word(best.0)
        drop { $0 == best.0 || (w != nil && Self.word($0) == w) }
        return best.0
    }

    // MARK: reading the user's words

    /// Whether the user is asking to have something remembered or forgotten. Nothing is written without this.
    public static func isAsked(_ s: String) -> Bool { ["记住", "记着", "记得", "记一下", "记下", "别忘", "以后", "下次", "忘掉", "忘了", "忘记", "别记", "不用记", "改成", "改说", "换成", "应声", "=", "＝"].contains { s.contains($0) } || s.says(["remember", "forget", "from now on", "next time", "keep in mind", "note that", "instead of", "always", "never", "change", "acknowledge", "when I say"]) }
    /// A sentence that is about the memory itself, so there is nothing on screen to look for.
    public static func isDirect(_ s: String) -> Bool { let t = Reflex.normalize(s); return ["记住", "你记", "你要记", "你给我记", "别忘了", "忘掉", "你忘掉", "不用记", "别记", "remember", "forget", "dontforget", "keepinmind"].contains { t.hasPrefix($0) } || ["记住", "记着", "忘掉"].contains { t.hasSuffix($0) } }

    /// "记住，古罗伯就是 Grok Bot", "古罗伯 = Grok Bot" or "请记住，我语音让你打开欧卡时是 Orca", understood without a model.
    public static func taught(_ s: String) -> Word? {
        if !s.isEastAsian { return taughtEnglish(s) }
        let pattern = #"^(?:请|你|要|帮我|给我)*(记住|记一下|记下|记着)?[，,:：\s]*[“"]?([^=＝，,]{1,28}?)[”"]?[，,\s]*(?:那?就|我?(?:其实|指|说|要|想)的|意思|打开的|要打开的|你|应该|要|去|给我)*(=|＝|等于|就是|是指|指的是|是|打开|写成|写作)\s*(?:打开|启动)?\s*[“"]?([A-Za-z][A-Za-z0-9 .+\-]{0,39}?)[”"]?[。.！!]?$"#
        guard let p = groups(s, pattern), let how = p[3], let right = p[4], var left = p[2], !left.trimmingCharacters(in: .whitespaces).hasSuffix("不") else { return nil }   // "A 不等于 B" teaches the opposite
        // What comes before the word itself: "以后", "我说", "我语音让你打开".
        var explained = false
        if let g = groups(left, #"^((?:以后|下次|每次|当|如果|只要|要是)*)((?:我(?:再|要是|如果)?(?:用?语音)?(?:对你|跟你)?(?:说的|说|让你|叫你|要你|喊的|喊|讲的|讲|念的|念|提到)+)?)(?:去|帮我|给我)*(打开|启动|切换到|切到|开启)?[“"]?"#) {
            explained = g[2]?.isEmpty == false
            if explained || g[1]?.isEmpty == false || g[3] != nil { left = String(left.dropFirst(g[0]!.count)) }
        }
        for end in ["的时候", "的时", "时候", "时", "的话", "这个词"] where left.hasSuffix(end) && left.count > end.count { left.removeLast(end.count); break }
        left = left.trimmingCharacters(in: CharacterSet(charactersIn: "“”\" "))
        // "我老板是 Tom" is something to remember, not a word to correct; so is anything said without being told to.
        guard p[1] != nil || ["=", "＝"].contains(how) || explained && s.contains("以后"), how != "打开" || explained, left.isEastAsian, short(left), !["我", "你", "的", "这", "那"].contains(where: left.hasPrefix) else { return nil }
        return Word(left, right)
    }
    /// "Grok Bot 不等于 Grok Build", "Grok Bot is not Grok Build": two names that must not be taken for each other.
    public static func different(_ s: String) -> (String, String)? {
        let name = #"([A-Za-z](?:[A-Za-z0-9.+]*[A-Za-z0-9+])?(?: (?:[A-Za-z0-9.+]*[A-Za-z0-9+])){0,2}?)"#
        for p in [#"^(?:请|你|要|给我|记住|记着|，|,|：|:|\s)*"# + name + #"\s*(?:不是|不等于|≠|并不是|可不是)\s*"# + name + #"[，,。.！!\s]*(?:别|不要|不能)?(?:再)?(?:打开错|开错|弄错|弄混|搞错|搞混|混)?了?[。.！!]?$"#, #"(?i)^(?:please\s+)?(?:remember[,:]?\s+(?:that\s+)?)?"# + name + #"\s+(?:is not|isn['’]t|does not mean|doesn['’]t mean)\s+"# + name + "[.!]?$"] {
            if let g = groups(s, p), let a = g[1], let b = g[2], a.lowercased() != b.lowercased() { return (a, b) }
        }
        return nil
    }
    /// Removes every word entry that turns one of the two into the other, and notes that they differ.
    @discardableResult public mutating func keepApart(_ a: String, _ b: String) -> Bool {
        let two = Set([a.lowercased(), b.lowercased()])
        drop { Self.word($0).map { [$0.heard.lowercased(), $0.means.lowercased()] }.map { Set($0) == two } ?? false }
        if !facts.contains(where: { f in two.allSatisfy { f.lowercased().contains($0) } }) { return remember(L("\(a) 和 \(b) 是两个应用，不能弄混", "\(a) and \(b) are two different apps")) }
        return true
    }
    /// All groups of the first match, the whole match first.
    private static func groups(_ s: String, _ pattern: String) -> [String?]? {
        guard let re = try? NSRegularExpression(pattern: pattern), let m = re.firstMatch(in: s, range: NSRange(s.startIndex..., in: s)) else { return nil }
        return (0..<m.numberOfRanges).map { Range(m.range(at: $0), in: s).map { String(s[$0]) } }
    }

    /// The pieces that the first fitting pattern picks out.
    private static func pieces(_ s: String, _ patterns: [String]) -> [String]? {
        for p in patterns {
            guard let re = try? NSRegularExpression(pattern: p, options: .caseInsensitive), let m = re.firstMatch(in: s, range: NSRange(s.startIndex..., in: s)) else { continue }
            return (1..<m.numberOfRanges).compactMap { Range(m.range(at: $0), in: s).map { s[$0].trimmingCharacters(in: .whitespaces) } }
        }
        return nil
    }
    private static let quoted = #"[“"]?(.{1,30}?)[”"]?"#, end = "[.!]?$"
    /// "When I say rock bot, I mean Grok Bot", "when I say notepad, open TextEdit", "remember that rock bot means Grok Bot", "rock bot = Grok Bot".
    private static func taughtEnglish(_ s: String) -> Word? {
        guard let p = pieces(s, [#"^(?:please\s+)?(?:remember[,.:]*\s+(?:that\s+)?)?when(?:ever)? i say\s+(?:open\s+)?\#(quoted)[,.;]*\s+(?:please\s+|you\s+|just\s+)*(?:i mean|it means|that means|write|open|launch|start)\s+\#(quoted)\#(end)"#, #"^(?:please\s+)?remember[,:]?\s+(?:that\s+)?\#(quoted)\s+(?:means|is spelled|is written|stands for)\s+\#(quoted)\#(end)"#, #"^\#(quoted)\s*[=＝]\s*\#(quoted)\#(end)"#]), p.count == 2 else { return nil }
        return Word(p[0], p[1])
    }
    /// "Say aye aye instead of OK", "change OK to aye aye".
    private static func ackEnglish(_ s: String, _ now: String?) -> String? {
        let ok = #"[“"]?(?:"# + (["ok", "okay"] + [now, usualAck].compactMap { $0 }.map(NSRegularExpression.escapedPattern)).joined(separator: "|") + #")[”"]?"#, lead = #"^(?:please\s+|from now on,?\s+|remember to\s+)*"#
        return pieces(s, [lead + #"say\s+\#(quoted)\s+instead of\s+(?:saying\s+)?\#(ok)\#(end)"#, lead + #"(?:instead of|don['’]t say)\s+(?:saying\s+)?\#(ok),?\s+say\s+\#(quoted)\#(end)"#, lead + #"(?:change|replace)\s+\#(ok)\s+(?:to|with)\s+\#(quoted)\#(end)"#, lead + #"acknowledge\s+(?:me\s+)?with[,.:]?\s+\#(quoted)\#(end)"#,
                          #"^(?:please\s+)?from now on[,.]?\s+(?:please\s+)?(?:(?:always\s+)?(?:answer|reply|respond)\s+(?:me\s+)?with|say)[,.:]?\s+\#(quoted)\#(end)"#])?.first.map { $0.prefix(1).uppercased() + $0.dropFirst() }   // it is shown as a sentence
    }

    /// Said the moment a request is heard, unless the user has chosen something else.
    public static var usualAck: String { L("奴才遵旨", "As you wish") }
    /// A few to pick from in the menu; anything else can be typed or said.
    public static var acks: [String] { Lang.current == .zh ? [usualAck, "好的老板", "遵命，董事长", "收到", "好"] : [usualAck, "Yes, boss", "Aye aye, captain", "On it", "OK"] }
    /// "把好改成奴才遵旨", "以后应声说好的老板" or "把奴才遵旨改成遵命董事长", understood without a model. `now` is what is said at present.
    public static func ackTaught(_ s: String, now: String? = nil) -> String? {
        if !s.isEastAsian { return ackEnglish(s, now) }
        let old = (["好的?"] + [now, usualAck].compactMap { $0 }.map(NSRegularExpression.escapedPattern)).joined(separator: "|")
        let pattern = #"^(?:记住|以后|你|请|，|,|\s)*(?:(?:把|将)?(?:应声|语音回复|回话|回应)(?:用语|的时候|时|的话)?[^改换说]{0,6}|(?:把|别说|不要说|不要再说)[“"]?(?:\#(old))[”"]?[，,\s]*)(?:都|就|要)*(?:改成|换成|改为|换为|改说|说成|说)[：:\s]*[“"「]?([^“”"「」。！!]{1,12})[”"」]?[。！!]?$"#
        return ackRule(s) ?? groups(s, pattern)?[1].map { $0.trimmingCharacters(in: .whitespaces) }.flatMap { vague($0) ? nil : $0 }
    }
    /// "别抢话" asks for more patience (+1), "反应快一点" for less (-1).
    public static func patience(_ s: String) -> Int {
        let t = Reflex.normalize(s)
        guard t.count <= (s.isEastAsian ? 14 : 30) else { return 0 }
        if ["抢话", "插嘴", "等我说完", "等我讲完", "多等一会", "多等我一会", "慢点回", "letmefinish", "dontinterrupt", "stopinterrupting", "dontcutmeoff", "waituntilimdone", "waittillimdone"].contains(where: { t.contains($0) }) { return 1 }
        return ["反应快一点", "反应快点", "回得快一点", "不用等那么久", "别等那么久", "respondfaster", "answerfaster", "replyfaster", "dontwaitsolong"].contains { t.contains($0) } ? -1 : 0
    }
    /// The word entry named in "忘掉古罗伯", by either side.
    public func namedToForget(_ s: String) -> Word? {
        let t = Reflex.normalize(s)
        guard let p = ["忘掉", "你忘掉", "不用记", "别记", "把", "forgetabout", "forget"].first(where: { t.hasPrefix($0) }) else { return nil }
        var x = String(t.dropFirst(p.count)); if p == "把" { guard x.hasSuffix("忘掉") else { return nil }; x.removeLast(2) }
        return words.first { Reflex.normalize($0.heard) == x || Reflex.normalize($0.means) == x }
    }
    /// Whether a reply claims that the memory was changed.
    public static func claimsChange(_ s: String) -> Bool { ["记住了", "已记住", "记下了", "记好了", "忘掉了", "忘了", "已经忘", "已忘", "删掉了", "已删除"].contains { s.contains($0) } || s.says(["remembered", "I’ll remember", "I'll remember", "I will remember", "noted", "forgotten", "I forgot", "removed", "saved"]) }

    // MARK: correcting what was heard

    /// One pinyin syllable without tone per Chinese character; other characters stand for themselves.
    static func sounds(_ s: String) -> [String] {
        s.lowercased().map { c in
            guard c.unicodeScalars.first!.value > 0x2E80 else { return String(c) }
            let m = NSMutableString(string: String(c)); CFStringTransform(m, nil, kCFStringTransformMandarinLatin, false); CFStringTransform(m, nil, kCFStringTransformStripDiacritics, false)
            var p = m as String
            for (a, b) in [("zh", "z"), ("ch", "c"), ("sh", "s"), ("ang", "an"), ("eng", "en"), ("ing", "in")] { p = p.replacingOccurrences(of: a, with: b) }
            return p
        }
    }
    /// Writes the user's own words the way they want them, including other characters with the same sound.
    public func correct(_ s: String) -> String {
        guard !words.isEmpty, !s.isEmpty else { return s }
        var out = s
        for (n, w) in words.enumerated() {
            if w.heard.isEastAsian { out = out.replacingOccurrences(of: w.heard, with: w.means, options: .caseInsensitive) }
            else { out = out.replacingOccurrences(of: "(?<![A-Za-z0-9])" + NSRegularExpression.escapedPattern(for: w.heard) + "(?![A-Za-z0-9])", with: NSRegularExpression.escapedTemplate(for: w.means), options: [.regularExpression, .caseInsensitive]) }   // "rock" is not in "rocket"
            let want = sounds[n]
            guard want.count >= 2, w.heard.unicodeScalars.allSatisfy({ $0.value > 0x2E80 }) else { continue }
            while let r = Self.find(want, in: out) { out.replaceSubrange(r, with: w.means) }
        }
        return out
    }
    /// The same sounds between word boundaries. From three syllables on, one may differ if it starts alike ("古萝卜" for "古罗伯").
    private static func find(_ want: [String], in s: String) -> Range<String.Index>? {
        let have = sounds(s), idx = Array(s.indices) + [s.endIndex]
        guard have.count >= want.count else { return nil }
        var edges: Set<String.Index>?
        for i in 0...(have.count - want.count) {
            var off = 0, ok = true
            for j in want.indices where have[i + j] != want[j] {
                off += 1
                if want.count < 3 || off > 1 || have[i + j].count < 2 || have[i + j].first != want[j].first { ok = false; break }
            }
            guard ok else { continue }
            if edges == nil {
                let t = NLTokenizer(unit: .word); t.string = s; t.setLanguage(.simplifiedChinese)
                edges = Set(t.tokens(for: s.startIndex..<s.endIndex).flatMap { [$0.lowerBound, $0.upperBound] }).union([s.startIndex, s.endIndex])
            }
            if edges!.contains(idx[i]), edges!.contains(idx[i + want.count]) { return idx[i]..<idx[i + want.count] }
        }
        return nil
    }
}
