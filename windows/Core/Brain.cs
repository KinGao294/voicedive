using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>Talks to the models. Keeps connections warm and uses whichever network route answers first.</summary>
public sealed partial class Brain
{
    /// <summary>Tried in order; one that refuses (for example because it is not offered in this region) is skipped for the rest of the run.</summary>
    public static string[] FastModels = ["perplexity/guardian-1-decider", "nvidia/nemotron-3.5-decision-8b", "cloudflare/clef-flash", "subquadratic/subq-snap-1.3"];
    public static string Slow = "qwen/qwen3.8-flash";
    readonly string at; readonly HttpClient system, direct; volatile HttpClient session;
    readonly Lock gate = new(); Usage used; readonly HashSet<string> refused = []; volatile string problem = ""; volatile string? key;
    /// <summary>Why the last request failed, in words for the user.</summary>
    public string Problem => problem;
    public string? Key { get => key; set => key = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
    volatile ApiProfile? custom;
    public ApiProfile? Custom => custom;
    public bool Connected => custom != null || Key != null;
    internal bool SideBySide => custom is { } p ? !p.Local : Key != null;
    internal bool AllowsImages => custom?.Images ?? true;
    public void Choose(ApiProfile? profile) { custom = profile; problem = ""; }
    readonly HashSet<Guid> strict = [];
    /// <summary>Everything used since the app was opened.</summary>
    public Usage Used { get { lock (gate) return used; } }
    /// <summary>Called after every answer with what it took, on any thread.</summary>
    public Action<Usage>? OnUse;
    void Count(Usage u) { if (u == default) return; lock (gate) used += u; OnUse?.Invoke(u); }

    public Brain(string? key = null, string at = "https://openrouter.ai/api/v1/")
    {
        this.at = at; Key = key;
        static HttpClient Route(bool proxy) => new(new SocketsHttpHandler { UseProxy = proxy, AllowAutoRedirect = false, UseCookies = false, PooledConnectionIdleTimeout = TimeSpan.FromSeconds(90), PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(6), AutomaticDecompression = DecompressionMethods.All, EnableMultipleHttp2Connections = true }) { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestVersion = HttpVersion.Version20, DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower };
        system = Route(true); direct = Route(false); session = system;
    }
    HttpClient Other(HttpClient c) => c == direct ? system : direct;
    string Name(HttpClient c) => c == direct ? "direct" : "system proxy";

    HttpRequestMessage Request(string path, string? body, string? bearer, string? root = null)
    {
        var r = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, (root ?? at) + path) { Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionOrLower };
        if (body != null) r.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (bearer != null) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return r;
    }
    async Task<(int Code, string Text)> Ask(HttpClient c, string path, string? body, double seconds, CancellationToken ct, string? bearer = null)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var q = Request(path, body, bearer ?? key); using var r = await c.SendAsync(q, cts.Token).ConfigureAwait(false);
        return ((int)r.StatusCode, await r.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false));
    }

    /// <summary>Opens connections and picks the faster of the system proxy and a direct route.</summary>
    public async Task Warm(CancellationToken ct = default)
    {
        if (custom != null || key == null) return;
        async Task<(HttpClient, double)?> Try(HttpClient c)
        {
            try
            {
                double t = 0;
                for (int i = 0; i < 3; i++) { var s = Clock.Now; if ((await Ask(c, "key", null, 4, ct).ConfigureAwait(false)).Code != 200) return null; if (i > 0) t += Clock.Now - s; }
                return (c, t / 2);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return null; }
        }
        (HttpClient C, double T)? best = null; var open = new List<Task<(HttpClient, double)?>> { Try(system), Try(direct) };
        while (open.Count > 0)
        {
            var t = await Task.WhenAny(open).ConfigureAwait(false); open.Remove(t);
            if (await t.ConfigureAwait(false) is { } r && r.Item2 < (best?.T ?? double.MaxValue)) { best = r; session = r.Item1; }   // the first route that works is used at once; a dead one can take seconds to give up
        }
        Log.Note(best is { } b ? $"network {Name(b.C)}, round trip {b.T * 1000:0} ms" : "network unreachable");
    }
    /// <summary>Keeps both connections open between commands, so none of them pays for a new handshake.</summary>
    public async Task KeepWarm(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await Task.Delay(8000, ct).ConfigureAwait(false); if (custom != null || key == null) continue;
                async Task Ping(HttpClient c) { try { await Ask(c, "key", null, 4, ct).ConfigureAwait(false); } catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { } }
                await Task.WhenAll(Ping(system), Ping(direct)).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>What OpenRouter says to a key, over whichever route answers first; null when neither does.</summary>
    async Task<(int Code, HttpClient By)?> Answer(string k)
    {
        using var cts = new CancellationTokenSource();
        async Task<(int, HttpClient)?> Try(HttpClient c) { try { var r = await Ask(c, "key", null, 10, cts.Token, k).ConfigureAwait(false); return (r.Code, c); } catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return null; } }
        var open = new List<Task<(int, HttpClient)?>> { Try(system), Try(direct) };
        while (open.Count > 0) { var t = await Task.WhenAny(open).ConfigureAwait(false); open.Remove(t); if (await t.ConfigureAwait(false) is { Item1: < 500 } r) { cts.Cancel(); return r; } }
        return null;
    }
    /// <summary>Whether OpenRouter knows this key; null when it cannot be reached.</summary>
    public async Task<bool?> Accepts(string k) => await Answer(k).ConfigureAwait(false) is { } a ? a.Code == 200 : null;
    /// <summary>Turns the code from the browser sign-in into a key. The code works once, so it is sent once, over a route that is known to work.</summary>
    public async Task<string?> Redeem(string code, string verifier)
    {
        if (await Answer("none").ConfigureAwait(false) is not { } route) { Log.Note("sign-in: network unreachable"); return null; }
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var q = Request("auth/keys", new JsonObject { ["code"] = code, ["code_verifier"] = verifier, ["code_challenge_method"] = "S256" }.ToJsonString(), null); using var r = await route.By.SendAsync(q, cts.Token).ConfigureAwait(false);
            Log.Note($"sign-in answered: http {(int)r.StatusCode}"); if (r.StatusCode != HttpStatusCode.OK) return null;
            using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false)); return d.RootElement.TryGetProperty("key", out var k) ? k.GetString() : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException) { Log.Note("sign-in: no answer"); return null; }
    }

    /// <summary>Asks the decision model. If it is slow or refuses, the next model is asked too, and the earliest answer wins.</summary>
    public async Task<Decision?> Decide(DecisionRequest q, CancellationToken ct = default)
    {
        var profile = custom;
        if (ct.IsCancellationRequested) return null;
        if (profile != null) return await Line(profile, q, ct).ConfigureAwait(false);
        if (key == null) return null;
        var c = Clock.Now; string[] models; lock (gate) models = [.. FastModels.Where(m => !refused.Contains(m))]; if (models.Length == 0) models = FastModels;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); var next = 0; var open = new List<Task<Decision?>>();
        // The first model is asked over both routes at once; the next model joins if both are slow or fail.
        void Send(bool other) => open.Add(One(models[next], q, other, cts.Token));
        Send(false); Send(true); next = 1;
        async Task<Decision?> Late() { try { await Task.Delay(900, cts.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } return null; }
        open.Add(Late()); Decision? d = null;
        while (open.Count > 0 && d == null)
        {
            var t = await Task.WhenAny(open).ConfigureAwait(false); open.Remove(t); d = await t.ConfigureAwait(false);
            if (ct.IsCancellationRequested) break;
            if (d == null && next < models.Length) { Send(false); next++; }
        }
        cts.Cancel(); if (d != null) Count(d.Usage);
        Log.Note($"fast brain {(Clock.Now - c) * 1000:0} ms, confidence {(d == null ? "-" : d.Confidence.ToString("0.00"))}");
        return ct.IsCancellationRequested ? null : d;
    }
    async Task<Decision?> One(string model, DecisionRequest q, bool otherRoute, CancellationToken ct)
    {
        var now = session; var c = otherRoute ? Other(now) : now;
        try
        {
            var (code, text) = await Ask(c, "decisions", q.Body(model), 3, ct).ConfigureAwait(false);
            if (code == 200) { if (otherRoute && !ct.IsCancellationRequested) session = c; return Decision.Read(text, q.Actions); }
            Log.Note($"{model} refused: http {code}"); if (code is 400 or 403 or 404 or 422) lock (gate) refused.Add(model);
            problem = code == 403 ? L("判断模型在当前地区不可用", "The decision model is not offered in this region") : Say(code);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) { Log.Note($"{model} {Name(c)} failed: {e.GetType().Name}"); problem = e is OperationCanceledException ? L("模型超时没回话", "The model took too long") : L("网络不通", "No network"); }
        }
        return null;
    }
    static string Say(int code) => code switch
    {
        >= 300 and < 400 => L("地址发生跳转，请填写最终地址", "This address redirects. Enter the final URL"),
        401 or 403 => L("密钥无效或没有权限", "Invalid key or insufficient permissions"),
        402 => L("余额不足", "Insufficient provider credit"),
        429 => L("请求过多，请稍后再试", "Too many requests. Try again later"),
        _ => L($"模型服务出错 {code}", $"model service error {code}")
    };
    public sealed class ModelException(string why) : Exception(why);

    /// <summary>A reply that starts arriving at once and is kept until somebody reads it or cancels it.</summary>
    public sealed class Talk
    {
        internal readonly Channel<string> Pipe = Channel.CreateUnbounded<string>(new() { SingleReader = true, SingleWriter = true }); internal readonly CancellationTokenSource Cts = new();
        public IAsyncEnumerable<string> Pieces(CancellationToken ct) => Pipe.Reader.ReadAllAsync(ct);
        public void Cancel() => Cts.Cancel();
    }

    /// <summary>Take one snapshot for both the address and the credentials, including retries.</summary>
    public Talk Stream(string system, string user, byte[]? picture = null, int maxTokens = 700)
        => Chat(custom, system, user, picture, maxTokens);

    Talk Chat(ApiProfile? profile, string system, string user, byte[]? picture, int maxTokens, CancellationToken ct = default)
    {
        var t = new Talk();
        var bearer = profile == null ? key : profile.Secret;
        if ((profile == null && bearer == null) || (picture != null && profile?.Images == false))
        {
            t.Pipe.Writer.TryComplete(new ModelException(L("没有连接模型或未允许截图", "No connected model or screenshots disabled")));
            return t;
        }
        JsonNode content = user;
        if (picture != null) content = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = user }, new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(picture) } });
        var body = new JsonObject
        {
            ["model"] = profile?.Model ?? Slow, ["stream"] = true,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = system }, new JsonObject { ["role"] = "user", ["content"] = content }),
        };
        var plain = profile == null ? null : body.ToJsonString(Json.Loose);
        body["temperature"] = 0.2;
        if (profile == null || profile.Root.Host == "openrouter.ai") body["reasoning"] = new JsonObject { ["enabled"] = false };
        if (profile == null) { body["max_tokens"] = maxTokens; body["usage"] = new JsonObject { ["include"] = true }; }
        else body["stream_options"] = new JsonObject { ["include_usage"] = true };
        _ = Task.Run(() => Run(t, profile, bearer, body.ToJsonString(Json.Loose), plain, ct));
        return t;
    }

    HttpClient RouteFor(ApiProfile p) => p.Local ? direct : system;
    static ModelException InvalidStream() => new(L("流式回复无效或不完整", "Invalid or incomplete streaming reply"));

    async Task Run(Talk t, ApiProfile? profile, string? bearer, string body, string? plain, CancellationToken parent)
    {
        var c = Clock.Now; var first = true; var w = t.Pipe.Writer;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(parent, t.Cts.Token);
        var ct = stop.Token;
        var route = profile == null ? session : RouteFor(profile);
        var minimal = false;
        if (profile != null) lock (gate) minimal = strict.Contains(profile.Id);
        var timeout = profile == null ? 7000 : 45000;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            Usage usage = default;
            try
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct); patience.CancelAfter(timeout);
                using var q = Request("chat/completions", minimal ? plain : body, bearer, profile == null ? null : profile.Address + "/");
                using var r = await route.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, patience.Token).ConfigureAwait(false);
                if (profile != null && !minimal && (int)r.StatusCode is 400 or 422) { minimal = true; continue; }
                if (r.StatusCode != HttpStatusCode.OK) throw new ModelException(Say((int)r.StatusCode));
                if (profile != null && minimal) lock (gate) strict.Add(profile.Id);
                using var lines = new StreamReader(await r.Content.ReadAsStreamAsync(patience.Token).ConfigureAwait(false), Encoding.UTF8);
                var complete = false; var thoughts = new Thoughts();
                void Give(string d)
                {
                    if (d.Length == 0) return;
                    if (first) { first = false; Log.Note($"slow brain first token {(Clock.Now - c) * 1000:0} ms"); }
                    w.TryWrite(d);
                }
                while (await lines.ReadLineAsync(patience.Token).ConfigureAwait(false) is { } line)
                {
                    patience.CancelAfter(timeout);
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    var payload = line.AsMemory(5).Trim();
                    if (payload.Span.SequenceEqual("[DONE]")) { complete = true; break; }
                    try
                    {
                        using var j = JsonDocument.Parse(payload); var root = j.RootElement;
                        if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null) throw InvalidStream();
                        var u = Usage.Of(root); if (u != default) usage = u; // cumulative on some services
                        if (!root.TryGetProperty("choices", out var l) || l.GetArrayLength() == 0) continue;
                        var choice = l[0];
                        if (profile != null && choice.TryGetProperty("finish_reason", out var reason) && reason.GetString() is { Length: > 0 } end)
                        {
                            if (end == "length") throw new ModelException(L("模型回复被截断", "The provider cut the reply short"));
                            if (end != "stop") throw InvalidStream();
                            complete = true;
                        }
                        if (choice.TryGetProperty("delta", out var x) && x.TryGetProperty("content", out var y) && y.ValueKind == JsonValueKind.String)
                        {
                            var d = y.GetString()!; Give(profile == null ? d : thoughts.Feed(d));
                        }
                    }
                    catch (Exception e) when (e is JsonException or InvalidOperationException) { if (profile != null) throw InvalidStream(); }
                }
                if (profile != null && (first || !complete)) throw InvalidStream();
                Count(usage); usage = default;
                w.TryComplete(); return;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or ModelException)
            {
                if (ct.IsCancellationRequested) { w.TryComplete(new OperationCanceledException()); return; }
                if (profile == null && first && attempt == 0 && e is not ModelException) { route = Other(route); continue; }
                w.TryComplete(e is ModelException ? e : new ModelException(e is OperationCanceledException ? L("模型超时没回话", "The model took too long") : L("网络不通", "No network"))); return;
            }
            finally { Count(usage); }
        }
    }

    // A leading <think> block can straddle several chunks. Never feed it to the action parser.
    sealed class Thoughts
    {
        string? held = ""; bool inside;
        public string Feed(string piece)
        {
            if (held == null) return piece;
            var text = held + piece;
            if (!inside)
            {
                var start = text.TrimStart();
                if (start.StartsWith("<think>", StringComparison.Ordinal)) inside = true;
                else if ("<think>".StartsWith(start, StringComparison.Ordinal)) { held = start; return ""; }
                else { held = null; return text; }
            }
            var end = text.IndexOf("</think>", StringComparison.Ordinal);
            if (end < 0) { held = text[Math.Max(0, text.Length - 7)..]; return ""; }
            held = null; return text[(end + 8)..].TrimStart();
        }
    }
}
