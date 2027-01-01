using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>One immutable destination and its key. The editor never has to read a saved key.</summary>
public sealed class ApiProfile
{
    public Guid Id { get; }
    public string Address { get; }
    public string Model { get; }
    public bool Images { get; }
    [JsonInclude] internal string? Secret { get; }
    [JsonIgnore] public bool HasKey => Secret != null;
    [JsonIgnore] public Uri Root { get; }
    [JsonIgnore] public bool Local => IsLocal(Root);
    static bool IsLocal(Uri u) => u.Host is "127.0.0.1" or "localhost" or "[::1]";

    static Uri? Parse(string address)
    {
        var s = address.Trim(); if (s.EndsWith('/')) s = s[..^1];
        if (!Regex.IsMatch(s, @"\Ahttps?://(?:[A-Za-z0-9.-]+|\[::1\])(?::[0-9]{1,5})?(?:/[A-Za-z0-9._~-]+)*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            || s.Split('/').Any(x => x is "." or "..") || s.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Port < 1 || u.Host.Contains("..") || u.Host.StartsWith('.')
            || (u.Scheme != "https" && !IsLocal(u))) return null;
        return u;
    }

    public bool SameServer(string address) => Parse(address) is { } u && u.Scheme == Root.Scheme && u.Authority == Root.Authority;

    public static ApiProfile Create(string address, string model, string key, bool images, ApiProfile? old = null)
    {
        if (old != null && string.IsNullOrWhiteSpace(key) && old.SameServer(address)) key = old.Secret ?? "";
        return new(old?.Id ?? Guid.NewGuid(), address, model, key, images);
    }

    // Deserialisation goes through the same checks as edits.
    [JsonConstructor]
    internal ApiProfile(Guid id, string address, string model, string? secret, bool images)
    {
        Id = id != Guid.Empty ? id : throw new ArgumentException();
        Root = Parse(address ?? "") ?? throw new ArgumentException(L("请填 HTTPS 地址，包含版本，不带 /chat/completions。只有本机可以用 HTTP。", "Enter an HTTPS base URL with its version, without /chat/completions. HTTP is for this PC only."));
        Address = Root.AbsoluteUri.TrimEnd('/');
        Model = model?.Trim() ?? "";
        if (Model.Length == 0 || Model.Any(char.IsControl)) throw new ArgumentException(L("请填写模型名", "Enter a model ID"));
        Secret = string.IsNullOrWhiteSpace(secret) ? null : secret.Trim();
        if (Secret?.StartsWith("sk-or-", StringComparison.OrdinalIgnoreCase) == true && Root.Host != "openrouter.ai")
            throw new ArgumentException(L("不要把 OpenRouter 密钥发给其他服务", "Do not send an OpenRouter key to another service"));
        if ((!Local && Secret == null) || Secret?.Any(c => c < 33 || c > 126) == true)
            throw new ArgumentException(L("请填写这家服务的有效密钥", "Enter a valid key for this provider"));
        Images = images;
    }
}
