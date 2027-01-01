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

    @Test func customStepsRequireKnownCandidatesAndRisk() {
        let q = DecisionRequest(heard: "Scroll", state: ScreenState(), actions: [.scroll(6)])
        #expect(q.chatDecision(#"{"answers":{"next":{"choice":"c1","confidence":0.9},"risky":{"noul":0.8}}}"#)?.choice == .act(.scroll(6)))
        #expect(q.chatDecision(#"{"answers":{"next":{"choice":"c1","confidence":0.9}}}"#) == nil)
        #expect(q.chatDecision(#"{"answers":{"next":{"choice":"c99","confidence":0.9},"risky":{"noul":0.1}}}"#) == nil)
    }
}
