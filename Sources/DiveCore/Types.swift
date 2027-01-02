import Foundation
import CoreGraphics

/// One thing visible on screen: a control read through accessibility, or a line of recognised text.
public struct ScreenItem: Equatable, Sendable {
    public enum Source: String, Sendable { case control, text }
    public var kind: String
    public var name: String
    public var frame: CGRect
    public var source: Source
    public var secure: Bool
    public init(kind: String, name: String, frame: CGRect, source: Source = .control, secure: Bool = false) {
        self.kind = kind; self.name = name; self.frame = frame; self.source = source; self.secure = secure
    }
    public var label: String { L("\(kind) \(name)", "\(Self.english[kind] ?? kind) \(name)") }
    /// `kind` is always one of the Chinese words; this is what an English reader sees.
    static let english = ["按钮": "button", "链接": "link", "输入框": "text box", "搜索框": "search box", "开关": "switch", "选项": "option", "下拉菜单": "pop-up menu", "菜单按钮": "menu button", "菜单项": "menu item", "菜单": "menu", "标签": "tab",
                          "展开箭头": "disclosure arrow", "滑块": "slider", "文字": "text", "图片": "image", "图标": "icon", "会话": "chat"]
    /// A switch carries its state at the end of its name.
    public static func state(_ on: Bool) -> String { on ? L("（开）", " (on)") : L("（关）", " (off)") }
    /// The name of a switch without its state, and the state.
    static func apart(_ name: String) -> (bare: String, on: Bool?) {
        for (s, on) in [("（开）", true), ("（关）", false), (" (on)", true), (" (off)", false)] where name.hasSuffix(s) { return (String(name.dropLast(s.count)), on) }
        return (name, nil)
    }
    public var center: CGPoint { CGPoint(x: frame.midX, y: frame.midY) }
}

public struct WindowInfo: Equatable, Sendable {
    public var app: String
    public var title: String
    public var pid: Int32
    public var frame: CGRect
    public init(app: String, title: String, pid: Int32, frame: CGRect) {
        self.app = app; self.title = title; self.pid = pid; self.frame = frame
    }
}

/// The live picture of the screen that every lane reads from.
public struct ScreenState: Sendable {
    public var app = ""
    public var bundleID = ""
    public var windowTitle = ""
    public var windows: [WindowInfo] = []
    public var items: [ScreenItem] = []
    public var version = 0
    public var updated = Date.distantPast
    public init() {}
}

public struct KeyCombo: Equatable, Sendable {
    public var key: String
    public var mods: Set<String>
    public init(_ key: String, _ mods: Set<String> = []) { self.key = key; self.mods = mods }
    /// Parses "cmd+shift+z".
    public init?(parsing s: String) {
        let parts = s.lowercased().replacingOccurrences(of: " ", with: "").split(separator: "+").map(String.init)
        guard let k = parts.last, !k.isEmpty else { return nil }
        let names = ["command": "cmd", "⌘": "cmd", "option": "alt", "opt": "alt", "control": "ctrl"]
        self.init(k == "enter" ? "return" : k, Set(parts.dropLast().map { names[$0] ?? $0 }))
    }
}

/// Something to close: what is in front inside a window (a tab, a page, a document), a whole window, or an app.
public enum Closing: Equatable, Sendable {
    case page
    case window(WindowInfo?)   // nil is the one in front
    case app(String)
}

public enum Action: Equatable, Sendable {
    case click(ScreenItem)
    case openApp(String)
    case focusWindow(WindowInfo)
    case openURL(String)
    case key(KeyCombo)
    case type(String)
    case scroll(Int)          // positive = towards the end of the page; 6 is about three quarters of the visible part
    case volume(Int)
    case close(Closing)
    /// Dark (true) or light (false) look of the whole Mac.
    case appearance(dark: Bool)

    public var summary: String {
        switch self {
        case .click(let i):
            // Say what the press will do, so "关掉蓝牙" lines up with a switch that is on.
            if i.kind == "开关", case let (n, on?) = ScreenItem.apart(i.name) { return on ? L("关掉\(n)（现在开着）", "Turn off \(n) (now on)") : L("打开\(n)（现在关着）", "Turn on \(n) (now off)") }
            return L("点\(i.label)", i.kind == "文字" ? "Click the text “\(i.name)”" : "Click the \(i.name) \(ScreenItem.english[i.kind] ?? i.kind)")
        case .openApp(let n): return L("打开\(n)", "Open \(n)")
        case .focusWindow(let w): let t = w.title.isEmpty ? "" : " \(w.title)"; return L("切到\(w.app)\(t)", "Switch to \(w.app)\(t)")
        case .openURL(let u): return Page.shown(u)
        case .key(let k): let c = (k.mods.sorted() + [k.key]).joined(separator: "+"); return L("按键 \(c)", "Press \(c)")
        case .type(let t): let x = "“\(t.prefix(40))\(t.count > 40 ? "…" : "")”"; return L("输入\(x)", "Type \(x)")
        case .scroll(let n): return n > 0 ? L("往下滚动", "Scroll down") : L("往上滚动", "Scroll up")
        case .appearance(let dark): return dark ? L("换成深色模式", "Switch to dark mode") : L("换成浅色模式", "Switch to light mode")
        case .close(.page): return L("关闭最前面的标签页、网页、文章或文档", "Close the tab, page, article or document in front")
        case .close(.window(nil)): return L("关闭最前面的整个窗口", "Close the whole front window")
        case .close(.window(let w?)): return L("关闭\(w.app)的窗口", "Close the window of \(w.app)")
        case .close(.app(let n)): return L("退出\(n)", "Quit \(n)")
        case .volume(let n): return n > 0 ? L("调大音量", "Turn the volume up") : L("调小音量", "Turn the volume down")
        }
    }
    /// What to say when this was all there was to do. Scrolls and single keys are over before the acknowledgement is, so nothing follows it.
    public var outcome: String? {
        switch self {
        case .openApp(let n): return L("\(n)打开了", "\(n) is open")
        case .focusWindow(let w): return L("切到\(w.app)了", "\(w.app) is in front")
        case .openURL: return L("打开了", "It’s open")
        case .type: return L("写好了", "It’s written")
        case .appearance(let dark): return dark ? L("换成深色了", "Dark mode is on") : L("换成浅色了", "Light mode is on")
        case .click: return L("办好了", "Done")
        case .close(.app(let n)): return L("\(n)退出了", "\(n) has quit")
        case .close: return L("关掉了", "Closed")
        case .scroll, .key, .volume: return nil
        }
    }
}
