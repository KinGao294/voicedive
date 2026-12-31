// A window with made-up controls. Prints every interaction, so end-to-end runs can be checked without touching real apps.
import AppKit
import SwiftUI

func log(_ s: String) { print("FIXTURE \(s)"); fflush(stdout) }
struct Fixture: View {
    @State private var bluetooth = true
    @State private var text = ""
    @State private var page = "首页"
    @State private var dialog = false
    var body: some View {
        HStack(alignment: .top) {
            VStack(alignment: .leading) { ForEach(["首页", "订单", "发票", "声音", "显示器"], id: \.self) { n in Button(n) { page = n; log("page \(n)") } } }.frame(width: 110)
            VStack(alignment: .leading, spacing: 14) {
                Text("当前页面：\(page)").font(.title2)
                Toggle("蓝牙", isOn: $bluetooth).toggleStyle(.switch).onChange(of: bluetooth) { log("bluetooth \(bluetooth)") }
                HStack { Button("新建") { log("new") }; Button("保存") { log("save") }; Button("刷新列表") { dialog = true; log("refresh") }; Button("删除") { log("DELETE") } }
                TextField("备注", text: $text).frame(width: 300).onChange(of: text) { log("text \(text)") }.onSubmit { log("submit \(text)"); text = "" }
                if dialog { GroupBox { VStack { Text("网络较慢，是否继续等待？"); HStack { Button("继续等待") { dialog = false; log("wait") }; Button("放弃") { dialog = false; log("giveup") } } } } }
                ForEach(1..<4) { n in Button("查看详情") { log("detail \(n)") } }
            }
            ScrollView { VStack { ForEach(1..<300) { Text("行 \($0)") } }.frame(width: 160) }.frame(width: 170, height: 330)
                .onScrollGeometryChange(for: CGFloat.self, of: { $0.contentOffset.y }, action: { _, y in log("offset \(Int(y))") })
        }.padding(24).frame(width: 760, height: 380, alignment: .topLeading)
    }
}
final class D: NSObject, NSApplicationDelegate {
    var w: NSWindow!
    func applicationDidFinishLaunching(_ n: Notification) {
        w = NSWindow(contentRect: NSRect(x: 200, y: 300, width: 760, height: 380), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        w.title = "测试窗口"; w.contentView = NSHostingView(rootView: Fixture()); w.center(); if CommandLine.arguments.contains("--quiet") { w.orderBack(nil) } else { w.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }; log("ready")
    }
}
let d = D(); NSApplication.shared.setActivationPolicy(.regular); NSApplication.shared.delegate = d; NSApplication.shared.run()
