import SwiftUI
import DiveCore

/// Which model services there are and which one is in use. OpenRouter is always there and is the default; others can be added, changed and removed.
struct Models: View {
    @ObservedObject var setup: Setup
    @ObservedObject var link: Link
    let close: () -> Void
    @State private var own: [APIProfile] = []
    @State private var locked = false
    var body: some View {
        VStack(spacing: 0) {
            Heading(L("模型配置", "Models"), L("默认用 OpenRouter，反应最快。\n也可以接上别家的服务，或者这台 Mac 上自己跑的模型。", "OpenRouter is the default and the fastest.\nYou can also use another provider, or a model that runs on this Mac."))
            Spacer(minLength: 18)
            ScrollView {
                VStack(spacing: 8) {
                    row("OpenRouter", L("默认", "Default"), symbol: "sparkles", chosen: using == nil && link.service.connected, use: { link.choose(nil); if !link.service.connected { setup.direct = false; setup.desk = nil } })
                    ForEach(own) { p in row(p.model, p.host, symbol: p.isLocal ? "laptopcomputer" : "network", chosen: using == p.id, use: { link.choose(p) }, edit: { setup.desk = .form(p) }) }
                }
            }.scrollBounceBehavior(.basedOnSize).scrollIndicators(own.count > 3 ? .automatic : .never)
            if locked { Text(L("钥匙串没有放行，读不到存好的配置", "The keychain is closed, so the saved ones cannot be read")).font(.system(size: 13, weight: .medium)).padding(.bottom, 10) }
            Button { setup.desk = .form(nil) } label: { Label(L("添加配置", "Add a Service"), systemImage: "plus") }.buttonStyle(Pill(quiet: true)).disabled(locked).padding(.vertical, 14)
            Button(L("完成", "Done"), action: close).buttonStyle(Pill()).keyboardShortcut(.defaultAction)
        }.onAppear { do { own = try Connections.profiles() } catch { locked = true } }
    }
    private var using: UUID? { if case .custom(let p) = link.service { p.id } else { nil } }
    private func row(_ name: String, _ sub: String, symbol: String, chosen: Bool, use: @escaping () -> Void, edit: (() -> Void)? = nil) -> some View {
        HStack(spacing: 14) {
            Image(systemName: symbol).font(.system(size: 16, weight: .medium)).frame(width: 36, height: 36).background(.white.opacity(0.16), in: .rect(cornerRadius: 11))
            VStack(alignment: .leading, spacing: 2) { Text(name).font(.system(size: 15, weight: .semibold)); Text(sub).font(.system(size: 12)).foregroundStyle(.white.opacity(0.72)) }.lineLimit(1).truncationMode(.middle)
            Spacer(minLength: 8)
            if let edit { Button(L("修改", "Edit"), action: edit).buttonStyle(.plain).font(.system(size: 13, weight: .medium)).foregroundStyle(.white.opacity(0.8)).padding(6).contentShape(.rect).accessibilityLabel(L("修改 \(name)", "Edit \(name)")) }
            if chosen { Label(L("使用中", "In Use"), systemImage: "checkmark.circle.fill").font(.system(size: 13, weight: .semibold)).frame(height: 30) }
            else { Button(L("使用", "Use"), action: use).buttonStyle(Pill(quiet: true)).disabled(!link.canSwitch).accessibilityLabel(L("使用 \(name)", "Use \(name)")) }
        }.padding(.horizontal, 14).frame(height: 58).background(.white.opacity(chosen ? 0.18 : 0.1), in: .rect(cornerRadius: 17)).overlay { RoundedRectangle(cornerRadius: 17).strokeBorder(.white.opacity(chosen ? 0.4 : 0.14)) }
    }
}

/// Adds a service or changes one. A saved key is never shown; it stays when its field is left empty, unless the address leads to another server.
struct ModelForm: View {
    @ObservedObject var setup: Setup
    @ObservedObject var link: Link
    let old: APIProfile?
    @State private var address: String
    @State private var model: String
    @State private var fastModel: String
    @State private var decisionPath: String
    @State private var decisionProvider: DecisionProvider
    @State private var key = ""
    @State private var images: Bool
    @State private var words = ""
    @State private var slowTest: Brain.TestCheck?
    @State private var fastTest: Brain.TestCheck?
    @State private var sure = false
    @State private var trying: Task<Void, Never>?
    init(setup: Setup, link: Link, old: APIProfile?) {
        self.setup = setup; self.link = link; self.old = old
        let provider = old?.decisionProvider ?? .jev
        _decisionProvider = State(initialValue: provider)
        _address = State(initialValue: old?.base.absoluteString ?? ""); _model = State(initialValue: old?.model ?? "")
        _fastModel = State(initialValue: old.map { $0.fastModel == $0.model ? "" : $0.fastModel } ?? provider.defaultModel)
        _decisionPath = State(initialValue: old?.decisionPath ?? provider.defaultPath); _images = State(initialValue: old?.images ?? false)
    }
    /// Checked on 2027-01-01. They only fill in the address, so nobody has to look it up.
    private static var usual: [(String, String)] { [("DeepSeek", "https://api.deepseek.com/v1"), (L("通义千问（阿里云百炼）", "Qwen (Alibaba Cloud, China)"), "https://dashscope.aliyuncs.com/compatible-mode/v1"), (L("Kimi（月之暗面）", "Kimi (Moonshot, China)"), "https://api.moonshot.cn/v1"), (L("智谱", "Zhipu (China)"), "https://open.bigmodel.cn/api/paas/v4"), (L("硅基流动", "SiliconFlow (China)"), "https://api.siliconflow.cn/v1"), ("OpenAI", "https://api.openai.com/v1"), (L("Ollama（这台 Mac）", "Ollama (on this Mac)"), "http://localhost:11434/v1"), (L("LM Studio（这台 Mac）", "LM Studio (on this Mac)"), "http://localhost:1234/v1")] }
    private var keeps: Bool { old?.hasKey == true && old?.keepsKey(at: address) == true }

    var body: some View {
        VStack(spacing: 0) {
            Heading(old == nil ? L("添加配置", "Add a Service") : L("修改配置", "Edit Service"), L("凡是兼容 OpenAI 接口的服务都能接。", "Any service with an OpenAI-compatible interface will do."))
            Spacer(minLength: 14)
            VStack(spacing: 10) {
                field(L("地址", "Address")) {
                    TextField("https://api.example.com/v1", text: $address).accessibilityLabel(L("地址", "Address"))
                    Menu { ForEach(Self.usual, id: \.1) { n, a in Button(n) { address = a } } } label: { HStack(spacing: 3) { Text(L("常用", "Common")); Image(systemName: "chevron.down").imageScale(.small) }.font(.system(size: 12, weight: .semibold)) }.menuStyle(.button).buttonStyle(.plain).fixedSize().foregroundStyle(.white.opacity(0.85))
                }
                field(L("慢脑模型", "Slow model")) { TextField(L("聊天模型名，照服务商写的填", "Chat model name from the provider"), text: $model).accessibilityLabel(L("慢脑模型", "Slow model")) }
                field(L("决策服务商", "Decision provider")) {
                    HStack(spacing: 8) {
                        providerButton(.jev)
                        providerButton(.gemini)
                        providerButton(.gpt)
                    }.accessibilityLabel(L("快脑决策服务商", "Fast brain decision provider"))
                }
                field(L("快脑模型", "Fast model")) { TextField(L("决策模型名，留空沿用慢脑", "Decision model, blank uses the slow model"), text: Binding(get: { fastModel == model ? "" : fastModel }, set: { fastModel = $0.isEmpty ? model : $0 })).accessibilityLabel(L("快脑模型", "Fast model")) }
                field(L("决策接口", "Decision path")) { TextField(L("可选，如 decisions 或 /v1/system", "Optional, such as decisions or /v1/system"), text: $decisionPath).accessibilityLabel(L("决策接口", "Decision path")) }
                field(L("密钥", "Key")) { SecureField(keeps ? L("已存好，不改就空着", "Saved. Leave empty to keep it") : L("这家服务的密钥，本机模型可以不填", "From this provider. Not needed for a model on this Mac"), text: $key).accessibilityLabel(L("密钥", "Key")) }
                Toggle(isOn: $images) { Text(L("模型看得懂图片，需要时把窗口截图也发给它", "The model understands pictures; send it a picture of the window when needed")).font(.system(size: 13)) }.toggleStyle(.switch).controlSize(.mini).tint(Look.sky).frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 74).padding(.top, 2)
            }
            Spacer(minLength: 10)
            Group {
                if trying != nil { Text(L("正在测试慢脑和快脑…", "Testing slow and fast models…")) }
                else if let slowTest, let fastTest {
                    VStack(alignment: .leading, spacing: 4) {
                        Label(L("慢脑 · \(model) · \(slowTest.words)", "Slow · \(model) · \(slowTest.words)"), systemImage: slowTest.good ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
                        Label(L("快脑 · \(fastModel.isEmpty ? model : fastModel) · \(fastTest.words)", "Fast · \(fastModel.isEmpty ? model : fastModel) · \(fastTest.words)"), systemImage: fastTest.good ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
                    }.lineLimit(1).truncationMode(.middle).padding(.horizontal, 14).padding(.vertical, 7).background(.black.opacity(0.25), in: .rect(cornerRadius: 17))
                } else if !words.isEmpty { Label(words, systemImage: "exclamationmark.triangle.fill").padding(.horizontal, 14).padding(.vertical, 8).background(.black.opacity(0.25), in: .rect(cornerRadius: 17)) }
            }.font(.system(size: 13, weight: .medium)).lineLimit(3).multilineTextAlignment(.leading).frame(minHeight: 54)
            Spacer(minLength: 6)
            Label { Text(L("你说的话、屏幕文字和记忆文档会发到上面这个地址，只填你信得过的。密钥存在这台 Mac 的钥匙串里。", "Your words, screen text and memory go to the address above, so enter only one you trust. The key stays in this Mac’s keychain.")).fixedSize(horizontal: false, vertical: true) } icon: { Image(systemName: "lock.fill") }.font(.system(size: 12)).foregroundStyle(.white.opacity(0.72)).lineSpacing(2).padding(.bottom, 14)
            HStack(spacing: 10) {
                if old != nil { Button(sure ? L("确定删除？", "Really delete?") : L("删除", "Delete")) { if sure { remove() } else { sure = true } }.buttonStyle(Pill(quiet: true)) }
                Spacer()
                Button(L("取消", "Cancel")) { setup.desk = .list }.buttonStyle(Pill(quiet: true)).keyboardShortcut(.cancelAction)
                Button(L("试一下", "Try It"), action: attempt).buttonStyle(Pill(quiet: true)).disabled(trying != nil)
                Button(L("保存并使用", "Save and Use"), action: save).buttonStyle(Pill()).keyboardShortcut(.defaultAction).disabled(!link.canSwitch)
            }.frame(height: 42)
        }
        .onChange(of: decisionProvider) { _, provider in
            fastModel = provider.defaultModel; decisionPath = provider.defaultPath
        }
        .onChange(of: [address, model, fastModel, decisionPath, key]) { forget() }.onChange(of: address) { a, _ in if old == nil || !keeps, a != address { images = false } }.onDisappear(perform: forget)
    }
    private func field(_ name: String, @ViewBuilder _ content: () -> some View) -> some View {
        HStack(spacing: 12) {
            Text(name).font(.system(size: 14, weight: .semibold)).lineLimit(1).frame(width: 62, alignment: .trailing)
            HStack(spacing: 8) { content() }.textFieldStyle(.plain).font(.system(size: 14)).padding(.horizontal, 14).frame(height: 38).background(.black.opacity(0.22), in: .capsule)
        }
    }
    private func providerButton(_ provider: DecisionProvider) -> some View {
        let selected = decisionProvider == provider
        return Button { decisionProvider = provider } label: {
            Text(provider.title).font(.system(size: 13, weight: selected ? .semibold : .regular))
                .lineLimit(1).minimumScaleFactor(0.8).frame(maxWidth: .infinity).padding(.vertical, 8)
                .background(.white.opacity(selected ? 0.2 : 0.08), in: .capsule)
                .overlay { Capsule().strokeBorder(.white.opacity(selected ? 0.28 : 0.1)) }
        }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
    }
    private func forget() { trying?.cancel(); trying = nil; words = ""; slowTest = nil; fastTest = nil; sure = false }
    private func tell(_ s: String) { words = s }
    private func profile() -> APIProfile? {
        do {
            let fast = fastModel.trimmingCharacters(in: .whitespacesAndNewlines), path = decisionPath.trimmingCharacters(in: .whitespacesAndNewlines)
            let selectedFast = fast.isEmpty ? model : fast
            return try old?.edited(address: address, model: model, key: key, images: images, fastModel: selectedFast, decisionPath: path.isEmpty ? nil : path, decisionProvider: decisionProvider)
                ?? APIProfile(address: address, model: model, key: key, images: images, fastModel: fast.isEmpty ? nil : selectedFast, decisionPath: path.isEmpty ? nil : path, decisionProvider: decisionProvider)
        }
        catch APIProfile.Invalid.address { tell(L("地址不对。要以 https:// 开头，带上版本（如 /v1），不带 /chat/completions。只有这台 Mac 上的服务可以用 http://", "Check the address. It starts with https://, includes the version (such as /v1) and leaves out /chat/completions. Only a service on this Mac may use http://")) }
        catch APIProfile.Invalid.model { tell(L("填一下模型名", "Enter the name of the model")) }
        catch { tell(key.lowercased().hasPrefix("sk-or-") ? L("这是 OpenRouter 的密钥，别发给别家", "This is an OpenRouter key. Do not send it to another provider") : old?.hasKey == true && key.isEmpty ? L("换了服务器，要填新的密钥。原来的密钥不会发过去", "This is another server, so it needs its own key. The old one is not sent there") : L("填一下这家服务的密钥", "Enter the key for this provider")) }
        return nil
    }
    private func attempt() {
        forget(); guard let p = profile() else { return }
        trying = Task { let r = await Brain.test(p); guard !Task.isCancelled else { return }; slowTest = r.slow; fastTest = r.fast; trying = nil }
    }
    private func save() { forget(); if let p = profile() { done { try link.save(p) } } }
    private func remove() { if let old { done { try link.remove(old) } } }
    private func done(_ f: () throws -> Void) {
        do { try f(); key = ""; setup.desk = .list }
        catch Link.Trouble.closed { tell(L("钥匙串没有放行，没有保存", "The keychain is closed. Nothing was saved")) }
        catch { tell(L("没能存进钥匙串", "Could not save to the keychain")) }
    }
}
