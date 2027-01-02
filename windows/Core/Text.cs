using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace VoiceDive;

public enum Tongue { Zh, En }

/// <summary>The language the app shows, speaks and listens for.</summary>
public static class Lang
{
    static readonly AsyncLocal<Tongue?> forced = new();   // for tests, which run side by side
    static Tongue chosen = Tongue.Zh;
    public static Tongue Current { get => forced.Value ?? chosen; set => chosen = value; }
    public static bool Zh => Current == Tongue.Zh;
    public static void With(Tongue t, Action f) { var was = forced.Value; forced.Value = t; try { f(); } finally { forced.Value = was; } }

    /// <summary>Chinese for a PC set to Chinese, English for every other.</summary>
    public static Tongue Of(string? culture) => culture?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true ? Tongue.Zh : Tongue.En;
    public static string Name(Tongue t) => t == Tongue.Zh ? "中文" : "English";
    /// <summary>The text for the current language.</summary>
    public static string L(string zh, string en) => Current == Tongue.Zh ? zh : en;
}

public static class Clock
{
    static readonly Stopwatch w = Stopwatch.StartNew();
    /// <summary>Seconds since the app was started; never jumps.</summary>
    public static double Now => w.Elapsed.TotalSeconds;
}

public static class TextTools
{
    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static TextTools() => Regex.CacheSize = 256;

    /// <summary>Whether there is any Chinese, Japanese or Korean writing in it.</summary>
    public static bool IsEastAsian(this string s) { foreach (var c in s) if (c > 0x2E80) return true; return false; }
    /// <summary>Whether one of these words or phrases stands in it as a whole word, so that "pay" is not found in "display".</summary>
    public static bool Says(this string s, params string[] words) => Regex.IsMatch(s, @"\b(?:" + string.Join("|", words.Select(Regex.Escape)) + @")\b", Loose);
    public static bool HasAny(this string s, params string[] parts) { foreach (var p in parts) if (s.Contains(p, StringComparison.Ordinal)) return true; return false; }
    public static bool StartsWithAny(this string s, params string[] parts) { foreach (var p in parts) if (s.StartsWith(p, StringComparison.Ordinal)) return true; return false; }
    public static bool EndsWithAny(this string s, params string[] parts) { foreach (var p in parts) if (s.EndsWith(p, StringComparison.Ordinal)) return true; return false; }
    public static bool Like(this string s, string pattern) => Regex.IsMatch(s, pattern, Loose);
    public static string Head(this string s, int n) => s.Length <= n ? s : s[..n];
    public static string Tail(this string s, int n) => s.Length <= n ? s : s[^n..];
    public static bool IsAscii(this char c) => c < 128;
    public static string Low(this string s) => s.ToLowerInvariant();
}

/// <summary>Makes what the recogniser writes read like writing.</summary>
public static class Punctuation
{
    /// <summary>The recogniser may close a piece of speech with a full stop at every pause, and with two or three when the sentence goes on.</summary>
    public static string Tidy(string s)
    {
        if (s.Length > 0 && s[0] is >= 'a' and <= 'z') s = char.ToUpperInvariant(s[0]) + s[1..];   // every piece after a pause starts small
        if (!s.Contains("..") && !s.Contains("?.") && !s.Contains(",.")) return s;
        s = Regex.Replace(s, @"[.?!,]*\.{2,}\s*(?=[a-z])", " ");
        s = Regex.Replace(s, @"[.,]*\.{2,}", ".");
        return Regex.Replace(s, @"([?!])\.+", "$1");
    }

    const string Digits = "零一二三四五六七八九";
    /// <summary>What this recogniser does that a person would not: "Chat G P T", a space behind "，", "二零二七年", and "大开" for a 打开 or "弯掉" for a 关掉 at the very start.</summary>
    public static string Spoken(string s)
    {
        s = Regex.Replace(s, @"(?<=[，。！？；：、])\s+|\s+(?=[，。！？；：、])", "");
        s = Regex.Replace(s, @"(?<![A-Za-z])[A-Z](?: [A-Z])+(?![A-Za-z])", m => m.Value.Replace(" ", ""));   // letters said one by one
        s = Regex.Replace(s, @"(?i)\bchat ?gpt\b", "ChatGPT");
        s = Regex.Replace(s, "[" + Digits + "]{4}(?=年)", m => string.Concat(m.Value.Select(c => (char)('0' + Digits.IndexOf(c)))));
        s = Regex.Replace(s, @"^((?:请|帮我|现在|然后|你|再)*)大开(?!眼界|杀戒|门)", "$1打开");
        s = Regex.Replace(s, @"^((?:请|帮我|给我|现在|然后|你|再|把.{1,12}?)*)[弯完玩官管]掉(?=$|[。！，]|(?:一下|这|那|当前|现在|最?前面|打开|我|的|个|篇|张|份|公众号|微信)*(?:标签|网页|页面|窗口?|文章|文档|文件|图片))", "$1关掉");
        return s;
    }
    /// <summary>Puts a piece behind another; English words need a space between them.</summary>
    public static string Join(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return a + b;
        return a[^1].IsAscii() && b[0].IsAscii() && !char.IsWhiteSpace(a[^1]) && !char.IsWhiteSpace(b[0]) ? a + " " + b : a + b;
    }
}
