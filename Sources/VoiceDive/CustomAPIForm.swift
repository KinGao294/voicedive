import SwiftUI
import DiveCore

/// Saved profiles are selected as a whole. The form only creates new credentials.
struct CustomAPIForm: View {
    @ObservedObject var link: Link
    let close: () -> Void
    @State private var profiles: [APIProfile] = []
    @State private var selected: UUID?
    @State private var address = ""
    @State private var model = ""
    @State private var key = ""
    @State private var message = ""
    @State private var checking: Task<Void, Never>?
    @State private var images = false
    @State private var loaded = false
    @State private var confirming = false

    private var current: APIProfile? { profiles.first { $0.id == selected } }
    private var inUse: Bool {
        if case .custom(let p) = link.service { return p.id == selected }
        return false
    }

    var body: some View {
        VStack(spacing: 12) {
            Text(L("自定义 API", "Custom API")).font(.title.bold())
            Text(L("仅支持 OpenAI 兼容的流式 Chat Completions", "Requires streaming OpenAI-compatible Chat Completions")).font(.callout)
            if !profiles.isEmpty {
                Picker(L("配置", "Profile"), selection: $selected) {
                    Text(L("新增配置", "New profile")).tag(nil as UUID?)
                    ForEach(profiles) { p in
                        Text("\(p.model)  ·  \(p.base.absoluteString)").tag(Optional(p.id))
                    }
                }.onChange(of: selected) {
                    resetCheck()
                    address = ""; model = ""; key = ""; images = false
                }
            }
            if let current {
                Text(current.base.absoluteString).textSelection(.enabled).lineLimit(3)
                Text(current.model).font(.headline)
                Text(current.images ? L("允许截图", "Screenshots enabled") : L("仅文字", "Text only"))
                Button(L("删除此配置", "Delete profile"), role: .destructive) { confirming = true }
                    .disabled(inUse)
                    .confirmationDialog(L("从钥匙串删除此配置？", "Delete this profile from Keychain?"), isPresented: $confirming) {
                        Button(L("删除", "Delete"), role: .destructive) {
                            let rest = profiles.filter { $0.id != selected }
                            if Connections.store(rest) { profiles = rest; selected = nil } else { message = storageError }
                        }
                    }
                if inUse { Text(L("使用中，删除前请先切换服务。", "In use. Switch providers before deleting.")).font(.caption) }
            } else {
                Grid(alignment: .leading, horizontalSpacing: 12, verticalSpacing: 10) {
                    GridRow {
                        Text("Base URL")
                        TextField("https://api.example.com/v1", text: Binding(get: { address }, set: {
                            if address != $0 { key = ""; images = false }
                            address = $0
                        })).accessibilityLabel("Base URL")
                    }
                    GridRow {
                        Text(L("模型名", "Model"))
                        TextField("my-model", text: $model).accessibilityLabel(L("模型名", "Model"))
                    }
                    GridRow {
                        Text("API Key")
                        SecureField(L("仅回环地址可留空", "Optional on loopback only"), text: $key).accessibilityLabel("API Key")
                    }
                }.textFieldStyle(.roundedBorder)
                Toggle(L("允许发送截图（需要视觉模型）", "Allow screenshots (vision model required)"), isOn: $images)
                Text(L("填写 HTTPS 根地址，包含版本路径，不含 /chat/completions。仅本机回环可用 HTTP。", "Include the version path, without /chat/completions. Use HTTPS or loopback HTTP.")).font(.caption)
            }
            Text(checking == nil ? message : L("正在获取模型列表…", "Fetching model list…"))
                .font(.callout.bold()).frame(minHeight: 18)
            Spacer(minLength: 0)
            Text(L("只选可信服务。指令、屏幕文字和记忆会发往上面的地址。密钥存入本机钥匙串，保存不会发请求。", "Trust this address with commands, screen text and memory. Keys stay in Keychain at rest. Saving sends no request.")).font(.caption)
            HStack {
                Button(L("取消", "Cancel"), action: close).buttonStyle(Pill(quiet: true))
                Button(L("测试连接", "Test Connection"), action: testConnection)
                    .buttonStyle(Pill(quiet: true)).disabled(!loaded || checking != nil)
                    .help(L("只请求 /models，不发送对话或截图。", "Requests /models without sending chat or screenshots."))
                Button(current == nil ? L("保存并使用", "Save & Use") : L("使用此配置", "Use profile"), action: save)
                    .buttonStyle(Pill()).disabled(!loaded || !link.canSwitch)
            }
        }.frame(maxWidth: 480)
        .onChange(of: address) { resetCheck() }
        .onChange(of: model) { resetCheck() }
        .onChange(of: key) { resetCheck() }
        .onDisappear { resetCheck() }
        .onAppear {
            do {
                profiles = try Connections.profiles()
                if case .custom(let p) = link.service, profiles.contains(p) { selected = p.id }
                loaded = true
            }
            catch { message = storageError }
        }
    }

    private var storageError: String { L("无法读写钥匙串，未修改当前配置。", "Keychain unavailable. Current profile unchanged.") }
    private func resetCheck() {
        checking?.cancel()
        checking = nil
        message = ""
    }

    private func testConnection() {
        guard checking == nil, let profile = input() else { return }
        checking = Task { @MainActor in
            let result = await Brain.testConnection(profile)
            guard !Task.isCancelled else { return }
            message = result
            checking = nil
        }
    }

    private func save() {
        resetCheck()
        guard let profile = input() else { return }
        if current == nil {
            guard Connections.store(profiles + [profile]) else { message = storageError; return }
            key = ""
        }
        link.choose(profile)
        close()
    }

    private func input() -> APIProfile? {
        if let current { return current }
        do {
            return try APIProfile(address: address, model: model, key: key, images: images)
        } catch APIProfile.Invalid.address { message = L("请检查 Base URL、协议和路径。", "Check the Base URL, scheme and path.") }
        catch APIProfile.Invalid.model { message = L("请填写有效的模型名。", "Enter a valid model name.") }
        catch { message = L("请填写此服务的密钥，勿用 OpenRouter 密钥。", "Enter this provider’s key. Do not reuse an OpenRouter key.") }
        return nil
    }
}
