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
    private var refused: Set<String> = [], strict: Set<UUID> = []   // models that are not offered here; services that take nothing but the bare question
    private var _problem = ""
    /// Why the last request failed, in words for the user.
    var problem: String { lock.withLock { _problem } }
    var service: ModelService { lock.withLock { _service } }
    func use(_ service: ModelService) {
        lock.withLock { _service = service; refused = []; strict = []; _problem = ""; _session = system }
    }
    /// Everything used since the app was opened.
    var used: Usage { lock.withLock { _used } }
    /// Called after every answer with what it took.
    var onUse: (@Sendable (Usage) -> Void)?
    private func count(_ u: Usage) { guard u != Usage() else { return }; lock.withLock { _used += u }; onUse?(u) }
    private var session: URLSession { lock.withLock { _session } }

    /// `only` is for trying a service out without choosing it.
    init(only: ModelService? = nil) {
        let a = URLSessionConfiguration.ephemeral; a.timeoutIntervalForRequest = 20
        let b = URLSessionConfiguration.ephemeral; b.timeoutIntervalForRequest = 20; b.connectionProxyDictionary = [:]
        for config in [a, b] { config.httpShouldSetCookies = false; config.urlCredentialStorage = nil }
        system = URLSession(configuration: a, delegate: NoRedirects(), delegateQueue: nil)
        direct = URLSession(configuration: b, delegate: NoRedirects(), delegateQueue: nil)
        _session = system
        _service = only ?? Connections.restore()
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

    /// Tries a profile out without choosing it: looks for the model in the service's list, then has it pick a button on a made-up screen, as in real use. Nothing of the user's is sent.
    static func test(_ p: APIProfile) async -> (good: Bool, words: String) {
        var unknown: Data?
        switch await list(p) {
        case .failure(let e): return (false, e.words)
        case .success(let d): if let d, (try? p.isListed(in: d)) == false { unknown = d }
        }
        let b = Brain(only: .custom(p)), c = ContinuousClock.now
        func button(_ n: String, _ x: CGFloat) -> ScreenItem { ScreenItem(kind: "按钮", name: n, frame: CGRect(x: x, y: 40, width: 80, height: 30)) }
        let want = button(L("新建文件夹", "New Folder"), 40), others = [button(L("排序", "Sort"), 140), button(L("分享", "Share"), 240)]
        var screen = ScreenState(); screen.app = L("访达", "Finder"); screen.items = [want] + others
        let d = await b.decide(DecisionRequest(heard: L("点一下新建文件夹", "Click New Folder"), state: screen, actions: Candidates.build(goal: want.name, state: screen)))
        let s = String(format: "%.1f", (ContinuousClock.now - c) / .seconds(1))
        if let d {
            if case .act(.click(let i)) = d.choice, i.name == want.name { return (true, L("能用，回话 \(s) 秒", "It works. Answered in \(s) s")) }
            return (false, L("连上了，但它没选对按钮，用起来会常出错", "Connected, but it picked the wrong button, so expect mistakes"))
        }
        if let unknown {
            let names = p.similar(in: unknown).joined(separator: L("、", ", "))
            return (false, L("连上了，但没有这个模型", "Connected, but there is no such model") + (names.isEmpty ? "" : L("。它有：", ". It has: ") + names))
        }
        return (false, b.problem.isEmpty ? L("连上了，但它没按格式回答，换个模型试试", "Connected, but it did not answer in the right form. Try another model") : L("没连上：", "No luck: ") + b.problem)
    }
    private struct Refusal: Error { let words: String }
    /// The models a service offers; nil when it keeps no list, which is no fault.
    private static func list(_ profile: APIProfile) async -> Result<Data?, Refusal> {
        func no(_ zh: String, _ en: String) -> Result<Data?, Refusal> { .failure(Refusal(words: L(zh, en))) }
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil; config.httpCookieStorage = nil; config.urlCredentialStorage = nil; config.timeoutIntervalForResource = 15
        if profile.isLocal { config.connectionProxyDictionary = [:] }
        let session = URLSession(configuration: config, delegate: NoRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        do {
            let (bytes, response) = try await session.bytes(for: profile.modelsRequest())
            switch (response as? HTTPURLResponse)?.statusCode ?? 0 {
            case 200: break
            case 300..<400: return no("这个地址会跳转，请填最终的地址", "This address redirects. Enter the final one")
            case 401, 403: return no("密钥不对，或者没有权限", "The key is wrong or not allowed in")
            case 429: return no("请求太多，过一会儿再试", "Too many requests. Try again later")
            case 500...: return no("对方的服务出错了，过一会儿再试", "The service has a fault. Try again later")
            default: return .success(nil)
            }
            var data = Data()
            for try await byte in bytes { guard data.count < 2 * 1024 * 1024 else { return .success(nil) }; data.append(byte) }
            return .success((try? profile.isListed(in: data)) == nil ? nil : data)
        } catch URLError.timedOut { return no("等太久，没有回音", "No answer in time")
        } catch { return no(profile.isLocal ? "连不上，这台 Mac 上的模型服务开了吗？" : "连不上，检查一下地址和网络", profile.isLocal ? "Cannot connect. Is the model service on this Mac running?" : "Cannot connect. Check the address and the network") }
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
        if case .custom = service { return await line(q) }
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

    /// Other services have no decision models, so the chat model is asked for a single line. That takes a second or two instead of half a second.
    private func line(_ q: DecisionRequest) async -> Decision? {
        let c = ContinuousClock.now, t = stream(system: DecisionRequest.lineRules, user: q.lineQuestion, note: false)
        lock.withLock { _problem = "" }
        let limit = Task { try await Task.sleep(for: .seconds(20)); t.cancel() }
        defer { t.cancel(); limit.cancel() }
        var out = ""
        do { for try await p in t.pieces { out += p; if out.drop(while: \.isWhitespace).contains(where: \.isNewline) { break } } }   // one line is all that is wanted
        catch { if !Task.isCancelled { lock.withLock { _problem = (error as? URLError) == nil ? error.localizedDescription : (error as? URLError)?.code == .timedOut ? L("模型超时没回话", "The model took too long") : L("网络不通", "No network") } } }
        let d = q.decision(line: out)
        if d == nil, !out.isEmpty { lock.withLock { _problem = L("模型没按格式回答", "the model did not answer in the right form") } }
        Log.note("chat as fast brain \(Int((ContinuousClock.now - c) / .milliseconds(1))) ms, confidence \(d.map { String(format: "%.2f", $0.confidence) } ?? "-")")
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
        case http(Int), invalidStream, cut
        var errorDescription: String? {
            switch self {
            case .http(401): return L("密钥无效", "the key is not valid")
            case .http(402): return L("余额不足", "insufficient provider credit")
            case .http(429): return L("请求太多，服务商让等一会儿", "too many requests, the provider says to wait")
            case .http(let code): return L("模型服务出错 \(code)", "model service error \(code)")
            case .cut: return L("模型话没说完就被服务商截断了", "the provider cut the reply short")
            case .invalidStream: return L("模型返回的流式回复无效或不完整", "invalid or incomplete streaming reply")
            }
        }
    }

    /// A reply that starts arriving at once and is kept until somebody reads it or cancels it.
    struct Talk: Sendable { let pieces: AsyncThrowingStream<String, Error>; let cancel: @Sendable () -> Void }

    /// Streams text from the language model.
    func stream(system sPrompt: String, user: String, picture: Data? = nil, maxTokens: Int = 700, note: Bool = true) -> Talk {
        let destination = service   // one look for the whole request, so that address and key always belong together
        let (pieces, k) = AsyncThrowingStream<String, Error>.makeStream()
        let t = Task { [self] in
            let c = ContinuousClock.now; var first = true
            var tries: [(by: URLSession, plain: Bool)], own: APIProfile?
            if case .custom(let p) = destination {
                own = p; let s = p.isLocal ? direct : system
                // A service that refuses the usual settings is asked once more without them, and from then on always like that.
                tries = lock.withLock { strict.contains(p.id) } ? [(s, true)] : [(s, false), (s, true)]
            } else { let now = session; tries = [(now, false), (now === direct ? system : direct, false)] }
            for (n, x) in tries.enumerated() {
                do {
                    try Task.checkCancellation()
                    let (bytes, r) = try await x.by.bytes(for: destination.chat(defaultModel: Self.slow, system: sPrompt, user: user, picture: picture, maxTokens: maxTokens, plain: x.plain))
                    let code = (r as? HTTPURLResponse)?.statusCode ?? 0
                    if own != nil, !x.plain, [400, 422].contains(code) { Log.note("settings refused: http \(code), asking without them"); continue }
                    guard code == 200 else { throw Failure.http(code) }
                    if let own, x.plain { lock.withLock { _ = strict.insert(own.id) } }
                    var complete = false, usage = Usage(), thoughts = Thoughts()
                    defer { count(usage) }
                    func give(_ s: String) {
                        guard !s.isEmpty else { return }
                        if first { first = false; if note { Log.note("slow brain first token \(Int((ContinuousClock.now - c) / .milliseconds(1))) ms") } }
                        k.yield(s)
                    }
                    for try await line in bytes.lines where line.hasPrefix("data:") {
                        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
                        if payload == "[DONE]" { complete = true; break }
                        guard let j = try? JSONSerialization.jsonObject(with: Data(payload.utf8)) as? [String: Any] else { if own != nil { throw Failure.invalidStream }; continue }
                        if let error = j["error"], !(error is NSNull) { throw Failure.invalidStream }
                        let u = Usage(answer: j); if u != Usage() { usage = u }   // some services repeat the running total with every piece
                        let choice = (j["choices"] as? [[String: Any]])?.first
                        if let d = (choice?["delta"] as? [String: Any])?["content"] as? String { give(own == nil ? d : thoughts.feed(d)) }
                        if own != nil, let reason = choice?["finish_reason"] as? String, !reason.isEmpty {
                            if reason == "length" { throw Failure.cut }
                            guard !["error", "content_filter"].contains(reason) else { throw Failure.invalidStream }
                            complete = true
                        }
                    }
                    if own != nil { give(thoughts.finish()) }
                    // A line that broke off half way must not be carried out.
                    if own != nil, first || !complete { throw Failure.invalidStream }
                    if first { throw URLError(.cannotParseResponse) }
                    k.finish(); return
                } catch {
                    if Task.isCancelled || !first || error is Failure || own != nil || n == tries.count - 1 { k.finish(throwing: error); return }
                }
            }
        }
        k.onTermination = { _ in t.cancel() }
        return Talk(pieces: pieces) { t.cancel() }
    }
}
