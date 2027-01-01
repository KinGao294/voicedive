using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace VoiceDive.Tests;

public sealed class CustomApiTests : IDisposable
{
    readonly Mock server = new();
    public void Dispose() => server.Dispose();
    ApiProfile Profile(string key = "test-only", bool images = false) => ApiProfile.Create(server.At + "v1/", "my/model", key, images);
    static async Task<string> Read(Brain.Talk t)
    {
        using var limit = new CancellationTokenSource(5000);
        var s = ""; try { await foreach (var piece in t.Pieces(limit.Token)) s += piece; return s; }
        finally { t.Cancel(); }
    }
    static string Piece(string text) => "data:" + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = text } } } }) + "\n\n";
    const string Done = "data: [DONE]\n\n";
    static async Task Reply(HttpListenerContext c, string body, int status = 200)
    {
        c.Response.StatusCode = status;
        c.Response.ContentType = body.StartsWith("data:", StringComparison.Ordinal) ? "text/event-stream" : "application/json";
        await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body)); c.Response.Close();
    }

    [Theory]
    [InlineData("http://example.org/v1")]
    [InlineData("http://localhost.example.org/v1")]
    [InlineData("https://me@host/v1")]
    [InlineData("https://host/v1?key=x")]
    [InlineData("https://host/v1#frag")]
    [InlineData("https://host/../v1")]
    [InlineData("https://host/%2e/v1")]
    [InlineData("https://host:65536")]
    [InlineData("https://host/v1/chat/completions/")]
    public void RejectsBadRoot(string address) => Assert.Throws<ArgumentException>(() => ApiProfile.Create(address, "m", "fake", false));

    [Fact] public void CredentialsStayAtTheirOrigin()
    {
        var p = ApiProfile.Create("https://example.org/v1/", " m ", "fake", false);
        Assert.Equal("m", p.Model);
        var edit = ApiProfile.Create("https://EXAMPLE.org:443/v2", "two", "", false, p);
        Assert.Equal(p.Id, edit.Id); Assert.True(edit.HasKey);
        foreach (var url in new[] { "https://other.org/v1", "https://example.org:444/v1" })
            Assert.Throws<ArgumentException>(() => ApiProfile.Create(url, "m", "", false, p));
        Assert.False(ApiProfile.Create("http://[::1]:11434/v1", "local", "", false, p).HasKey);
        Assert.Throws<ArgumentException>(() => Profile("sk-or-fake"));
        Assert.Throws<ArgumentException>(() => Profile("x\r\nheader"));
        Assert.Throws<ArgumentException>(() => ApiProfile.Create(p.Address, "m\nx", "fake", false));
    }

    [Fact] public async Task SwitchingDoesNotRetargetARequest()
    {
        using var router = new Mock();
        var b = new Brain("router-only", router.At); b.Choose(Profile(""));
        Assert.True(b.Connected); Assert.False(b.SideBySide); Assert.False(b.AllowsImages);
        await b.Warm();
        string? auth = "unexpected";
        server.Custom = (c, _) => { auth = c.Request.Headers["Authorization"]; return Reply(c, Piece("ok") + Done); };
        await Assert.ThrowsAsync<Brain.ModelException>(() => Read(b.Stream("a", "b", [1, 2])));
        var pending = b.Stream("a", "b"); b.Choose(null);
        Assert.Equal("ok", await Read(pending)); Assert.Null(auth);
        var request = Assert.Single(server.Asked);
        Assert.Equal("v1/chat/completions", request.Path);
        var body = JsonNode.Parse(request.Body)!;
        Assert.Equal("my/model", (string?)body["model"]); Assert.Null(body["max_tokens"]); Assert.Null(body["reasoning"]);
        Assert.True((bool)body["stream_options"]!["include_usage"]!);
        Assert.Empty(router.Asked);
        await Read(b.Stream("a", "b"));
        var standard = JsonNode.Parse(Assert.Single(router.Asked).Body)!;
        Assert.Equal(Brain.Slow, (string?)standard["model"]); Assert.Equal(700, (int)standard["max_tokens"]!);
        Assert.False((bool)standard["reasoning"]!["enabled"]!);
    }

    [Fact] public async Task TestUsesOnlyASyntheticScreenAndChecksTheChoice()
    {
        var headers = new ConcurrentQueue<string?>();
        server.Custom = (c, body) =>
        {
            headers.Enqueue(c.Request.Headers["Authorization"]);
            if (body == "") return Reply(c, """{"data":[{"id":"another"}]}""");
            var text = (string)JsonNode.Parse(body)!["messages"]![1]!["content"]!;
            var id = Regex.Match(text, @"(?m)^(c\d+) .*?(New Folder|新建文件夹)").Groups[1].Value;
            return Reply(c, Piece("<thi") + Piece("nk>bad c8</th") + Piece("ink>" + id + " 0.99 0 1") + Done);
        };
        var result = await Brain.Test(Profile(images: true), default);
        Assert.True(result.Good, result.Words);
        Assert.Equal(["v1/models", "v1/chat/completions"], server.Asked.Select(x => x.Path));
        Assert.All(headers, x => Assert.Equal("Bearer test-only", x));
        Assert.DoesNotContain("image_url", server.Asked.Last().Body);
        server.Custom = (c, body) => body == "" ? Reply(c, "{}", 405) : Reply(c, Piece("answer 1 0 1") + Done);
        Assert.False((await Brain.Test(Profile(), default)).Good);
    }

    [Fact] public async Task MissingModelSuggestsListedNames()
    {
        server.Custom = (c, body) => body == "" ? Reply(c, """{"data":[{"id":"my/model-v2"}]}""") : Reply(c, "{}", 404);
        var result = await Brain.Test(Profile(), default);
        Assert.False(result.Good); Assert.Contains("my/model-v2", result.Words);
    }

    [Theory]
    [InlineData(302)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task ListErrorsStopBeforeInference(int code)
    {
        using var other = new Mock();
        server.Custom = (c, _) => { c.Response.RedirectLocation = other.At + "trap"; return Reply(c, "test-only", code); };
        var r = await Brain.Test(Profile(), default);
        Assert.False(r.Good); Assert.DoesNotContain("test-only", r.Words); Assert.Single(server.Asked); Assert.Empty(other.Asked);
    }

    [Fact] public async Task NeverFollowChatRedirects()
    {
        using var other = new Mock();
        server.Custom = (c, _) => { c.Response.RedirectLocation = other.At + "trap"; return Reply(c, "", 307); };
        var b = new Brain(); b.Choose(Profile());
        await Assert.ThrowsAsync<Brain.ModelException>(() => Read(b.Stream("a", "b")));
        Assert.Single(server.Asked); Assert.Empty(other.Asked);
    }

    [Fact] public async Task StrictProviderRetriesOnceAndCountsFinalUsageOnly()
    {
        var b = new Brain(); b.Choose(Profile(images: true));
        const string usage = "data: {\"usage\":{\"total_tokens\":7},\"choices\":[]}\n\n";
        server.Custom = (c, body) => body.Contains("temperature") ? Reply(c, "", 422) : Reply(c, Piece("one") + usage + Piece("two") + usage + Done);
        Assert.Equal("onetwo", await Read(b.Stream("a", "b", [1])));
        Assert.Equal("onetwo", await Read(b.Stream("a", "b", [1])));
        Assert.Equal(14, b.Used.Tokens); Assert.Equal(3, server.Asked.Count);
        Assert.All(server.Asked.Skip(1), x => { Assert.DoesNotContain("stream_options", x.Body); Assert.Contains("image_url", x.Body); });
    }

    [Theory]
    [InlineData("")]
    [InlineData("data: invalid\n\n")]
    [InlineData("data: {\"error\":\"test-only\"}\n\n")]
    [InlineData("data: {\"choices\":[{\"finish_reason\":\"length\"}]}\n\n")]
    public async Task BrokenStreamCannotBecomeADecision(string tail)
    {
        server.Custom = (c, _) => Reply(c, Piece("c1 1 0 1") + tail);
        var b = new Brain(); b.Choose(Profile());
        Assert.Null(await b.Decide(new("test", new(), [new Act.Scroll(1)])));
        Assert.DoesNotContain("test-only", b.Problem);
    }

    [Fact] public async Task CancelledTestDoesNotSendAChat()
    {
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Custom = async (c, _) => { received.SetResult(); await release.Task; await Reply(c, "{}"); };
        using var cts = new CancellationTokenSource();
        var testing = Brain.Test(Profile(), cts.Token);
        try
        {
            await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => testing.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Single(server.Asked);
        }
        finally { release.TrySetResult(); }
    }

    [Fact] public void OnlyKnownActionsAndConservativeRisk()
    {
        var q = new DecisionRequest("test", new(), [new Act.Scroll(1)]);
        Assert.Null(Decision.FromLine("c9 1 0 1", q));
        Assert.Equal(1, Decision.FromLine("c1", q)!.Risky);
        Assert.Equal(1, Decision.FromLine("c1 1 -0.1 1", q)!.Risky);
        Assert.Equal(0.2, Decision.FromLine("c1 0.9 0.2 1", q)!.Risky);
    }
}
