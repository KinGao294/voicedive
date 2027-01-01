using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>Time, tokens and money: of one session, or of many together.</summary>
public readonly record struct Usage
{
    [JsonPropertyName("tokens")] public long Tokens { get; init; }
    [JsonPropertyName("cost")] public double Cost { get; init; }
    [JsonPropertyName("seconds")] public double Seconds { get; init; }
    [JsonPropertyName("sessions")] public int Sessions { get; init; }

    /// <summary>Reads the "usage" part of a model's answer. The two kinds of model name their tokens differently.</summary>
    public static Usage Of(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object) return default;
        long? N(string k) => u.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (long)v.GetDouble() : null;
        return new() { Tokens = N("total_tokens") ?? (N("prompt_tokens") ?? N("input_tokens") ?? 0) + (N("completion_tokens") ?? N("output_tokens") ?? 0), Cost = u.TryGetProperty("cost", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0 };
    }
    public static Usage operator +(Usage a, Usage b) => new() { Tokens = a.Tokens + b.Tokens, Cost = a.Cost + b.Cost, Seconds = a.Seconds + b.Seconds, Sessions = a.Sessions + b.Sessions };

    static string F(string f, double x) => x.ToString(f, CultureInfo.InvariantCulture);
    [JsonIgnore] public string Money => "$" + F(Cost < 1 ? "0.0000" : "0.00", Cost);
    [JsonIgnore] public string Amount => Zh ? Tokens < 10_000 ? $"{Tokens}" : F("0.0", Tokens / 1e4) + " 万" : Tokens < 1000 ? $"{Tokens}" : Tokens < 1_000_000 ? F("0.0", Tokens / 1e3) + "K" : F("0.0", Tokens / 1e6) + "M";
    /// <summary>03:12, or 1:03:12 from an hour on.</summary>
    [JsonIgnore] public string Time { get { var s = (int)Seconds; return s < 3600 ? $"{s / 60:00}:{s % 60:00}" : $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}"; } }
    string Span { get { int s = (int)Seconds, m = s / 60; return s < 60 ? L($"{s} 秒", $"{s} s") : m < 60 ? L($"{m} 分钟", $"{m} min") : L($"{m / 60} 小时 {m % 60} 分", $"{m / 60} h {m % 60} min"); } }
    string Spent => L($"{Amount} token · {Money}", $"{Amount} tokens · {Money}");
    /// <summary>One session, with a running clock.</summary>
    [JsonIgnore] public string Text => Tokens > 0 ? $"{Time} · {Spent}" : Time;
    /// <summary>Many sessions.</summary>
    [JsonIgnore] public string Summary => Sessions == 0 ? L("还没用过", "Not used") : L($"{Sessions} 次 · ", Sessions == 1 ? "1 session · " : $"{Sessions} sessions · ") + $"{Span} · {Spent}";
}

/// <summary>What was used on each day. Figures only; nothing about what was said or done.</summary>
public sealed class Ledger
{
    readonly SortedDictionary<string, Usage> days = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, Usage> Days => days;
    public Ledger() { }
    static string Day(DateTimeOffset d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public void Add(Usage u, DateTimeOffset? on = null) { if (u != default) { var k = Day(on ?? DateTimeOffset.Now); days[k] = days.GetValueOrDefault(k) + u; } }
    /// <summary>The last so many days, today among them; without a number, everything.</summary>
    public Usage Total(int? n = null, DateTimeOffset? until = null)
    {
        var first = n is { } k ? Day((until ?? DateTimeOffset.Now).AddDays(1 - k)) : "";
        Usage t = default; foreach (var (d, u) in days) if (string.CompareOrdinal(d, first) >= 0) t += u; return t;
    }

    /// <summary>Reads the file. One that cannot be read is put aside rather than written over.</summary>
    public Ledger(string file)
    {
        if (!File.Exists(file)) return;
        try { foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, Usage>>(File.ReadAllText(file)) ?? []) days[k] = v; }
        catch (JsonException) { days.Clear(); File.Move(file, Path.ChangeExtension(file, $"damaged-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.json"), true); }
    }
    public void Write(string file) => Files.Replace(file, JsonSerializer.Serialize(days, new JsonSerializerOptions { WriteIndented = true }));
}

public static class Files
{
    /// <summary>Writes the whole file or nothing, so that a crash never leaves half of it.</summary>
    public static void Replace(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var next = file + ".new"; File.WriteAllText(next, text); File.Move(next, file, true);
    }
}
