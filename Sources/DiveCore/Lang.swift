import Foundation

/// The language the app shows, speaks and listens for.
public enum Lang: String, CaseIterable, Sendable {
    case zh, en
    @TaskLocal public static var forced: Lang?   // for tests, which run side by side
    nonisolated(unsafe) private static var chosen = Lang.zh
    public static var current: Lang { get { forced ?? chosen } set { chosen = newValue } }

    /// Chinese for a Mac set to Chinese, English for every other.
    public static func system(_ preferred: [String] = Locale.preferredLanguages) -> Lang { preferred.first?.hasPrefix("zh") == true ? .zh : .en }
    public var name: String { self == .zh ? "中文" : "English" }
    /// The kind of Chinese or English to listen for: the user's own English, if they have one.
    public func speech(_ preferred: [String] = Locale.preferredLanguages) -> String { self == .zh ? "zh-CN" : preferred.first { $0.hasPrefix("en-") && $0.count == 5 } ?? "en-US" }
}

/// The text for the current language.
public func L(_ zh: @autoclosure () -> String, _ en: @autoclosure () -> String) -> String { Lang.current == .zh ? zh() : en() }

extension String {
    /// Whether there is any Chinese, Japanese or Korean writing in it.
    public var isEastAsian: Bool { unicodeScalars.contains { $0.value > 0x2E80 } }
    /// Whether one of these words or phrases stands in it as a whole word, so that "pay" is not found in "display".
    func says(_ words: [String]) -> Bool {
        range(of: "\\b(?:\(words.map { NSRegularExpression.escapedPattern(for: $0) }.joined(separator: "|")))\\b", options: [.regularExpression, .caseInsensitive]) != nil
    }
}

/// The recogniser closes a piece of speech with a full stop at every pause, and with two or three when the sentence goes on.
public enum Punctuation {
    public static func tidy(_ s: String) -> String {
        let s = s.first.map { $0.isASCII && $0.isLowercase ? $0.uppercased() + s.dropFirst() : s } ?? s   // every piece after a pause starts small
        guard s.contains("..") || s.contains("?.") || s.contains(",.") else { return s }
        return s.replacingOccurrences(of: #"[.?!,]*\.{2,}\s*(?=[a-z])"#, with: " ", options: .regularExpression)
            .replacingOccurrences(of: #"[.,]*\.{2,}"#, with: ".", options: .regularExpression)
            .replacingOccurrences(of: #"([?!])\.+"#, with: "$1", options: .regularExpression)
    }
}
