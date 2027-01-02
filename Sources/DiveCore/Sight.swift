import Foundation

/// What to make of the things an app says it shows.
public enum Sight {
    /// Whether the text in the picture of a window has to be read too, because the app itself tells too little.
    /// A browser with many tabs and bookmarks names dozens of buttons along its top and nothing of the page, so the middle of the window counts as well.
    public static func needsReading(_ items: [ScreenItem], window w: CGRect) -> Bool {
        if items.lazy.filter({ $0.kind != "文字" }).count < 25 { return true }
        let middle = CGRect(x: w.minX + w.width * 0.2, y: w.minY + w.height * 0.3, width: w.width * 0.6, height: w.height * 0.7)
        return items.lazy.filter { middle.contains($0.center) }.count < 6
    }

    /// The screen in words, for the slow brain, at most about `max` characters. If not all of it fits, half of the room belongs to what there is to read, so that a hundred tabs do not push the page out.
    public static func words(_ items: [ScreenItem], max: Int) -> [String] {
        var seen = Set<String>()
        let all = items.compactMap { i in seen.insert(i.label).inserted ? (text: i.label, content: i.kind == "文字") : nil }
        func size(_ content: Bool) -> Int { all.lazy.filter { $0.content == content }.reduce(0) { $0 + $1.text.count + 1 } }
        let content = size(true), rest = size(false)
        guard content + rest > max else { return all.map(\.text) }
        var room = [true: Swift.max(max / 2, max - rest), false: Swift.max(max / 2, max - content)]
        return all.filter { x in
            guard room[x.content]! > 0 else { return false }
            room[x.content]! -= x.text.count + 1; return true
        }.map(\.text)
    }
}
