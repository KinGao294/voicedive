using System.Text;
using System.Text.RegularExpressions;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>A message for another AI agent: "让 Claude 把测试跑一下", "跟它说继续". It is passed on word for word, without asking a model.</summary>
public static class Relay
{
    /// <param name="Agent">The agent's usual name; null means the one in front.</param>
    public sealed record Message(string? Agent, string Text);

    /// <summary>Agents by their usual name, with other spellings and what a Chinese recogniser makes of them. Longer names come first.</summary>
    public static readonly (string Name, string[] Heard)[] Agents =
    [
        ("Claude Code", ["claudecode", "cloudcode", "clockcode", "cloco", "克劳德code", "克劳德扣的"]), ("Grok Bot", ["grokbot"]), ("Grok Build", ["grokbuild"]), ("GitHub Copilot", ["githubcopilot", "copilot"]), ("Gemini CLI", ["geminicli"]),
        ("Claude", ["claude", "claud", "cloud", "clock", "clod", "clo", "克劳德", "克洛德", "克劳的", "克劳", "可劳德"]), ("Codex", ["codex", "codecs", "codes", "todex", "科德克斯", "扣德克斯", "寇德克斯"]), ("ChatGPT", ["chatgpt", "chadgpt", "gpt"]), ("Cursor", ["cursor", "克瑟", "科瑟"]),
        ("Gemini", ["gemini", "杰米尼", "杰米奈"]), ("Grok", ["grok", "grow", "格罗克", "古罗克"]), ("Kimi", ["kimi"]), ("豆包", ["豆包", "豆糕"]), ("DeepSeek", ["deepseek", "deep", "深度求索"]), ("通义千问", ["通义千问", "千问", "通义", "qwen"]), ("腾讯元宝", ["腾讯元宝", "元宝"]),
        ("Perplexity", ["perplexity"]), ("Windsurf", ["windsurf"]), ("Trae", ["trae"]), ("Antigravity", ["antigravity"]), ("Kiro", ["kiro"]), ("OpenCode", ["opencode"]), ("Manus", ["manus"]), ("Orca", ["orca"]), ("Warp", ["warp"]), ("Zed", ["zed"]),
    ];
    /// <summary>Apps that go by another name on the PC than in conversation, by their program's file name.</summary>
    public static readonly Dictionary<string, string[]> Programs = new() { ["Claude"] = ["claude"], ["ChatGPT"] = ["chatgpt", "codex"], ["Codex"] = ["codex", "chatgpt"], ["Cursor"] = ["cursor"], ["豆包"] = ["doubao"], ["通义千问"] = ["qwen", "tongyi"], ["腾讯元宝"] = ["yuanbao"], ["Kimi"] = ["kimi"] };
    /// <summary>Other spellings that an English recogniser uses. The Chinese list is no good here: "clock" and "deep" are everyday words.</summary>
    static readonly Dictionary<string, string[]> english = new()
    {
        ["Claude Code"] = ["cloudcode", "clodcode", "clawedcode"], ["Claude"] = ["claud", "clod", "cloud", "clawed", "clode"], ["Codex"] = ["codecs", "kodex", "goldex", "godex", "godecs", "goldexs"], ["ChatGPT"] = ["chadgpt", "gpt"], ["Grok"] = ["grock", "groc"],
        ["Grok Bot"] = ["grockbot", "grokbob", "grockbob", "grockbach", "grokbach", "grockback", "grokbought", "grockbought", "growbot", "grogbot", "grockbut", "grokbut", "grokbat", "grockbat", "grockbop", "grokbop"],
        ["Grok Build"] = ["grockbuild", "grokbuilt", "grockbuilt", "grokbill", "growbuild", "gropbild"], ["Gemini"] = ["jemini", "geminy", "jemmyandi", "gemmini"], ["GitHub Copilot"] = ["copilot"],
        ["豆包"] = ["doubao"], ["通义千问"] = ["qwen", "tongyi"], ["腾讯元宝"] = ["yuanbao"], ["Kimi"] = ["kimmy"],
    };
    static bool Spells(string name, string t) => english.TryGetValue(name, out var l) && l.Contains(t);
    /// <summary>The agent's name for the reader.</summary>
    public static string Shown(string name) => L(name, name switch { "豆包" => "Doubao", "通义千问" => "Qwen", "腾讯元宝" => "Yuanbao", _ => name });
    public static readonly HashSet<string> Browsers = ["chrome", "msedge", "firefox", "brave", "arc", "dia", "vivaldi", "opera", "chatgpt atlas", "atlas", "360se", "360chrome", "360chromex", "qqbrowser", "sogouexplorer", "chromium", "zen", "ego lite", "ego"];

    /// <summary>Letters and digits only, for comparing what was typed with what a text box shows.</summary>
    public static string Plain(string s) => new string([.. s.Where(char.IsLetterOrDigit)]).Low();
    internal static string Squeeze(string s) => new([.. s.Low().Where(c => !char.IsWhiteSpace(c) && c != '-')]);
    /// <summary>The agent an app or window name belongs to.</summary>
    public static string? AgentNamed(string s)
    {
        var t = Squeeze(s); if (t.Length == 0) return null;
        foreach (var a in Agents) if (Squeeze(a.Name) is var n && (n == t || t.StartsWith(n, StringComparison.Ordinal)) || a.Heard.Contains(t)) return a.Name;
        return null;
    }
    /// <summary>Whether the app in front is one that "它" can mean: an agent, a terminal, or a browser showing one. Chats with people are not.</summary>
    public static bool IsAgent(string app, string title, string id)
    {
        if (Gate.Terminals.Contains(id) || AgentNamed(app) != null) return true;
        if (!Browsers.Contains(id)) return false;
        var t = title.Low(); return Agents.Any(a => a.Name.Length > 3 && t.Contains(a.Name.Low(), StringComparison.Ordinal));
    }
    public static bool IsTerminal(string id) => Gate.Terminals.Contains(id);

    const string saying = "(?:说一声|说一下|说一句|说|讲|发一句|发消息说|发消息)", mark = @"[，,：:、\s]*";
    const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // MARK: names that are easily mixed up

    /// <summary>"Grok Bot" and "Grok Build" start alike, and the recogniser writes both in many ways: grockbop, gropbild, 格罗克波特. The l before the end tells them apart.</summary>
    static string? Grok(string s)
    {
        var t = Squeeze(s);
        bool Fits(string p) => Regex.IsMatch(t, $"^(?:{p})$");
        const string zh = "(?:格|古|哥|葛)(?:罗|洛|落|萝)(?:克|可|科)?"; var latin = t == s.Low() ? "gr[ou]+[ckgptwx]{0,3}" : "gr[ou]+w?[ckgx]{1,3}";   // in one word any stop will do; "group bought" is two
        if (Fits($"(?:{latin}|{zh})(?:b(?:ui|ue|i|u)l+[dt]?s?|(?:比|必|碧|毕)(?:尔|而|欧)?(?:德|的|得))")) return "Grok Build";
        if (Fits($"(?:{latin}|{zh})(?:b[aeou]+(?:gh)?[tpbkdc]{{0,2}}h?|(?:波|伯|博|勃|巴|鲍)(?:特|的|得))")) return "Grok Bot";
        return null;
    }
    static readonly Regex stretch = new(@"[A-Za-z]+(?:[ -][A-Za-z]+){0,2}|[格古哥葛][罗洛落萝][克可科]?\s*(?:[A-Za-z]+|[波伯博勃巴鲍比必碧毕][尔而欧]?[特的得德])", RegexOptions.Compiled);
    /// <summary>Writes these names properly inside a Chinese sentence. English ones are left alone: "ask Grok but not now".</summary>
    public static string Tidy(string s)
    {
        if (!s.IsEastAsian()) return s;
        return stretch.Replace(s, m =>
        {
            // Up to three words may stand together: try the longest stretch from each word on.
            var words = Regex.Matches(m.Value, "[^ -]+");
            for (int i = 0; i < words.Count; i++) for (int j = words.Count - 1; j >= i; j--)
            {
                int a = words[i].Index, b = words[j].Index + words[j].Length;
                if (Grok(m.Value[a..b]) is { } n) return m.Value[..a] + n + m.Value[b..];
            }
            return m.Value;
        });
    }
    /// <summary>The agent meant by a misheard name that stands alone, as in "open grock bob".</summary>
    public static string? Known(string name)
    {
        var t = Squeeze(name); if (Grok(name) is { } g) return g;
        foreach (var a in Agents) if (Squeeze(a.Name) == t || Spells(a.Name, t) || Zh && a.Heard.Contains(t)) return a.Name;
        return null;
    }
    /// <summary>When a model picked an app whose name begins like the one the user said, the user's word counts.</summary>
    public static string Meant(string chosen, string goal, IEnumerable<string> apps)
    {
        static string First(string s) => s.Low().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var f = First(chosen); if (f.Length <= 2) return chosen;
        // "不是 Grok Build，是 Grok Bot": a name behind a "not" was not asked for.
        var g = goal.Low();
        bool Said(string n)
        {
            var name = string.Join(@"[\s-]*", n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Regex.Escape(w.Low())));
            var left = Regex.Replace(g, @"(?:不是|不要|不用|不等于|别|没让你|not|don['’]t)\s*(?:打开|开|切到|用|open|use)?\s*(?:the\s+)?" + name + "(?![a-z])", "");
            return Regex.IsMatch(left, "(?<![a-z])" + name + "(?![a-z])");
        }
        if (Said(chosen)) return chosen;
        return apps.Distinct().Where(a => a != chosen && First(a) == f && Said(a)).MaxBy(a => a.Length) ?? chosen;
    }

    /// <summary>A list of names as a pattern that allows spaces between their parts.</summary>
    static string Pattern(IEnumerable<string> names) => string.Join("|", names.OrderByDescending(n => n.Length).Select(n =>
        string.Join(@"[\s-]*", n.Select(c => Regex.Escape(c.ToString()))) + (n[^1].IsAscii() ? "(?![A-Za-z])" : "")));   // "claud" is not a name inside "claude"
    static readonly string names = Pattern(Agents.SelectMany(a => a.Heard.Prepend(Squeeze(a.Name))));
    // "跟 X 说 …" needs the verb; "让 X …" and "问 X …" do not.
    static readonly Regex[] forms =
    [
        .. new[] { $"(?:跟|和|对|给|向)NAME{mark}{saying}{mark}(.+)$", $"(?:让|叫|请|告诉|通知|转告|问一下|问问|问下|问)NAME{mark}(?:{saying}[，,：:、]+)?{mark}(.+)$" }
            .Select(p => new Regex("^(?:请|麻烦|帮我|替我|给我|你|去|再|那|然后)*" + p.Replace("NAME", $@"\s*({names}|他|她|它)"), NoCase)),
    ];
    /// <summary>"Tell X to …", "ask X …", "let X know …", and "say … to X" with the message first.
    /// "Codex to …" is there because the first word of a sentence is easily lost.</summary>
    static readonly (Regex Re, int Name, int Text)[] englishForms = EnglishForms();
    static (Regex, int, int)[] EnglishForms()
    {
        var known = Pattern(Agents.SelectMany(a => (a.Name.IsEastAsian() ? [] : new[] { Squeeze(a.Name) }).Concat(english.GetValueOrDefault(a.Name) ?? [])));
        const string polite = @"^(?:(?:please|now|then|and|can you|could you|would you|go)[\s,]+)*";
        return
        [
            .. new[] { (polite + @"(?:tell|ask|message)[\s,]+(NAME)(?:[\s,:.]+(?:to|that)\s+|[\s,:.]+)(.+)$", 1, 2), (@"^(NAME)\s+to\s+(.+)$", 1, 2), (polite + @"let\s+(NAME)\s+know[\s,:]+(?:that\s+)?(.+)$", 1, 2), (polite + @"say[\s,:]+(.+?)\s+to\s+(NAME)[.!?]?$", 2, 1) }
                .Select(f => (new Regex(f.Item1.Replace("NAME", f.Item1.StartsWith("^(NAME)", StringComparison.Ordinal) ? known : known + "|it"), NoCase), f.Item2, f.Item3)),
        ];
    }
    static Message? EnglishMatch(string s, bool front)
    {
        foreach (var f in englishForms)
        {
            var m = f.Re.Match(s); if (!m.Success) continue;
            string name = Squeeze(m.Groups[f.Name].Value), text = m.Groups[f.Text].Value.Trim(',', ':', ' ');
            if (Reflex.Normalize(text).Length == 0) return null;
            if (name == "it") return front ? new(null, text) : null;
            foreach (var a in Agents) if (Squeeze(a.Name) == name || Spells(a.Name, name)) return new(a.Name, text);
            return null;
        }
        return null;
    }

    /// <summary>Agents whose names may be guessed from the sound. Terminals are left out: a wrong guess there would run a command.</summary>
    static readonly string[] guessable = ["Claude", "Codex", "ChatGPT", "Cursor", "Gemini", "Grok", "Kimi", "DeepSeek", "Perplexity", "Windsurf"];
    /// <summary>People whose names sound just like an agent's.</summary>
    static readonly HashSet<string> people = ["claudia", "claudio", "clyde", "claudie", "cloe", "chloe"];
    /// <summary>The consonants of a word as they sound, so that "Jaminie" and "Gemini" are the same: jmn.</summary>
    internal static string Sound(string s)
    {
        var t = new string([.. s.Low().Where(char.IsAsciiLetter)]);
        foreach (var (a, b) in new[] { ("ph", "f"), ("ck", "k"), ("ch", "C"), ("ge", "je"), ("gi", "ji"), ("ce", "se"), ("ci", "si"), ("c", "k"), ("C", "c"), ("q", "k"), ("x", "ks"), ("z", "s"), ("sh", "s") }) t = t.Replace(a, b, StringComparison.Ordinal);
        var o = new StringBuilder();
        for (int i = 0; i < t.Length; i++) if ((i == 0 || !"aeiouywh".Contains(t[i])) && (o.Length == 0 || o[^1] != t[i])) o.Append(t[i]);
        if (o.Length > 0 && o[^1] == 'd') o[^1] = 't';   // "Cloth" and "Claude" end alike
        return o.ToString();
    }
    /// <summary>The one agent a misheard name sounds like. It has to match exactly: "Grace" and "Jimmy" are people, not Grok and Gemini.</summary>
    static string? Guess(string heard, Func<string, bool> among)
    {
        var h = Sound(heard); var low = heard.Low();
        if (people.Contains(low) || !(h.Length > 2 || h.Length == 2 && "aeiy".Contains(low[^1]))) return null;   // "Kimmy" is Kimi, "Kim" is not
        var same = guessable.Where(g => Sound(g) == h && among(g)).ToList();
        return same.Count == 1 ? same[0] : null;
    }
    static readonly Regex[] foreign =
    [
        new($@"^(?:请|麻烦|帮我|替我|你|再)*(?:跟|和|对|给|向)\s*([A-Za-z][A-Za-z .'-]{{1,15}}?){mark}{saying}{mark}(.+)$"),
        new($@"^(?:请|麻烦|帮我|替我|你|再)*(?:让|叫|告诉|通知|转告|问一下|问问|问下|问)\s*([A-Za-z][A-Za-z.'-]{{1,15}})(?![A-Za-z]){mark}(?:{saying}[，,：:、]+)?{mark}(.+)$"),
    ];
    static readonly char[] around = ['，', ',', '：', ':', '、', ' '];

    /// <param name="front">Whether "它" has somebody to refer to.</param>
    /// <param name="reachable">Which agents are on this PC: only those are guessed when a foreign name was misheard, and never when `taken` knows the name.</param>
    public static Message? Match(string heard, bool front, Func<string, bool>? reachable = null, Func<string, bool>? taken = null)
    {
        var s = heard.Trim();
        foreach (var f in forms)
        {
            var m = f.Match(s); if (!m.Success) continue;
            string name = Squeeze(m.Groups[1].Value), text = m.Groups[2].Value.Trim(around);
            if (Reflex.Normalize(text).Length == 0) return null;
            if (name is "他" or "她" or "它") return front ? new(null, text) : null;
            foreach (var a in Agents) if (Squeeze(a.Name) == name || a.Heard.Contains(name)) return new(a.Name, text);
            return null;
        }
        if (!s.IsEastAsian() || s.Like(@"^\s*(?:please|tell|ask|let|say|message|can|could)\b")) return EnglishMatch(s, front);
        foreach (var f in foreign)
        {
            var m = f.Match(s); if (!m.Success) continue;
            string who = m.Groups[1].Value, text = m.Groups[2].Value.Trim(around);
            if (Reflex.Normalize(text).Length > 0 && !(taken?.Invoke(who) ?? false) && Guess(who, reachable ?? (_ => false)) is { } a) return new(a, text);
        }
        return null;
    }
}
