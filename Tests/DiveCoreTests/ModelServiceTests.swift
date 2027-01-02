import Foundation
import Testing
@testable import DiveCore

struct ModelServiceTests {
    private func request(_ service: ModelService, image: Data? = nil) throws -> URLRequest {
        try service.chat(defaultModel: "router-default", system: "fixture", user: "hello", picture: image, maxTokens: 123)
    }
    private func body(_ r: URLRequest) throws -> [String: Any] {
        let data = try #require(r.httpBody)
        return try #require(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    @Test func defaultRemainsOpenRouter() throws {
        let service = ModelService.restore(selection: nil, profiles: nil) { "mock-router" }
        let r = try request(service, image: Data([1]))
        #expect(r.url?.absoluteString == "https://openrouter.ai/api/v1/chat/completions")
        #expect(r.value(forHTTPHeaderField: "Authorization") == "Bearer mock-router")
        let j = try body(r)
        #expect(j["model"] as? String == "router-default")
        #expect(j["reasoning"] != nil)
        #expect(j["usage"] != nil)
        #expect(!ModelService.openRouter("").connected)
    }

    @Test func switchAndReloadNeverReuseKeys() throws {
        let a = try APIProfile(address: " https://a.example/gateway/v1/ ", model: " m/a ", key: "mock-a", images: false)
        let b = try APIProfile(address: "https://b.example", model: "b", key: "mock-b", images: true)
        let saved = try JSONDecoder().decode([APIProfile].self, from: JSONEncoder().encode([a, b]))
        let service = ModelService.restore(selection: a.id.uuidString, profiles: saved) { Issue.record("read router key"); return nil }
        let r = try request(service)
        #expect(service.routerKey == nil)
        #expect(r.url?.absoluteString == "https://a.example/gateway/v1/chat/completions")
        #expect(r.httpMethod == "POST")
        #expect(r.value(forHTTPHeaderField: "Authorization") == "Bearer mock-a")
        let j = try body(r)
        #expect(j["model"] as? String == "m/a")
        #expect(j["stream"] as? Bool == true)
        #expect(j["usage"] == nil)
        #expect(j["reasoning"] == nil)
        #expect(throws: ModelService.RequestError.self) { try request(service, image: Data([42])) }
        let other = ModelService.restore(selection: b.id.uuidString, profiles: saved) { "mock-router" }
        let s = try request(other, image: Data([42]))
        #expect(s.url?.absoluteString == "https://b.example/chat/completions")
        #expect(s.value(forHTTPHeaderField: "Authorization") == "Bearer mock-b")
        #expect(r.value(forHTTPHeaderField: "Authorization") == "Bearer mock-a")
        #expect(String(decoding: s.httpBody ?? Data(), as: UTF8.self).contains("image_url"))
    }

    @Test func restoreSelectionAndReturnToRouter() throws {
        let p = try APIProfile(address: "https://provider.example/v1", model: "text", key: "mock-a", images: false)
        let selected = ModelService.restore(selection: p.id.uuidString, profiles: [p]) { "mock-router" }
        #expect(!selected.allowsImages)
        let oldRequest = try request(selected)
        let router = ModelService.restore(selection: nil, profiles: [p]) { "mock-router" }
        #expect(router.routerKey == "mock-router")
        #expect(try request(router).url?.host == "openrouter.ai")
        #expect(oldRequest.url?.host == "provider.example")
        #expect(oldRequest.value(forHTTPHeaderField: "Authorization") == "Bearer mock-a")
        let missing = ModelService.restore(selection: UUID().uuidString, profiles: [p]) { "mock-router" }
        #expect(!missing.connected)
        #expect(!missing.allowsImages)
    }

    @Test func invalidStoredAddressCannotReceiveCredentials() throws {
        let p = try APIProfile(address: "https://provider.example/v1", model: "text", key: "mock-a", images: false)
        var record = try #require(JSONSerialization.jsonObject(with: JSONEncoder().encode(p)) as? [String: Any])
        record["base"] = "http://remote.example"
        let bad = try JSONDecoder().decode(APIProfile.self, from: JSONSerialization.data(withJSONObject: record))
        let service = ModelService.restore(selection: p.id.uuidString, profiles: [bad]) { "mock-router" }
        #expect(!service.connected)
        #expect(throws: APIProfile.Invalid.self) { try request(.custom(bad)) }
        #expect(throws: APIProfile.Invalid.self) { try bad.modelsRequest() }
    }

    @Test func missingCustomCredentialFailsClosed() {
        let service = ModelService.restore(selection: "lost", profiles: nil) { Issue.record("unexpected fallback"); return "mock-router" }
        #expect(!service.connected)
        #expect(throws: ModelService.RequestError.self) { try request(service) }
    }

    @Test func noAuthorizationForKeylessLoopback() throws {
        for host in ["127.0.0.1", "localhost", "[::1]"] {
            let p = try APIProfile(address: "http://\(host):8080/v1", model: "local", key: "", images: false)
            let r = try request(.custom(p))
            #expect(r.value(forHTTPHeaderField: "Authorization") == nil)
        }
    }

    @Test func connectionTestIsReadOnlyAndUsesOnlyTheSelectedCredential() throws {
        let remote = try APIProfile(address: "https://example.org/edge/v1/", model: "private/model", key: "mock-a", images: true)
        let check = try remote.modelsRequest()
        #expect(check.url?.absoluteString == "https://example.org/edge/v1/models")
        #expect(check.httpMethod == "GET")
        #expect(check.httpBody == nil)
        #expect(check.value(forHTTPHeaderField: "Authorization") == "Bearer mock-a")
        #expect(check.cachePolicy == .reloadIgnoringLocalCacheData)
        let local = try APIProfile(address: "http://127.0.0.1:8800", model: "b", key: "", images: false)
        let other = try local.modelsRequest()
        #expect(other.url?.absoluteString == "http://127.0.0.1:8800/models")
        #expect(other.value(forHTTPHeaderField: "Authorization") == nil)
    }

    @Test func modelListRequiresExactIDAndValidResponse() throws {
        let p = try APIProfile(address: "http://localhost/v1", model: "qwen", key: "", images: false)
        #expect(try p.isListed(in: Data(#"{"data":[{"id":"other"},{"id":"qwen","object":"model"}]}"#.utf8)))
        #expect(try !p.isListed(in: Data(#"{"data":[{"id":"qwen:latest"}]}"#.utf8)))
        #expect(try !p.isListed(in: Data(#"{"data":[]}"#.utf8)))
        for payload in ["not-json", #"{"error":"denied"}"#, #"{"data":[{}]}"#] {
            #expect(throws: DecodingError.self) { try p.isListed(in: Data(payload.utf8)) }
        }
    }

    @Test func customFastSlowModelsAndDecisionEndpoint() throws {
        let profile = try APIProfile(address: "https://provider.example/api/v1", model: "chat-model", key: "mock-key", images: false, fastModel: "decider-model", decisionPath: "decisions")
        let maybeDecision = try profile.decisionRequest(DecisionRequest(heard: "click", state: ScreenState(), actions: [.scroll(1)]))
        let decision = try #require(maybeDecision)
        #expect(decision.url?.absoluteString == "https://provider.example/api/v1/decisions")
        #expect(decision.value(forHTTPHeaderField: "Authorization") == "Bearer mock-key")
        let decisionData = try #require(decision.httpBody)
        let payloadObject = try JSONSerialization.jsonObject(with: decisionData)
        let payload = try #require(payloadObject as? [String: Any])
        #expect(payload["model"] as? String == "decider-model")
        let hostPath = try APIProfile(address: "https://provider.example/api/v1", model: "chat-model", key: "mock-key", images: false, fastModel: "decider-model", decisionPath: "/v1/system")
        let hostPathRequest = try hostPath.decisionRequest(Data())
        #expect(hostPathRequest?.url?.absoluteString == "https://provider.example/v1/system")
        let slow = try ModelService.custom(profile).chat(defaultModel: "ignored", system: "s", user: "u", picture: nil, maxTokens: 10)
        let slowData = try #require(slow.httpBody)
        let slowObject = try JSONSerialization.jsonObject(with: slowData)
        let slowBody = try #require(slowObject as? [String: Any])
        #expect(slowBody["model"] as? String == "chat-model")
        let overridden = try ModelService.custom(profile).chat(defaultModel: "ignored", system: "s", user: "u", picture: nil, maxTokens: 10, modelOverride: "decider-model")
        let fastData = try #require(overridden.httpBody)
        let fastObject = try JSONSerialization.jsonObject(with: fastData)
        let fastBody = try #require(fastObject as? [String: Any])
        #expect(fastBody["model"] as? String == "decider-model")
        for bad in ["https://evil.example/system", "../escape", "decision?key=leak", "//evil.example/path"] {
            #expect(throws: APIProfile.Invalid.self) { try APIProfile(address: "https://provider.example/v1", model: "m", key: "k", images: false, decisionPath: bad) }
        }
    }

    @Test func oldCustomProfilesUseTheirChatModelForFastBrain() throws {
        let old = #"{"id":"00000000-0000-0000-0000-000000000001","base":"https://provider.example/v1","model":"chat-model","images":false,"secret":"mock-key"}"#
        let profile = try JSONDecoder().decode(APIProfile.self, from: Data(old.utf8))
        #expect(profile.fastModel == "chat-model" && profile.decisionPath == nil)
        #expect(try profile.edited(address: profile.base.absoluteString, model: "new-chat", key: "", images: false).fastModel == "chat-model")
    }

    @Test func invalidDestinationsAndCredentials() {
        for url in ["", "api.example", "http://api.example", "http://localhost.example", "http://127.0.0.1@remote.example",
                    "https://a.example:65536", "https://a.example:0", "https://u:p@a.example", "file:///tmp",
                    "https://a.example/v1?key=x", "https://a.example/#fragment", "https://a.example/v1/../b",
                    "https://a.example/%2f", "https://a.example/v1/chat/completions/"] {
            #expect(throws: APIProfile.Invalid.self) {
                try APIProfile(address: url, model: "model", key: "mock", images: false)
            }
        }
        for (m, k) in [(" ", "mock"), ("a", ""), ("a", "sk-or-fake"), ("a", "mock\r\nInjected: true")] {
            #expect(throws: APIProfile.Invalid.self) {
                try APIProfile(address: "https://a.example", model: m, key: k, images: false)
            }
        }
    }

    @Test func aStepInOneLine() {
        let q = DecisionRequest(heard: "Scroll", state: ScreenState(), actions: [.scroll(6)])
        func read(_ s: String) -> Decision? { q.decision(line: s) }
        let d = read("c1 0.95 0.02 0.9\n")
        #expect(d?.choice == .act(.scroll(6)) && d?.confidence == 0.95 && d?.risky == 0.02 && d?.single == 0.9)
        for s in ["`c1 0.95, 0.02, 0.9`", "```\nc1 0.95 0.02 0.9\n```", "编号：c1 把握 0.95 风险 0.02 单步 0.9", "C1, .95, .02, .9."] { #expect(read(s) == d, "\(s): \(String(describing: read(s)))") }
        #expect(read("answer 0.9 0 0")?.choice == .answer && read("done 1 0 1")?.choice == .done && read("look 0.8 0 1")?.choice == .look)
        // Without the figures a step counts as risky and as one of several.
        #expect(read("c1").map { $0.risky == 1 && $0.single == 0 && $0.confidence >= 0.45 } == true && read("c1 0.3").map { $0.confidence == 0.3 && $0.risky == 1 } == true)
        // Never a step that was not on offer, and nothing made out of plain talk.
        for s in ["c99 0.9 0.1 0.9", "abc1 0.9 0.1 0.9", "", "\n\n", "0.9 0.1", "SAY fixture-reply", "{}"] { #expect(read(s) == nil, "\(s)") }
        #expect(q.lineQuestion.contains("Scroll") && q.lineQuestion.contains("c1 ") && DecisionRequest.exits.allSatisfy { q.lineQuestion.contains("\n\($0.id) ") })
    }

    @Test func thoughtsAreLeftOut() {
        func run(_ pieces: [String]) -> String { var t = Thoughts(); return pieces.map { t.feed($0) }.joined() + t.finish() }
        #expect(run(["<think>", "click c9?", "</think>", "c1 0.9", " 0 1"]) == "c1 0.9 0 1")
        #expect(run(["\n<th", "ink>a</th", "ink>SAY hi"]) == "SAY hi" && run(["<think>x</think>y"]) == "y")
        #expect(run(["SAY ", "<think> is a tag"]) == "SAY <think> is a tag" && run(["<", "b"]) == "<b" && run(["<th"]) == "<th" && run(["SAY hi"]) == "SAY hi")
        #expect(run(["<think>never ends"]) == "")
    }

    @Test func editingKeepsTheKeyOnlyOnTheSameServer() throws {
        let p = try APIProfile(address: "https://a.example/v1", model: "one", key: "mock-a", images: true)
        let q = try p.edited(address: "https://A.example:443/v2/", model: "two", key: " ", images: false), r = try request(.custom(q))
        #expect(q.id == p.id && q.model == "two" && !q.images && r.value(forHTTPHeaderField: "Authorization") == "Bearer mock-a" && r.url?.path == "/v2/chat/completions")
        #expect(try request(.custom(p.edited(address: "https://a.example/v1", model: "one", key: "mock-b", images: true))).value(forHTTPHeaderField: "Authorization") == "Bearer mock-b")
        // The old key never travels to another server, not even to another port or a name that looks alike.
        for a in ["https://b.example/v1", "https://a.example:8443/v1", "https://a.example.evil.example/v1", "https://sub.a.example/v1", "http://localhost/v1/../"] {
            #expect(throws: APIProfile.Invalid.self, "\(a)") { try p.edited(address: a, model: "one", key: "", images: false) }
        }
        let local = try p.edited(address: "http://localhost:11434/v1", model: "one", key: "", images: false)
        #expect(!local.hasKey && local.isLocal && p.hasKey && !p.isLocal)
    }

    @Test func whatIsSentToOtherServices() throws {
        let p = try APIProfile(address: "https://a.example/v1", model: "m", key: "mock-a", images: false), s = ModelService.custom(p)
        let usual = try body(request(s)), plain = try body(s.chat(defaultModel: "", system: "fixture", user: "hello", picture: nil, maxTokens: 123, plain: true))
        #expect(Set(usual.keys) == ["model", "stream", "messages", "temperature", "stream_options"] && Set(plain.keys) == ["model", "stream", "messages"])   // no max_tokens: a model that thinks first would use them up
        #expect(try body(request(.openRouter("mock-router")))["max_tokens"] as? Int == 123)
        // An OpenRouter key may go to OpenRouter and nowhere else.
        let other = try APIProfile(address: "https://openrouter.ai/api/v1", model: "some/model", key: "sk-or-fake", images: false)
        #expect(try body(request(.custom(other)))["reasoning"] != nil)
        #expect(throws: APIProfile.Invalid.self) { try APIProfile(address: "https://openrouter.ai.example/api/v1", model: "m", key: "sk-or-fake", images: false) }
        #expect(throws: APIProfile.Invalid.self) { try other.edited(address: "https://a.example/v1", model: "m", key: "sk-or-fake", images: false) }
    }

    @Test func twoRequestsAtOnceOnlyWhereThatHelps() throws {
        #expect(ModelService.openRouter("k").sideBySide && !ModelService.openRouter(nil).sideBySide && !ModelService.unavailable.sideBySide)
        #expect(ModelService.custom(try APIProfile(address: "https://a.example/v1", model: "m", key: "k", images: false)).sideBySide)
        #expect(!ModelService.custom(try APIProfile(address: "http://[::1]:1234/v1", model: "m", key: "", images: false)).sideBySide)
    }

    @Test func closeNamesForASlip() throws {
        let p = try APIProfile(address: "http://localhost/v1", model: "deepseek-v4-flash", key: "", images: false)
        let list = Data(#"{"data":[{"id":"whisper"},{"id":"deepseek-v4.1-pro"},{"id":"deepseek-v4.1-flash"},{"id":"tts"}]}"#.utf8)
        #expect(p.similar(in: list, 2) == ["deepseek-v4.1-flash", "deepseek-v4.1-pro"] && p.similar(in: Data("no".utf8)).isEmpty)
    }
}
