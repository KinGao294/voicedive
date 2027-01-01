import Foundation

/// The complete credential and its destination are encoded together in Keychain.
/// Editing a destination creates a new profile. No saved secret enters the editor.
public struct APIProfile: Codable, Identifiable, Sendable, Equatable {
    public let id: UUID
    public let base: URL
    public let model: String
    public let images: Bool
    fileprivate let secret: String?

    public enum Invalid: Error { case address, model, key }

    public init(address: String, model: String, key: String, images: Bool) throws {
        let address = address.trimmingCharacters(in: .whitespacesAndNewlines)
        // Accept an API root including its version, never a URL with credentials or a final operation.
        guard address.range(of: #"^https?://(?:[A-Za-z0-9.-]+|\[::1\])(?::[0-9]{1,5})?(?:/[A-Za-z0-9._~-]+)*/?$"#,
                            options: [.regularExpression, .caseInsensitive]) != nil,
              var parts = URLComponents(string: address), let host = parts.host?.lowercased(),
              !host.isEmpty, !host.contains(".."), !host.hasPrefix("."),
              (1...65535).contains(parts.port ?? 443),
              !parts.path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." })
        else { throw Invalid.address }
        let local = ["localhost", "127.0.0.1", "[::1]", "::1"].contains(host)
        guard parts.scheme?.lowercased() == "https" || local else { throw Invalid.address }
        if parts.path.hasSuffix("/") { parts.path.removeLast() }
        guard !parts.path.lowercased().hasSuffix("/chat/completions"), let url = parts.url else { throw Invalid.address }
        let name = model.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty, name.rangeOfCharacter(from: .controlCharacters) == nil else { throw Invalid.model }
        let value = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard (local || !value.isEmpty), !value.lowercased().hasPrefix("sk-or-"),
              value.utf8.allSatisfy({ (33...126).contains($0) }) else { throw Invalid.key }
        id = UUID(); base = url; self.model = name; self.images = images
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

    public func isListed(in data: Data) throws -> Bool {
        struct ListResponse: Decodable {
            struct Model: Decodable { let id: String }
            let data: [Model]
        }
        return try JSONDecoder().decode(ListResponse.self, from: data).data.contains { $0.id == model }
    }

    /// Revalidate the stored destination too. Never silently substitute another provider.
    public func validated() throws -> Self {
        let clean = try Self(address: base.absoluteString, model: model, key: secret ?? "", images: images)
        guard clean.base.absoluteString == base.absoluteString, clean.model == model, clean.secret == secret else {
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

    public static func restore(selection: String?, profiles: [APIProfile]?, router: () -> String?) -> Self {
        guard let selection else { return .openRouter(router()) }
        guard let p = profiles?.first(where: { $0.id.uuidString == selection }),
              let checked = try? p.validated() else { return .unavailable }
        return .custom(checked)
    }

    public enum RequestError: Error { case disconnected, imageDisabled }
    public func chat(defaultModel: String, system: String, user: String, picture: Data?, maxTokens: Int) throws -> URLRequest {
        guard connected else { throw RequestError.disconnected }
        var content: Any = user
        if let picture {
            guard allowsImages else { throw RequestError.imageDisabled }
            content = [["type": "text", "text": user],
                       ["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\(picture.base64EncodedString())"]]]
        }
        let base: URL, key: String?, timeout: Double
        var body: [String: Any] = ["stream": true, "max_tokens": maxTokens, "temperature": 0.2,
                                  "messages": [["role": "system", "content": system], ["role": "user", "content": content]]]
        switch self {
        case .custom(let p):
            _ = try p.validated()
            base = p.base; key = p.secret; timeout = 45
            body["model"] = p.model
        case .openRouter(let k):
            base = URL(string: "https://openrouter.ai/api/v1")!; key = k; timeout = 7
            body["model"] = defaultModel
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
}
