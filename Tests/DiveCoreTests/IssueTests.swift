import Testing
import Foundation
@testable import DiveCore

/// Faults that people reported, so that they stay away.
@Suite struct ClosingTests {
    let wechat = WindowInfo(app: "微信", title: "今天的新闻", pid: 7, frame: .zero), chrome = WindowInfo(app: "Google Chrome", title: "", pid: 8, frame: .zero)
    func said(_ s: String) -> Reflex.Command? {
        Reflex.match(s, windows: [wechat, chrome], resolveApp: { ["微信": "微信", "chrome": "Google Chrome", "谷歌浏览器": "Google Chrome", "蓝牙": "蓝牙文件交换", "备忘录": "备忘录", "notes": "Notes"][$0] })?.command
    }
    @Test(arguments: ["关闭这个公众号文章。", "关闭公众号文章", "关掉这篇文章", "把这篇文章关了", "关闭网页", "关闭当前标签页", "帮我把这个网页关掉吧", "关一下这个标签页", "关闭这个文档", "把当前页面关闭", "Close this tab.", "Please close the page", "close the article", "close the browser tab"])
    func pages(_ s: String) { #expect(said(s) == .act(.close(.page))) }
    @Test(arguments: ["关闭窗口", "把这个窗口关了", "关掉当前窗口", "close the window", "Close this window, please."])
    func windows(_ s: String) { #expect(said(s) == .act(.close(.window(nil)))) }
    @Test func appsByName() {
        #expect(said("关闭微信") == .act(.close(.window(wechat))) && said("把微信关了") == .act(.close(.window(wechat))) && said("关掉微信的窗口") == .act(.close(.window(wechat))))
        #expect(said("关掉谷歌浏览器") == .act(.close(.window(chrome))) && said("close Chrome") == .act(.close(.window(chrome))))
        #expect(said("退出微信") == .act(.close(.app("微信"))) && said("把备忘录退出") == .act(.close(.app("备忘录"))) && said("Quit Notes") == .act(.close(.app("Notes"))))
    }
    /// These need a look at the screen, mean something else, or ask for the opposite.
    @Test(arguments: ["关掉", "关掉它", "关闭弹窗", "关掉蓝牙", "关闭所有标签页", "关闭其他窗口", "关闭备忘录", "关注这个公众号", "关于这篇文章", "不要关闭这个网页", "关闭这个网页上的广告", "退出登录", "退出这个群", "关机", "close it", "close friends", "don't close this tab"])
    func leftToTheModel(_ s: String) { if case .act(.close)? = said(s) { Issue.record("closed something on “\(s)”") } }
    @Test func olderPhrasesStay() {
        #expect(said("关掉深色模式") == .act(.appearance(dark: false)) && said("关闭语音回复") == .voice(false) && said("退出全屏") == .act(.key(KeyCombo("f", ["cmd", "ctrl"]))) && said("退出弹窗") == .act(.key(KeyCombo("escape"))) && said("退下") == .endSession)
    }

    /// Without it the model pressed Escape or went back, and reported that the article was closed.
    @Test func theModelIsOfferedToClose() {
        var s = ScreenState(); s.app = "微信"; s.windows = [wechat]
        func offered(_ g: String) -> [Action] { Candidates.build(goal: g, state: s).filter { if case .close = $0 { true } else { false } } }
        #expect(offered("把微信里打开的这篇文章关了") == [.close(.page), .close(.app("微信"))] && offered("关掉它") == [.close(.page)] && offered("close it") == [.close(.page)] && offered("窗口帮我关一下") == [.close(.page), .close(.window(nil))])
        for g in ["往下看看", "关注这个公众号", "别关这个网页", "打开张伟的聊天"] { #expect(offered(g).isEmpty, "\(g)") }
    }
    @Test func onlyOnTheUsersWord() {
        let w = Action.key(KeyCombo("w", ["cmd"])), q = Action.key(KeyCombo("q", ["cmd"]))
        for a in [w, q, .close(.page), .close(.app("微信"))] {
            guard case .confirm = Gate.check(a, bundleID: "x") else { Issue.record("\(a) went through unasked"); continue }
            guard case .deny = Gate.direct(a, goal: "看看这篇文章讲什么", bundleID: "x") else { Issue.record("\(a) without being told"); continue }
            #expect(Gate.check(a, bundleID: "x", userSaidIt: true) == .allow)
        }
        #expect(Gate.direct(w, goal: "关掉它", bundleID: "x") == .allow && Gate.direct(.close(.page), goal: "Close it", bundleID: "x") == .allow && Gate.direct(q, goal: "关掉这个软件", bundleID: "x") == .allow)
        guard case .deny = Gate.direct(q, goal: "关掉这个网页", bundleID: "x") else { Issue.record("quit the whole browser"); return }
        // "Close it" is no yes to what a window asks back.
        guard case .deny = Gate.direct(.click(ScreenItem(kind: "按钮", name: "删除", frame: .zero)), goal: "关掉它", bundleID: "x") else { Issue.record("deleted"); return }
    }
}

@Suite struct SightTests {
    let window = CGRect(x: 0, y: 0, width: 1500, height: 960)
    func row(_ kind: String, _ n: Int, y: CGFloat, _ name: String) -> [ScreenItem] { (0..<n).map { ScreenItem(kind: kind, name: "\(name)\($0)", frame: CGRect(x: 20 + CGFloat($0) * 1400 / CGFloat(n), y: y, width: 30, height: 20)) } }
    /// Thirty tabs and a row of bookmarks are many buttons, and not one of them says what is on the page.
    @Test func aBrowserWithManyTabsStillHasItsPageRead() {
        let top = row("标签", 30, y: 15, "网页") + row("按钮", 12, y: 80, "书签")
        #expect(Sight.needsReading(top, window: window))
        #expect(Sight.needsReading(top.map { var i = $0; i.frame.origin.x += 1700; i.frame.origin.y += 300; return i }, window: window.offsetBy(dx: 1700, dy: 300)))
        #expect(!Sight.needsReading(top + (0..<12).map { ScreenItem(kind: "文字", name: "段落\($0)", frame: CGRect(x: 400, y: 320 + CGFloat($0) * 40, width: 700, height: 30)) }, window: window))
        #expect(Sight.needsReading(row("按钮", 5, y: 500, "大"), window: window))
    }
    @Test func aHundredTabsDoNotPushThePageOut() {
        let tabs = row("标签", 100, y: 15, "一个标题相当长的网页，讲的是别的事情，编号是"), page = (0..<60).map { ScreenItem(kind: "文字", name: "正文的第\($0)行，说的是这一页真正的内容", frame: CGRect(x: 300, y: 200, width: 700, height: 20), source: .text) }
        let w = Sight.words(tabs + page, max: 2000)
        #expect(w.filter { $0.contains("正文") }.count >= 40 && w.contains { $0.contains("标题") } && w.reduce(0) { $0 + $1.count + 1 } < 2100)
        #expect(w.first == tabs[0].label)   // in the order of the screen
        #expect(Sight.words(tabs + page, max: 100_000).count == 160 && Sight.words(page + page, max: 100_000).count == 60)
        #expect(Sight.words(Array(tabs.prefix(3)) + page, max: 900).filter { $0.contains("标题") }.count == 3)   // what one side does not need, the other gets
    }
}
