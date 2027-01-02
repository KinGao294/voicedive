import Foundation

public enum DecisionProvider: String, Codable, CaseIterable, Sendable, Equatable {
    case jev, gemini, gpt

    public var title: String {
        switch self { case .jev: return "Jev"; case .gemini: return "Gemini Decisions"; case .gpt: return "GPT Decisions" }
    }
    public var defaultModel: String {
        switch self { case .jev: return "jev-latest"; case .gemini: return "gemini-decision-2"; case .gpt: return "gpt-6-luna" }
    }
    public var defaultPath: String {
        switch self { case .jev: return "/v1/systemone"; case .gemini: return "/v1beta/decisions"; case .gpt: return "/v1/decisions" }
    }
}

/// A model service of the user's own. Key and destination are kept together in the keychain.
/// A saved key never comes back into the editor, and it never follows an edit to another server.
public struct APIProfile: Codable, Identifiable, Sendable, Equatable {
    public let id: UUID
    public let base: URL
    public let model: String
    /// Model used for fast decisions. Older profiles use their chat model for both.
    public let fastModel: String
    public let images: Bool
    /// Optional provider-specific decision endpoint, relative to `base`. Nil uses chat completions.
    public let decisionPath: String?
    public let decisionProvider: DecisionProvider
    fileprivate let secret: String?

    public enum Invalid: Error { case address, model, key }

    private enum CodingKeys: String, CodingKey { case id, base, model, fastModel, images, decisionPath, decisionProvider, secret }
    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(UUID.self, forKey: .id); base = try c.decode(URL.self, forKey: .base)
        model = try c.decode(String.self, forKey: .model); fastModel = try c.decodeIfPresent(String.self, forKey: .fastModel) ?? model
        images = try c.decode(Bool.self, forKey: .images); decisionPath = try c.decodeIfPresent(String.self, forKey: .decisionPath)
        decisionProvider = try c.decodeIfPresent(DecisionProvider.self, forKey: .decisionProvider) ?? .jev
        secret = try c.decodeIfPresent(String.self, forKey: .secret)
    }

    public var hasKey: Bool { secret != nil }
    /// Whether the service runs on this Mac. Such a service works on one request at a time.
    public var isLocal: Bool { Self.isLocal(base.host) }
    private static func isLocal(_ host: String?) -> Bool { ["localhost", "127.0.0.1", "[::1]", "::1"].contains(host?.lowercased() ?? "") }
    /// The server without the rest of the address, for lists.
    public var host: String { (base.host ?? "") + (base.port.map { ":\($0)" } ?? "") }

    public init(address: String, model: String, key: String, images: Bool, fastModel: String? = nil, decisionPath: String? = nil, decisionProvider: DecisionProvider = .jev) throws {
        try self.init(id: UUID(), address: address, model: model, key: key, images: images, fastModel: fastModel, decisionPath: decisionPath, decisionProvider: decisionProvider)
    }

    /// The same profile with other details. An empty key field keeps the saved key as long as the server stays the same.
    public func edited(address: String, model: String, key: String, images: Bool) throws -> Self {
        try edited(address: address, model: model, key: key, images: images, fastModel: fastModel, decisionPath: decisionPath, decisionProvider: decisionProvider)
    }
    public func edited(address: String, model: String, key: String, images: Bool, fastModel: String, decisionPath: String?, decisionProvider: DecisionProvider? = nil) throws -> Self {
        let keep = key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && keepsKey(at: address)
        return try Self(id: id, address: address, model: model, key: keep ? secret ?? "" : key, images: images, fastModel: fastModel, decisionPath: decisionPath, decisionProvider: decisionProvider ?? self.decisionProvider)
    }
    public func keepsKey(at address: String) -> Bool {
        guard let u = URLComponents(string: address.trimmingCharacters(in: .whitespacesAndNewlines)) else { return false }
        func port(_ scheme: String?, _ p: Int?) -> Int { p ?? (scheme?.lowercased() == "http" ? 80 : 443) }
        return u.scheme?.lowercased() == base.scheme?.lowercased() && u.host?.lowercased() == base.host?.lowercased() && port(u.scheme, u.port) == port(base.scheme, base.port)
    }

    private init(id: UUID, address: String, model: String, key: String, images: Bool, fastModel: String?, decisionPath: String?, decisionProvider: DecisionProvider = .jev) throws {
        let address = address.trimmingCharacters(in: .whitespacesAndNewlines)
        // Accept an API root including its version, never a URL with credentials or a final operation.
        guard address.range(of: #"^https?://(?:[A-Za-z0-9.-]+|\[::1\])(?::[0-9]{1,5})?(?:/[A-Za-z0-9._~-]+)*/?$"#,
                            options: [.regularExpression, .caseInsensitive]) != nil,
              var parts = URLComponents(string: address), let host = parts.host?.lowercased(),
              !host.isEmpty, !host.contains(".."), !host.hasPrefix("."),
              (1...65535).contains(parts.port ?? 443),
              !parts.path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." })
        else { throw Invalid.address }
        let local = Self.isLocal(host)
        guard parts.scheme?.lowercased() == "https" || local else { throw Invalid.address }
        if parts.path.hasSuffix("/") { parts.path.removeLast() }
        guard !parts.path.lowercased().hasSuffix("/chat/completions"), let url = parts.url else { throw Invalid.address }
        let name = model.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty, name.rangeOfCharacter(from: .controlCharacters) == nil else { throw Invalid.model }
        let fast = (fastModel ?? name).trimmingCharacters(in: .whitespacesAndNewlines)
        guard !fast.isEmpty, fast.rangeOfCharacter(from: .controlCharacters) == nil else { throw Invalid.model }
        let value = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard (local || !value.isEmpty), !value.lowercased().hasPrefix("sk-or-") || host == "openrouter.ai",
              value.utf8.allSatisfy({ (33...126).contains($0) }) else { throw Invalid.key }
        let path = decisionPath?.trimmingCharacters(in: .whitespacesAndNewlines)
        if let path, !path.isEmpty {
            guard !path.hasPrefix("//"), path.range(of: #"^/?[A-Za-z0-9._~/-]+$"#, options: .regularExpression) != nil,
                  !path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." }) else { throw Invalid.address }
        }
        self.id = id; base = url; self.model = name; self.fastModel = fast; self.images = images; self.decisionPath = path?.isEmpty == true ? nil : path; self.decisionProvider = decisionProvider
        secret = value.isEmpty ? nil : value
    }

    /// A manual, read-only check. Do not send chat content or reuse a cached list.
    public func modelsRequest() throws -> URLRequest {
        _ = try validated()
        var request = URLRequest(url: base.appending(path: "models"),
                                 cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10)
        request.httpMethod = "GET"
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        if let secret { request.setValue("Bearer \(secret)", forHTTPHeaderField: "Authorization") }
        return request
    }

    /// The configured fast-decision endpoint. An absolute path is rooted at the host, a relative path at the API base.
    public func decisionRequest(_ body: Data) throws -> URLRequest? {
        try decisionRequest(body: body, providerAuth: false)
    }
    private func decisionRequest(body: Data, providerAuth: Bool) throws -> URLRequest? {
        _ = try validated()
        guard let decisionPath else { return nil }
        let url = decisionPath.hasPrefix("/") ? URL(string: decisionPath, relativeTo: base)?.absoluteURL : base.appending(path: decisionPath)
        guard let url, url.scheme == base.scheme, url.host == base.host, url.port == base.port else { throw Invalid.address }
        var request = URLRequest(url: url, timeoutInterval: 3)
        request.httpMethod = "POST"; request.httpBody = body
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        if let secret {
            request.setValue(providerAuth && decisionProvider == .gemini ? secret : "Bearer \(secret)",
                             forHTTPHeaderField: providerAuth && decisionProvider == .gemini ? "x-goog-api-key" : "Authorization")
        }
        return request
    }
    public func decisionRequest(_ request: DecisionRequest) throws -> URLRequest? {
        try decisionRequest(body: request.body(model: fastModel, provider: decisionProvider), providerAuth: true)
    }

    public func isListed(in data: Data) throws -> Bool { try Self.models(in: data).contains(model) }
    static func models(in data: Data) throws -> [String] {
        struct ListResponse: Decodable {
            struct Model: Decodable { let id: String }
            let data: [Model]
        }
        return try JSONDecoder().decode(ListResponse.self, from: data).data.map(\.id)
    }
    /// The listed names closest to the one that was entered, for somebody who made a slip.
    public func similar(in data: Data, _ n: Int = 3) -> [String] {
        let want = Candidates.bigrams(model)
        func near(_ name: String) -> Double { let b = Candidates.bigrams(name); return Double(b.intersection(want).count) / Double(max(1, b.union(want).count)) }
        let all = ((try? Self.models(in: data)) ?? []).enumerated().map { (at: $0.offset, name: $0.element, near: near($0.element)) }
        return all.sorted { $0.near != $1.near ? $0.near > $1.near : $0.at < $1.at }.prefix(n).map(\.name)
    }

    /// Revalidate the stored destination too. Never silently substitute another provider.
    public func validated() throws -> Self {
        let clean = try Self(id: id, address: base.absoluteString, model: model, key: secret ?? "", images: images, fastModel: fastModel, decisionPath: decisionPath, decisionProvider: decisionProvider)
        guard clean.base.absoluteString == base.absoluteString, clean.model == model, clean.fastModel == fastModel, clean.secret == secret, clean.decisionPath == decisionPath, clean.decisionProvider == decisionProvider else {
            throw Invalid.address
        }
        return self
    }
}

public enum ModelService: Sendable {
    case openRouter(String?)
    case custom(APIProfile)
    case unavailable

    public var connected: Bool {
        switch self {
        case .openRouter(let key): return key?.isEmpty == false
        case .custom: return true
        case .unavailable: return false
        }
    }
    public var routerKey: String? {
        if case .openRouter(let key) = self, connected { return key }
        return nil
    }
    public var allowsImages: Bool {
        switch self {
        case .custom(let p): return p.images
        case .openRouter: return true
        case .unavailable: return false
        }
    }

    /// Whether two requests can be under way together. A model on this Mac would only make one wait for the other.
    public var sideBySide: Bool { if case .custom(let p) = self { return !p.isLocal }; return connected }

    public static func restore(selection: String?, profiles: [APIProfile]?, router: () -> String?) -> Self {
        guard let selection else { return .openRouter(router()) }
        guard let p = profiles?.first(where: { $0.id.uuidString == selection }),
              let checked = try? p.validated() else { return .unavailable }
        return .custom(checked)
    }

    public enum RequestError: Error { case disconnected, imageDisabled }
    /// `plain` leaves out everything a strict service may refuse: some models allow no temperature, some servers know no stream options.
    public func chat(defaultModel: String, system: String, user: String, picture: Data?, maxTokens: Int, plain: Bool = false, modelOverride: String? = nil) throws -> URLRequest {
        guard connected else { throw RequestError.disconnected }
        var content: Any = user
        if let picture {
            guard allowsImages else { throw RequestError.imageDisabled }
            content = [["type": "text", "text": user],
                       ["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\(picture.base64EncodedString())"]]]
        }
        let base: URL, key: String?, timeout: Double
        var body: [String: Any] = ["stream": true, "messages": [["role": "system", "content": system], ["role": "user", "content": content]]]
        switch self {
        case .custom(let p):
            _ = try p.validated()
            base = p.base; key = p.secret; timeout = 45
            body["model"] = modelOverride ?? p.model
            // No limit on the length: a model that thinks first would use it up before the answer.
            if !plain { body["temperature"] = 0.2; body["stream_options"] = ["include_usage": true] }
            if !plain, p.base.host == "openrouter.ai" { body["reasoning"] = ["enabled": false] }
        case .openRouter(let k):
            base = URL(string: "https://openrouter.ai/api/v1")!; key = k; timeout = 7
            body["model"] = defaultModel; body["max_tokens"] = maxTokens; body["temperature"] = 0.2
            body["reasoning"] = ["enabled": false]; body["usage"] = ["include": true]
        case .unavailable: throw RequestError.disconnected
        }
        var request = URLRequest(url: base.appending(path: "chat/completions"), timeoutInterval: timeout)
        request.httpMethod = "POST"
        request.httpBody = try JSONSerialization.data(withJSONObject: body)
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        if let key { request.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization") }
        return request
    }

    public func decisionRequest(_ request: DecisionRequest) throws -> URLRequest? {
        guard case .custom(let profile) = self else { return nil }
        return try profile.decisionRequest(request)
    }
}
