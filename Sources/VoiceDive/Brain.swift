import Foundation
import DiveCore

/// Talks to the models. Keeps connections warm and uses whichever network route answers first.
final class Brain: @unchecked Sendable {
    /// Tried in order; one that refuses (for example because it is not offered in this region) is skipped for the rest of the run.
    static let fastModels = UserDefaults.standard.stringArray(forKey: "fastModels") ?? ["perplexity/guardian-1-decider", "nvidia/nemotron-3.5-decision-8b", "cloudflare/clef-flash", "subquadratic/subq-snap-1.3"]
    static let slow = UserDefaults.standard.string(forKey: "slowModel") ?? "qwen/qwen3.8-flash"
    private let system: URLSession, direct: URLSession
    private let lock = NSLock()
    private var _endpoint: Endpoint
    private var _session: URLSession
    private var _used = Usage()
    private var _key: String?
    private var refused: Set<String> = []
    private var _problem = ""
    /// Why the last request failed, in words for the user.
    var problem: String { lock.withLock { _problem } }
    var key: String? { get { lock.withLock { _key } } set { lock.withLock { _key = newValue } } }
    var endpoint: Endpoint { lock.withLock { _endpoint } }
    /// The address and the key it goes with, read together so a request never mixes one with the other.
    private var shot: (endpoint: Endpoint, key: String?) { lock.withLock { (_endpoint, _key) } }
    /// Whether requests can be sent: a key, or a service on this Mac that may not need one.
    var ready: Bool { let s = shot; return s.endpoint.ready(s.key) }
    /// Everything used since the app was opened.
    var used: Usage { lock.withLock { _used } }
    /// Called after every answer with what it took.
    var onUse: (@Sendable (Usage) -> Void)?
    private func count(_ u: Usage) { guard u != Usage() else { return }; lock.withLock { _used += u }; onUse?(u) }
    private var session: URLSession { lock.withLock { _session } }

    init() {
        let e = Endpoint.configured(), a = URLSessionConfiguration.ephemeral, b = URLSessionConfiguration.ephemeral
        a.timeoutIntervalForRequest = 20; b.timeoutIntervalForRequest = 20; b.connectionProxyDictionary = [:]
        system = URLSession(configuration: a); direct = URLSession(configuration: b); _session = system; _endpoint = e
        _key = Keychain.read(Keychain.account(for: e)).flatMap { $0.isEmpty ? nil : $0 }
    }
    /// Points the brain at another address and picks up the key kept for it.
    func retarget(_ e: Endpoint) {
        let k = Keychain.read(Keychain.account(for: e)).flatMap { $0.isEmpty ? nil : $0 }
        lock.withLock { _endpoint = e; _key = k; refused.removeAll(); _problem = "" }
    }

    /// Opens connections and picks the faster of the system proxy and a direct route.
    func warm() async {
        let at = shot
        guard at.endpoint.ready(at.key) else { return }
        let best = await withTaskGroup(of: (URLSession, Double)?.self) { g -> (URLSession, Double)? in
            for s in [system, direct] {
                g.addTask {
                    var t = 0.0
                    for i in 0..<3 {
                        let c = ContinuousClock.now
                        guard let (_, r) = try? await s.data(for: self.request(nil, nil, timeout: 4, at: at)), (r as? HTTPURLResponse)?.statusCode == 200 else { return nil }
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
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(8))
            let at = shot
            guard !Task.isCancelled, at.endpoint.ready(at.key) else { continue }
            let r = request(nil, nil, timeout: 4, at: at)
            async let a = try? system.data(for: r)
            async let b = try? direct.data(for: r)
            _ = await (a, b)
        }
    }

    private func request(_ path: String?, _ body: Data?, timeout: Double, at target: (endpoint: Endpoint, key: String?)? = nil) -> URLRequest {
        let (e, k) = target ?? shot
        var r = URLRequest(url: e.url.appending(path: path ?? e.probe), timeoutInterval: timeout)
        r.httpMethod = body == nil ? "GET" : "POST"; r.httpBody = body
        if let a = e.authorization(k) { r.setValue(a, forHTTPHeaderField: "Authorization") }
        r.setValue("application/json", forHTTPHeaderField: "Content-Type")
        return r
    }

    /// What an API says to a key, over whichever route answers first; nil when neither does.
    private func answer(to k: String, at e: Endpoint) async -> (code: Int, by: URLSession)? {
        await withTaskGroup(of: (Int, URLSession)?.self) { g in
            for s in [system, direct] {
                g.addTask {
                    let r = self.request(nil, nil, timeout: 10, at: (e, k))
                    return ((try? await s.data(for: r))?.1 as? HTTPURLResponse).map { ($0.statusCode, s) }
                }
            }
            for await a in g { if let a, a.0 < 500 { g.cancelAll(); return (a.0, a.1) } }
            return nil
        }
    }
    /// Whether the API at this address knows this key; nil when it cannot be reached.
    func accepts(_ k: String, at e: Endpoint) async -> Bool? { await answer(to: k, at: e).map { $0.code == 200 } }
    /// Turns the code from the browser sign-in into a key. The code works once, so it is sent once, over a route that is known to work.
    func redeem(code: String, verifier: String) async -> String? {
        guard let route = await answer(to: "none", at: .openRouter)?.by, let body = try? JSONSerialization.data(withJSONObject: ["code": code, "code_verifier": verifier, "code_challenge_method": "S256"]) else { Log.note("sign-in: network unreachable"); return nil }
        let r = request("auth/keys", body, timeout: 15, at: (.openRouter, nil))
        guard let (d, a) = try? await route.data(for: r), let c = (a as? HTTPURLResponse)?.statusCode else { Log.note("sign-in: no answer"); return nil }
        Log.note("sign-in answered: http \(c)")
        return c == 200 ? (try? JSONSerialization.jsonObject(with: d) as? [String: Any])?["key"] as? String : nil
    }

    /// Asks the decision model. If it is slow or refuses, the next model is asked too, and the earliest answer wins.
    func decide(_ q: DecisionRequest) async -> Decision? {
        let c = ContinuousClock.now
        var models = Self.fastModels.filter { m in lock.withLock { !refused.contains(m) } }
        if models.isEmpty { models = Self.fastModels }
        let d = await withTaskGroup(of: Decision?.self) { g -> Decision? in
            // The first model is asked over both routes at once; the next model joins if both are slow or fail.
            var next = models.makeIterator(), open = 0
            func send(_ m: String?, other: Bool) { if let m { open += 1; g.addTask { await self.ask(m, q, otherRoute: other) } } }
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

    private func ask(_ model: String, _ q: DecisionRequest, otherRoute: Bool) async -> Decision? {
        let now = session, s = otherRoute ? (now === direct ? system : direct) : now
        do {
            let (data, r) = try await s.data(for: request("decisions", q.body(model: model), timeout: 3))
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

    enum Failure: LocalizedError { case http(Int); var errorDescription: String? { switch self { case .http(let c): c == 401 ? L("密钥无效", "the key is not valid") : c == 402 ? L("余额不足", "the OpenRouter balance is used up") : L("模型服务出错 \(c)", "model service error \(c)") } } }

    /// A reply that starts arriving at once and is kept until somebody reads it or cancels it.
    struct Talk: Sendable { let pieces: AsyncThrowingStream<String, Error>; let cancel: @Sendable () -> Void }

    /// Streams text from the language model.
    func stream(system s: String, user: String, picture: Data? = nil, maxTokens: Int = 700) -> Talk {
        var content: Any = user
        if let p = picture { content = [["type": "text", "text": user], ["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\(p.base64EncodedString())"]]] }
        let at = shot
        var payload: [String: Any] = ["model": Self.slow, "stream": true, "max_tokens": maxTokens, "temperature": 0.2, "messages": [["role": "system", "content": s], ["role": "user", "content": content]]]
        if at.endpoint.isOpenRouter { payload["reasoning"] = ["enabled": false]; payload["usage"] = ["include": true] } else { payload["stream_options"] = ["include_usage": true] }
        let body = try? JSONSerialization.data(withJSONObject: payload)
        let (pieces, k) = AsyncThrowingStream<String, Error>.makeStream()
        let t = Task {
            let c = ContinuousClock.now; var first = true
            let now = self.session
            for route in [now, now === self.direct ? self.system : self.direct] {   // the other route takes over if this one says nothing
                do {
                    let (bytes, r) = try await route.bytes(for: self.request("chat/completions", body, timeout: 7, at: at))
                    let code = (r as? HTTPURLResponse)?.statusCode ?? 0
                    guard code == 200 else { throw Failure.http(code) }
                    for try await line in bytes.lines where line.hasPrefix("data: {") {
                        guard let j = try? JSONSerialization.jsonObject(with: Data(line.dropFirst(6).utf8)) as? [String: Any] else { continue }
                        self.count(Usage(answer: j))
                        if let d = ((j["choices"] as? [[String: Any]])?.first?["delta"] as? [String: Any])?["content"] as? String, !d.isEmpty {
                            if first { first = false; Log.note("slow brain first token \(Int((ContinuousClock.now - c) / .milliseconds(1))) ms") }
                            k.yield(d)
                        }
                    }
                    k.finish(); return
                } catch {
                    if Task.isCancelled || !first || error is Failure || route !== now { k.finish(throwing: error); return }
                }
            }
        }
        k.onTermination = { _ in t.cancel() }
        return Talk(pieces: pieces) { t.cancel() }
    }
}
