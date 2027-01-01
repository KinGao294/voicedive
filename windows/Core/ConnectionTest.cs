using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using static VoiceDive.Lang;

namespace VoiceDive;

public sealed partial class Brain
{
    // A chat provider has no /decisions endpoint. Ask the same question as text.
    async Task<Decision?> Line(ApiProfile p, DecisionRequest q, CancellationToken ct)
    {
        problem = "";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        var talk = Chat(p, DecisionRequest.LineRules, q.LineQuestion, null, 0, limit.Token);
        try
        {
            var answer = new StringBuilder();
            await foreach (var piece in talk.Pieces(limit.Token).ConfigureAwait(false))
            {
                answer.Append(piece);
                if (answer.Length > 4096) throw InvalidStream();
            }
            var d = Decision.FromLine(answer.ToString(), q);
            if (d == null) problem = L("模型没按格式回答", "Unexpected answer format");
            return d;
        }
        catch (ModelException e) { problem = e.Message; }
        catch (OperationCanceledException) { if (!ct.IsCancellationRequested) problem = L("模型超时没回话", "The model took too long"); }
        finally { talk.Cancel(); }
        return null;
    }

    /// <summary>Try an unsaved profile with a made-up screen. Never consult the live agent or execute the answer.</summary>
    public static async Task<(bool Good, string Words)> Test(ApiProfile p, CancellationToken ct)
    {
        var b = new Brain(); b.Choose(p);
        try
        {
            var names = await b.Models(p, ct).ConfigureAwait(false);
            ScreenItem Button(string name, int x) => new("按钮", name, new(x, 40, 80, 30));
            var want = Button(L("新建文件夹", "New Folder"), 40);
            var screen = new ScreenState { App = L("文件资源管理器", "File Explorer"), Items = [want, Button(L("排序", "Sort"), 140), Button(L("分享", "Share"), 240)] };
            var start = Clock.Now;
            var d = await b.Decide(new(L("点一下新建文件夹", "Click New Folder"), screen, Candidates.Build(want.Name, screen)), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (d?.Act is Act.Click button && button.Item.Name == want.Name)
                return (true, L($"测试通过，响应时间 {Clock.Now - start:0.0} 秒", $"It works. Answered in {Clock.Now - start:0.0} s"));
            if (d != null) return (false, L("连上了，但模型选错了按钮", "Connected, but the model picked the wrong button"));
            if (names.Count > 0 && !names.Contains(p.Model))
            {
                var wantName = Candidates.Bigrams(p.Model);
                double Near(string name) { var parts = Candidates.Bigrams(name); return (double)parts.Intersect(wantName).Count() / Math.Max(1, parts.Union(wantName).Count()); }
                var hints = string.Join(", ", names.OrderByDescending(Near).Take(3));
                return (false, L($"模型未列出，请核对模型名。相似模型有 {hints}", $"Model not listed. Check its ID. Similar models include {hints}"));
            }
            return (false, b.Problem);
        }
        catch (ModelException e) { return (false, e.Message); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return (false, L("请求超时", "Request timed out")); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            return (false, p.Local ? L("请检查本机的模型服务是否已启动", "Is the local model service running?") : L("请检查地址和网络", "Check the address and network"));
        }
        finally { b.system.Dispose(); b.direct.Dispose(); }
    }

    // Listing is optional. A successful inference wins even if the list omitted this model.
    async Task<List<string>> Models(ApiProfile p, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(10000);
        using var q = Request("models", null, p.Secret, p.Address + "/");
        q.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        q.Headers.Accept.Add(new("application/json"));
        using var r = await RouteFor(p).SendAsync(q, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        var code = (int)r.StatusCode;
        if (code is >= 300 and < 400 or 401 or 403 or 429 or >= 500) throw new ModelException(Say(code));
        const int max = 2 * 1024 * 1024;
        if (code != 200 || r.Content.Headers.ContentLength > max) return [];
        using var input = await r.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        var bytes = new byte[max + 1];
        var n = await input.ReadAtLeastAsync(bytes, bytes.Length, false, timeout.Token).ConfigureAwait(false);
        if (n > max) return [];
        try
        {
            using var j = JsonDocument.Parse(bytes.AsMemory(0, n));
            if (!j.RootElement.TryGetProperty("data", out var list)) return [];
            List<string> names = [];
            foreach (var entry in list.EnumerateArray())
                if (entry.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 and <= 160 } name && !name.Any(char.IsControl) && (p.Secret == null || !name.Contains(p.Secret))) names.Add(name);
            return names;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return []; }
    }
}
