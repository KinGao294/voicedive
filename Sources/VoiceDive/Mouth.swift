import AVFoundation
import DiveCore

/// Spoken replies with the system voice; warmed up at launch so the first sound is immediate.
final class Mouth: NSObject, AVSpeechSynthesizerDelegate {
    private let synth = AVSpeechSynthesizer()
    private let zh: AVSpeechSynthesisVoice?, en: AVSpeechSynthesisVoice?
    private(set) var recent = ""
    private var quietSince = Date.distantPast, asked: [ObjectIdentifier: Date] = [:]
    var enabled = true
    var onSay: ((String) -> Void)?
    var isSpeaking: Bool { synth.isSpeaking }

    override init() {
        func best(_ l: String) -> AVSpeechSynthesisVoice? {
            AVSpeechSynthesisVoice.speechVoices().filter { $0.language == l }.max { $0.quality.rawValue < $1.quality.rawValue } ?? AVSpeechSynthesisVoice(language: l)
        }
        zh = best("zh-CN"); en = best(Lang.en.speech()) ?? best("en-US")
        super.init()
        synth.delegate = self
        let u = AVSpeechUtterance(string: L("好", "OK")); u.volume = 0; u.voice = L("zh", "en") == "zh" ? zh : en; synth.speak(u)
    }
    func say(_ s: String, interrupt: Bool = false) {
        guard !s.isEmpty else { return }
        onSay?(s)
        guard enabled else { return }
        if interrupt { stop() }
        recent = String((synth.isSpeaking ? recent : "") .suffix(200)) + " " + s
        let u = AVSpeechUtterance(string: s)
        u.voice = Self.chinese(s) ? zh : en
        u.rate = 0.55
        asked[ObjectIdentifier(u)] = Date()
        synth.speak(u)
    }
    func stop() { synth.stopSpeaking(at: .immediate); quietSince = Date(); asked = [:] }
    func speechSynthesizer(_ s: AVSpeechSynthesizer, didStart u: AVSpeechUtterance) { if let t = asked.removeValue(forKey: ObjectIdentifier(u)) { Log.note("speaking \(u.speechString.count) characters, \(Int(Date().timeIntervalSince(t) * 1000)) ms after asked to") } }
    func speechSynthesizer(_ s: AVSpeechSynthesizer, didFinish u: AVSpeechUtterance) { quietSince = Date() }

    /// True when the microphone most likely picked up our own voice.
    func isEcho(_ heard: String) -> Bool {
        guard synth.isSpeaking || Date().timeIntervalSince(quietSince) < 1.2, !recent.isEmpty else { return false }
        return Echo.matches(heard, said: recent)
    }
    /// The Chinese voice reads English names as well; the English one skips Chinese, so it is only for sentences that are mostly English.
    private static func chinese(_ s: String) -> Bool {
        let han = s.unicodeScalars.lazy.filter { $0.value > 0x2E80 }.count
        return Lang.current == .zh ? han > 0 : han * 2 > s.count
    }
}
