import Foundation

/// Where the models are reached. OpenRouter unless the user points the app at another OpenAI-compatible API.
public struct Endpoint: Equatable, Sendable {
    /// The UserDefaults key that holds the base address, for example `https://api.deepseek.com/v1/`.
    public static let key = "apiBaseURL"
    public static let openRouter = Endpoint(url: URL(string: "https://openrouter.ai/api/v1/")!)
    public let url: URL

    /// The host without the brackets around an IPv6 address.
    private var host: String { (url.host ?? "").lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "[]")) }
    public var isOpenRouter: Bool { self == Self.openRouter }
    public var isLocal: Bool { Self.loopback.contains(host) }
    /// OpenRouter says whether a key works at `/key`; every other API lists its models at `/models`.
    public var probe: String { isOpenRouter ? "key" : "models" }
    public var probeURL: URL { url.appending(path: probe) }
    /// Without a key only a service on this Mac is of any use.
    public var needsKey: Bool { !isLocal }

    private static let loopback: Set<String> = ["127.0.0.1", "localhost", "::1"]

    /// The address the user set, or OpenRouter when there is none or it cannot be used.
    public static func configured(_ d: UserDefaults = .standard) -> Endpoint { Endpoint(d.string(forKey: key)) ?? .openRouter }

    /// nil for anything that is not an https address or a plain http one on this Mac.
    public init?(_ text: String?) {
        let s = text?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        guard !s.isEmpty, var c = URLComponents(string: s), let scheme = c.scheme?.lowercased(), let h = c.host?.lowercased(), !h.isEmpty,
              c.user == nil, c.password == nil, c.query == nil, c.fragment == nil else { return nil }
        c.scheme = scheme; c.host = h   // one address, one keychain account, however it was typed
        let host = h.trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        guard scheme == "https" || scheme == "http" && Self.loopback.contains(host) else { return nil }
        if !c.path.hasSuffix("/") { c.path += "/" }
        guard let u = c.url else { return nil }
        self.init(url: u)
    }
    private init(url: URL) { self.url = url }

    /// Whether requests can be sent: a key, or a service on this Mac that may not need one.
    public func ready(_ key: String?) -> Bool { !(key?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ?? true) || !needsKey }
    /// The Authorization header value, left out when there is no key (a local service may have none).
    public func authorization(_ key: String?) -> String? {
        let k = key?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        return k.isEmpty ? nil : "Bearer \(k)"
    }
}
