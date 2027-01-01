import Foundation
import DiveCore

/// Never let URLSession replay a bearer token, prompt or screenshot at a redirect target.
private final class NoRedirects: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
}

/// Talks to the models. Keeps connections warm and uses whichever network route answers first.
final class Brain: @unchecked Sendable {
    /// Tried in order; one that refuses (for example because it is not offered in this region) is skipped for the rest of the run.
    static let fastModels = UserDefaults.standard.stringArray(forKey: "fastModels") ?? ["perplexity/guardian-1-decider", "nvidia/nemotron-3.5-decision-8b", "cloudflare/clef-flash", "subquadratic/subq-snap-1.3"]
    static let slow = UserDefaults.standard.string(forKey: "slowModel") ?? "qwen/qwen3.8-flash"
    private static let base = URL(string: "https://openrouter.ai/api/v1/")!
    private let system: URLSession, direct: URLSession
    private let lock = NSLock()
    private var _session: URLSession
    private var _used = Usage()
    private var _service: ModelService
    private var refused: Set<String> = []
    private var _problem = ""
    /// Why the last request failed, in words for the user.
    var problem: String { lock.withLock { _problem } }
    var service: ModelService { lock.withLock { _service } }
    func use(_ service: ModelService) {
        lock.withLock { _service = service; refused.removeAll(); _problem = ""; _session = system }
    }
    /// Everything used since the app was opened.
    var used: Usage { lock.withLock { _used } }
    /// Called after every answer with what it took.
    var onUse: (@Sendable (Usage) -> Void)?
    private func count(_ u: Usage) { guard u != Usage() else { return }; lock.withLock { _used += u }; onUse?(u) }
    private var session: URLSession { lock.withLock { _session } }

    init() {
        let a = URLSessionConfiguration.ephemeral; a.timeoutIntervalForRequest = 20
        let b = URLSessionConfiguration.ephemeral; b.timeoutIntervalForRequest = 20; b.connectionProxyDictionary = [:]
        for config in [a, b] { config.httpShouldSetCookies = false; config.urlCredentialStorage = nil }
        system = URLSession(configuration: a, delegate: NoRedirects(), delegateQueue: nil)
        direct = URLSession(configuration: b, delegate: NoRedirects(), delegateQueue: nil)
        _session = system
        _service = Connections.restore()
    }

    deinit { system.invalidateAndCancel(); direct.invalidateAndCancel() }

    /// Opens connections and picks the faster of the system proxy and a direct route.
    func warm() async {
        guard let key = service.routerKey else { return }
        let best = await withTaskGroup(of: (URLSession, Double)?.self) { g -> (URLSession, Double)? in
            for s in [system, direct] {
                g.addTask {
                    var t = 0.0
                    for i in 0..<3 {
                        let c = ContinuousClock.now
                        guard let (_, r) = try? await s.data(for: Self.routerRequest("key", nil, key: key, timeout: 4)), (r as? HTTPURLResponse)?.statusCode == 200 else { return nil }
                        if i > 0 { t += (ContinuousClock.now - c) / .milliseconds(1) }
                    }
                    return (s, t / 2)
                }
            }
            var b: (URLSession, Double)?
            for await r in g { if let r, r.1 < (b?.1 ?? .infinity) { b = r; lock.withLock { _session = r.0 } } }   // the first route that works is used at once; a dead one can take seconds to give up
            return b
        }
        if let best { Log.note("network \(best.0 === direct ? "direct" : "system proxy"), round trip \(Int(best.1)) ms") } else { Log.note("network unreachable") }
    }

    /// Keeps both connections open between commands, so none of them pays for a new handshake.
    func keepWarm() async {
        guard case .openRouter = service else { return }
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(8))
            guard !Task.isCancelled, let key = service.routerKey else { continue }
            async let a = try? system.data(for: Self.routerRequest("key", nil, key: key, timeout: 4))
            async let b = try? direct.data(for: Self.routerRequest("key", nil, key: key, timeout: 4))
            _ = await (a, b)
        }
    }

    private static func routerRequest(_ path: String, _ body: Data?, key: String?, timeout: Double) -> URLRequest {
        var r = URLRequest(url: base.appending(path: path), timeoutInterval: timeout)
        r.httpMethod = body == nil ? "GET" : "POST"; r.httpBody = body
        if let key { r.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization") }
        r.setValue("application/json", forHTTPHeaderField: "Content-Type")
        return r
    }

    /// An explicit check of a draft or saved profile. Never switch the active service.
    static func testConnection(_ profile: APIProfile) async -> String {
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.timeoutIntervalForResource = 15
        if profile.base.scheme?.lowercased() == "http" { config.connectionProxyDictionary = [:] }
        let session = URLSession(configuration: config, delegate: NoRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        do {
            try Task.checkCancellation()
            let (bytes, response) = try await session.bytes(for: profile.modelsRequest())
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            switch status {
            case 200: break
            case 300..<400: return L("已拒绝重定向，请填写最终地址。", "Redirect blocked. Use the final Base URL.")
            case 401, 403: return L("访问被拒绝，请检查密钥和权限。", "Access denied. Check the API key and permissions.")
            case 404, 405, 501: return L("未找到 /models。请检查地址，或跳过测试。", "/models unavailable. Check the Base URL or skip this test.")
            case 429: return L("请求过多，请稍后再试。", "Rate limited. Try again later.")
            default: return L("模型列表请求失败（HTTP \(status)）。", "Model list request failed (HTTP \(status)).")
            }
            var data = Data()
            for try await byte in bytes {
                guard data.count < 2 * 1024 * 1024 else { return L("模型列表过大。", "Model list too large.") }
                data.append(byte)
            }
            guard let listed = try? profile.isListed(in: data) else {
                return L("无法识别 /models 返回的列表。", "Invalid response from /models.")
            }
            return listed ? L("连接成功，已找到模型。", "Connected. Model listed.")
                          : L("连接成功，列表中未找到此模型。", "Connected, but the model is not listed.")
        } catch URLError.timedOut {
            return L("连接超时，请稍后再试。", "Connection timed out. Try again later.")
        } catch {
            return L("无法连接，请检查地址和网络。", "Connection failed. Check the Base URL and network.")
        }
    }

    /// What OpenRouter says to a key, over whichever route answers first; nil when neither does.
    private func answer(to k: String) async -> (code: Int, by: URLSession)? {
        await withTaskGroup(of: (Int, URLSession)?.self) { g in
            for s in [system, direct] {
                g.addTask {
                    let r = Self.routerRequest("key", nil, key: k, timeout: 10)
                    return ((try? await s.data(for: r))?.1 as? HTTPURLResponse).map { ($0.statusCode, s) }
                }
            }
            for await a in g { if let a, a.0 < 500 { g.cancelAll(); return (a.0, a.1) } }
            return nil
        }
    }
    /// Whether OpenRouter knows this key; nil when it cannot be reached.
    func accepts(_ k: String) async -> Bool? { await answer(to: k).map { $0.code == 200 } }
    /// Turns the code from the browser sign-in into a key. The code works once, so it is sent once, over a route that is known to work.
    func redeem(code: String, verifier: String) async -> String? {
        guard let route = await answer(to: "none")?.by, let body = try? JSONSerialization.data(withJSONObject: ["code": code, "code_verifier": verifier, "code_challenge_method": "S256"]) else { Log.note("sign-in: network unreachable"); return nil }
        let r = Self.routerRequest("auth/keys", body, key: nil, timeout: 15)
        guard let (d, a) = try? await route.data(for: r), let c = (a as? HTTPURLResponse)?.statusCode else { Log.note("sign-in: no answer"); return nil }
        Log.note("sign-in answered: http \(c)")
        return c == 200 ? (try? JSONSerialization.jsonObject(with: d) as? [String: Any])?["key"] as? String : nil
    }

    /// Asks the decision model. If it is slow or refuses, the next model is asked too, and the earliest answer wins.
    func decide(_ q: DecisionRequest) async -> Decision? {
        let c = ContinuousClock.now
        guard let key = service.routerKey else { return nil }
        var models = Self.fastModels.filter { m in lock.withLock { !refused.contains(m) } }
        if models.isEmpty { models = Self.fastModels }
        let d = await withTaskGroup(of: Decision?.self) { g -> Decision? in
            // The first model is asked over both routes at once; the next model joins if both are slow or fail.
            var next = models.makeIterator(), open = 0
            func send(_ m: String?, other: Bool) { if let m { open += 1; g.addTask { await self.ask(m, q, key: key, otherRoute: other) } } }
            let first = next.next()
            send(first, other: false); send(first, other: true)
            g.addTask { try? await Task.sleep(for: .milliseconds(900)); return nil }; open += 1
            while open > 0, let r = await g.next() {
                open -= 1
                if let r { g.cancelAll(); return r }
                if Task.isCancelled { return nil }
                send(next.next(), other: false)
            }
            return nil
        }
        if let d { count(d.usage) }
        Log.note("fast brain \(Int((ContinuousClock.now - c) / .milliseconds(1))) ms, confidence \(d.map { String(format: "%.2f", $0.confidence) } ?? "-")")
        return d
    }

    private func ask(_ model: String, _ q: DecisionRequest, key: String, otherRoute: Bool) async -> Decision? {
        let now = session, s = otherRoute ? (now === direct ? system : direct) : now
        do {
            let (data, r) = try await s.data(for: Self.routerRequest("decisions", q.body(model: model), key: key, timeout: 3))
            let code = (r as? HTTPURLResponse)?.statusCode ?? 0
            if code == 200 {
                if otherRoute, !Task.isCancelled { lock.withLock { _session = s } }
                return Decision(data: data, actions: q.actions)
            }
            Log.note("\(model) refused: http \(code)")
            lock.withLock { if [400, 403, 404, 422].contains(code) { refused.insert(model) }; _problem = code == 403 ? L("判断模型在当前地区不可用", "The decision model is not offered in this region") : Failure.http(code).localizedDescription }
        } catch { if !Task.isCancelled { Log.note("\(model) \(s === direct ? "direct" : "system proxy") failed: \((error as? URLError)?.code.rawValue ?? 0)"); lock.withLock { _problem = (error as? URLError)?.code == .timedOut ? L("模型超时没回话", "The model took too long") : L("网络不通", "No network") } } }
        return nil
    }

    enum Failure: LocalizedError {
        case http(Int), invalidStream
        var errorDescription: String? {
            switch self {
            case .http(401): return L("密钥无效", "the key is not valid")
            case .http(402): return L("余额不足", "insufficient provider credit")
            case .http(let code): return L("模型服务出错 \(code)", "model service error \(code)")
            case .invalidStream: return L("模型返回的流式回复无效或不完整", "invalid or incomplete streaming reply")
            }
        }
    }

    /// A reply that starts arriving at once and is kept until somebody reads it or cancels it.
    struct Talk: Sendable { let pieces: AsyncThrowingStream<String, Error>; let cancel: @Sendable () -> Void }

    /// Streams text from the language model.
    func stream(system sPrompt: String, user: String, picture: Data? = nil, maxTokens: Int = 700) -> Talk {
        // Take a single snapshot before starting the task, including the credential.
        let destination = service
        let (pieces, k) = AsyncThrowingStream<String, Error>.makeStream()
        let t = Task {
            let c = ContinuousClock.now; var first = true
            let now = self.session
            let routes: [URLSession]
            if case .custom(let profile) = destination {
                routes = [profile.base.scheme?.lowercased() == "http" ? self.direct : self.system]
            } else { routes = [now, now === self.direct ? self.system : self.direct] }
            for s in routes {
                do {
                    try Task.checkCancellation()
                    let request = try destination.chat(defaultModel: Self.slow, system: sPrompt, user: user, picture: picture, maxTokens: maxTokens)
                    let (bytes, r) = try await s.bytes(for: request)
                    let code = (r as? HTTPURLResponse)?.statusCode ?? 0
                    guard code == 200 else { throw Failure.http(code) }
                    var complete = false
                    for try await line in bytes.lines where line.hasPrefix("data:") {
                        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
                        if payload == "[DONE]" { complete = true; break }
                        guard let j = try? JSONSerialization.jsonObject(with: Data(payload.utf8)) as? [String: Any] else {
                            if case .custom = destination { throw Failure.invalidStream }
                            continue
                        }
                        if let error = j["error"], !(error is NSNull) { throw Failure.invalidStream }
                        self.count(Usage(answer: j))
                        let choice = (j["choices"] as? [[String: Any]])?.first
                        if case .custom = destination, let reason = choice?["finish_reason"] as? String {
                            guard reason == "stop" else { throw Failure.invalidStream }
                            complete = true
                        }
                        if let d = (choice?["delta"] as? [String: Any])?["content"] as? String, !d.isEmpty {
                            if first { first = false; Log.note("slow brain first token \(Int((ContinuousClock.now - c) / .milliseconds(1))) ms") }
                            k.yield(d)
                        }
                    }
                    // Do not flush a partial action line on a broken custom stream.
                    if case .custom = destination, first || !complete { throw Failure.invalidStream }
                    if first { throw URLError(.cannotParseResponse) }
                    k.finish(); return
                } catch {
                    if Task.isCancelled || !first || error is Failure || s !== now || routes.count == 1 { k.finish(throwing: error); return }
                }
            }
        }
        k.onTermination = { _ in t.cancel() }
        return Talk(pieces: pieces) { t.cancel() }
    }
}
