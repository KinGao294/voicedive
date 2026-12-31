#if DEBUG || FILM
import AVFoundation
import Combine
import DiveCore

/// For filming the app at work: sentences come from recordings instead of the microphone, and what happens is written down with the time.
/// Left out of the app that people get, where it would let other programs speak for the user.
///
/// `VOICEDIVE_FILM=<folder>`: every `.wav` that appears there is played into the recogniser in real time; `events.txt` collects what was heard, said and done; `Memory.md` is the memory document.
enum Film {
    static let folder = ProcessInfo.processInfo.environment["VOICEDIVE_FILM"].map { URL(fileURLWithPath: $0) }
    nonisolated(unsafe) private static var keep: Set<AnyCancellable> = []
    private static let q = DispatchQueue(label: "film")
    static func note(_ what: String, _ s: String) {
        guard let f = folder?.appending(path: "events.txt") else { return }
        let line = String(format: "%.3f\t%@\t%@\n", Date().timeIntervalSince1970, what, s.replacingOccurrences(of: "\n", with: " "))
        q.async { if let h = try? FileHandle(forWritingTo: f) { _ = try? h.seekToEnd(); try? h.write(contentsOf: Data(line.utf8)); try? h.close() } else { try? Data(line.utf8).write(to: f) } }
    }
    @MainActor static func watch(_ a: Agent) {
        guard folder != nil else { return }
        a.mouth.onSay = { note("say", $0) }
        a.$mode.removeDuplicates().sink { note("mode", "\($0)") }.store(in: &keep)
        a.$heard.removeDuplicates().sink { note("heard", $0) }.store(in: &keep)
        a.$reply.removeDuplicates().sink { note("reply", $0) }.store(in: &keep)
    }
    /// Feeds the recogniser from the folder, and silence in between.
    static func play(into ear: Ear, _ f: AVAudioFormat, while on: @escaping () -> Bool) {
        guard let folder, let mono = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: 24000, channels: 1, interleaved: false), let conv = AVAudioConverter(from: mono, to: f) else { return }
        let step: AVAudioFrameCount = 480   // 20 ms
        Thread.detachNewThread {
            var file: AVAudioFile?, n = 0.0; let t0 = CACurrentMediaTime()
            while on() {
                if file == nil, Int(n) % 5 == 0, let next = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil))?.filter({ $0.pathExtension == "wav" }).min(by: { $0.path < $1.path }) {
                    let taken = next.deletingPathExtension().appendingPathExtension("played"); try? FileManager.default.removeItem(at: taken); try? FileManager.default.moveItem(at: next, to: taken)
                    file = try? AVAudioFile(forReading: taken); note("voice", next.deletingPathExtension().lastPathComponent)
                }
                let b = AVAudioPCMBuffer(pcmFormat: mono, frameCapacity: step)!
                if let g = file, g.framePosition < g.length, (try? g.read(into: b, frameCount: step)) != nil { if b.frameLength < step { b.frameLength = step } } else { if file != nil { note("silence", ""); file = nil }; b.frameLength = step }
                ear.push(b, conv, f); n += 1
                Thread.sleep(forTimeInterval: max(0, t0 + n * 0.02 - CACurrentMediaTime()))
            }
        }
    }
}
#endif
