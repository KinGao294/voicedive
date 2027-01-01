using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>
/// The memory document: a plain Markdown file the user can read and edit.
/// A bullet "听到的 = 正确写法" is a word; every other bullet is something to keep in mind. Other lines are left alone.
/// </summary>
public sealed class Notebook : IEquatable<Notebook>
{
    public sealed record Word(string Heard, string Means);
    public string Text { get; private set; }
    public List<Word> Words { get; private set; } = [];
    public List<string> Facts { get; private set; } = [];
    /// <summary>What is said the moment a request is heard: the bullet "应声：…".</summary>
    public string? Ack { get; private set; }
    /// <summary>Seconds of quiet that end a sentence: the bullet "停顿：1.0 秒".</summary>
    public double? Pause { get; private set; }
    List<string[]> sounds = [];

    public static string Blank => L("""
        # VoiceDive 的记忆

        这份文档可以直接改，保存后下一句话就生效。说“记住……”会往这里加一条，说“忘掉……”会删掉一条。
        每次请教模型时，这里的内容会一起发过去，所以不要写密码。

        ## 常用词（听到的 = 正确写法）

        ## 记住的事

        """, """
        # VoiceDive’s memory

        You can edit this document; changes take effect with your next sentence. Say “Remember …” to add a line and “Forget …” to remove one.
        Everything here is sent along whenever a model is asked, so do not write passwords in it.

        ## Words (heard = correct)

        ## Things to remember

        """).ReplaceLineEndings("\n");

    /// <summary>The sections entries go into, by either name: a document may have been started in the other language.</summary>
    static readonly string[] wordsSection = ["常用词", "Words"], factsSection = ["记住的事", "Things to remember"], mannerSection = ["说话方式", "Manner"];
    /// <summary>Chinese says in twelve characters what takes English thirty.</summary>
    static bool Short(string s) => s.Length > 0 && s.Length <= (s.IsEastAsian() ? 12 : 30);

    public Notebook(string? text = null) { Text = (text ?? Blank).ReplaceLineEndings("\n"); Parse(); }
    public bool Equals(Notebook? o) => o != null && Text == o.Text;
    public override bool Equals(object? o) => Equals(o as Notebook);
    public override int GetHashCode() => Text.GetHashCode();

    static string? Bullet(string line)
    {
        var l = line.Trim();
        // Some editors turn a typed hyphen into a dash.
        if (!l.StartsWithAny("- ", "* ", "—", "–", "•")) return null;
        var b = l.TrimStart('-', '*', '—', '–', '•').Trim(); return b.Length == 0 ? null : b;
    }
    static Word? WordOf(string b)
    {
        var p = b.Replace('＝', '=').Split('=').Select(x => x.Trim()).ToArray();
        return p.Length == 2 && Short(p[0]) && p[1].Length is >= 1 and <= 40 ? new(p[0], p[1]) : null;
    }
    static string? AckLine(string b) => AfterAck(b) is { } a && Short(a) && !Vague(a) ? a : null;
    static string? AfterAck(string b) { foreach (var p in new[] { "应声：", "应声:", "Acknowledge with:" }) if (b.StartsWith(p, StringComparison.Ordinal)) return b[p.Length..].Trim(); return null; }
    static readonly HashSet<string> vague = ["话", "说话", "句话", "一句话", "一句", "一声", "一下", "一遍", "出来", "什么", "语音", "声音", "出声", "回复", "回话", "我", "给我听", "something", "out loud", "a word"];
    /// <summary>"语音回复要说话" asks for a voice; it does not name "话" as the thing to say.</summary>
    static bool Vague(string a) => vague.Contains(Reflex.TrimMarks(a.Low()));
    /// <summary>"收到指令后，立即语音回复「奴才遵旨」", also when the user wrote it into the document by hand.</summary>
    static string? AckRule(string s) => Groups(s, "^(?:以后|每次|你|请|记住|，|,|\\s)*(?:收到|听到|接到|听见)[^「“\"『]{0,16}?(?:回复|回答|回应|应声|回话|说|答|应)(?:我|一声|一句|道)?[：:，,\\s]*[「“\"『]([^」”\"』]{1,12})[」”\"』](?:就行|即可)?[。.！!]?$") is [_, { } a, ..] && Short(a) && !Vague(a) ? a : null;
    static double? PauseLine(string b)
    {
        foreach (var p in new[] { "停顿：", "停顿:", "Pause:" }) if (b.StartsWith(p, StringComparison.Ordinal))
            return double.TryParse(new string([.. b[p.Length..].Where(c => char.IsAsciiDigit(c) || c == '.')]), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Clamp(d, 0.4, 3) : null;
        return null;
    }
    void Parse()
    {
        Words = []; Facts = []; Ack = null; Pause = null; string? rule = null;
        foreach (var b in Text.Split('\n').Select(Bullet).OfType<string>())
        {
            if (AckLine(b) is { } a) Ack = a; else if (AckRule(b) is { } r) rule = r; else if (AfterAck(b) is { } x && Vague(x)) continue;
            else if (PauseLine(b) is { } p) Pause = p; else if (WordOf(b) is { } w) Words.Add(w); else Facts.Add(b);
        }
        Ack ??= rule;
        Words = [.. Words.OrderByDescending(w => w.Heard.Length)]; sounds = [.. Words.Select(w => Sounds(w.Heard))];
    }

    // MARK: changing

    static readonly string[] secrets = ["密码", "口令", "验证码", "密钥", "私钥", "银行卡号", "password", "passcode", "api key", "secret", "token", "pin code", "card number"];
    public static bool IsSecret(string s) => s.Low().HasAny(secrets);

    void Insert(string line, string[] section)
    {
        var l = Text.Split('\n').ToList(); var h = l.FindIndex(x => x.StartsWith("##", StringComparison.Ordinal) && x.HasAny(section));
        if (h >= 0)
        {
            var end = l.FindIndex(h + 1, x => x.StartsWith('#')); if (end < 0) end = l.Count;
            var at = h; for (int i = h + 1; i < end; i++) if (l[i].Trim().Length > 0) at = i;
            l.Insert(at + 1, "- " + line);
        }
        else l.AddRange(["", "## " + L(section[0], section[1]), "- " + line]);
        Text = string.Join("\n", l); Parse();
    }
    /// <summary>Adds a word, replacing what the same sound meant before.</summary>
    public bool Learn(Word w)
    {
        if (WordOf($"{w.Heard} = {w.Means}") != w || IsSecret(w.Heard + w.Means)) return false;
        Drop(b => WordOf(b)?.Heard == w.Heard); Insert($"{w.Heard} = {w.Means}", wordsSection); return true;
    }
    public bool Wait(double seconds)
    {
        var s = Math.Clamp(seconds, 0.4, 3).ToString("0.0", CultureInfo.InvariantCulture);
        Drop(b => PauseLine(b) != null); Insert(L($"停顿：{s} 秒", $"Pause: {s} s"), mannerSection); return true;
    }
    public bool AnswerWith(string a)
    {
        if (AckLine("应声：" + a) != a || a.Contains('\n') || IsSecret(a)) return false;
        Drop(b => AfterAck(b) != null || AckRule(b) != null); Insert(L($"应声：{a}", $"Acknowledge with: {a}"), mannerSection); return true;
    }
    public bool Remember(string fact)
    {
        var f = fact.Replace('\n', ' ').Trim();
        if (f.Length is 0 or > 200 || IsSecret(f)) return false;
        if (WordOf(f) is { } w) return Learn(w);
        if ((AckLine(f) ?? AckRule(f)) is { } a) return AnswerWith(a);
        if (!Facts.Contains(f)) Insert(f, factsSection);
        return true;
    }
    void Drop(Func<string, bool> match) { Text = string.Join("\n", Text.Split('\n').Where(l => Bullet(l) is not { } b || !match(b))); Parse(); }
    /// <summary>Removes the one entry that fits best and returns it.</summary>
    public string? Forget(string about)
    {
        var g = Candidates.Bigrams(about); var low = about.Low(); string? best = null; double top = 0;
        foreach (var b in Words.Select(w => $"{w.Heard} = {w.Means}").Concat(Facts))
        {
            var n = Candidates.Bigrams(b); var l = b.Low();
            var fit = l.Contains(low, StringComparison.Ordinal) || low.Contains(l, StringComparison.Ordinal) ? 2 : n.Count(g.Contains) / (double)Math.Max(1, Math.Min(g.Count, n.Count));
            if (fit > top) { top = fit; best = b; }
        }
        if (best == null || top < 0.5) return null;
        var word = WordOf(best); Drop(b => b == best || word != null && WordOf(b) == word); return best;
    }

    // MARK: reading the user's words

    /// <summary>Whether the user is asking to have something remembered or forgotten. Nothing is written without this.</summary>
    public static bool IsAsked(string s) => s.HasAny("记住", "记着", "记得", "记一下", "记下", "别忘", "以后", "下次", "忘掉", "忘了", "忘记", "别记", "不用记", "改成", "改说", "换成", "应声", "=", "＝") || s.Says("remember", "forget", "from now on", "next time", "keep in mind", "note that", "instead of", "always", "never", "change", "acknowledge", "when I say");
    /// <summary>A sentence that is about the memory itself, so there is nothing on screen to look for.</summary>
    public static bool IsDirect(string s) { var t = Reflex.Normalize(s); return t.StartsWithAny("记住", "你记", "你要记", "你给我记", "别忘了", "忘掉", "你忘掉", "不用记", "别记", "remember", "forget", "dontforget", "keepinmind") || t.EndsWithAny("记住", "记着", "忘掉"); }

    /// <summary>"记住，古罗伯就是 Grok Bot", "古罗伯 = Grok Bot" or "请记住，我语音让你打开欧卡时是 Orca", understood without a model.</summary>
    public static Word? Taught(string s)
    {
        if (!s.IsEastAsian()) return TaughtEnglish(s);
        const string pattern = "^(?:请|你|要|帮我|给我)*(记住|记一下|记下|记着)?[，,:：\\s]*[“\"]?([^=＝，,]{1,28}?)[”\"]?[，,\\s]*(?:那?就|我?(?:其实|指|说|要|想)的|意思|打开的|要打开的|你|应该|要|去|给我)*(=|＝|等于|就是|是指|指的是|是|打开|写成|写作)\\s*(?:打开|启动)?\\s*[“\"]?([A-Za-z][A-Za-z0-9 .+\\-]{0,39}?)[”\"]?[。.！!]?$";
        if (Groups(s, pattern) is not [_, var told, { } left, { } how, { } right] || left.Trim().EndsWith('不')) return null;   // "A 不等于 B" teaches the opposite
        // What comes before the word itself: "以后", "我说", "我语音让你打开".
        var explained = false;
        if (Groups(left, "^((?:以后|下次|每次|当|如果|只要|要是)*)((?:我(?:再|要是|如果)?(?:用?语音)?(?:对你|跟你)?(?:说的|说|让你|叫你|要你|喊的|喊|讲的|讲|念的|念|提到)+)?)(?:去|帮我|给我)*(打开|启动|切换到|切到|开启)?[“\"]?") is [{ } all, var when, var said, var open])
        {
            explained = !string.IsNullOrEmpty(said);
            if (explained || !string.IsNullOrEmpty(when) || open != null) left = left[all.Length..];
        }
        foreach (var end in new[] { "的时候", "的时", "时候", "时", "的话", "这个词" }) if (left.Length > end.Length && left.EndsWith(end, StringComparison.Ordinal)) { left = left[..^end.Length]; break; }
        left = left.Trim('“', '”', '"', ' ');
        // "我老板是 Tom" is something to remember, not a word to correct; so is anything said without being told to.
        if (told == null && how is not ("=" or "＝") && !(explained && s.Contains("以后")) || how == "打开" && !explained || !left.IsEastAsian() || !Short(left) || left.StartsWithAny("我", "你", "的", "这", "那")) return null;
        return new(left, right);
    }
    /// <summary>"Grok Bot 不等于 Grok Build", "Grok Bot is not Grok Build": two names that must not be taken for each other.</summary>
    public static (string, string)? Different(string s)
    {
        const string name = "([A-Za-z](?:[A-Za-z0-9.+]*[A-Za-z0-9+])?(?: (?:[A-Za-z0-9.+]*[A-Za-z0-9+])){0,2}?)";
        foreach (var p in new[] { $@"^(?:请|你|要|给我|记住|记着|，|,|：|:|\s)*{name}\s*(?:不是|不等于|≠|并不是|可不是)\s*{name}[，,。.！!\s]*(?:别|不要|不能)?(?:再)?(?:打开错|开错|弄错|弄混|搞错|搞混|混)?了?[。.！!]?$", $@"(?i)^(?:please\s+)?(?:remember[,:]?\s+(?:that\s+)?)?{name}\s+(?:is not|isn['’]t|does not mean|doesn['’]t mean)\s+{name}[.!]?$" })
            if (Groups(s, p) is [_, { } a, { } b] && !a.Equals(b, StringComparison.OrdinalIgnoreCase)) return (a, b);
        return null;
    }
    /// <summary>Removes every word entry that turns one of the two into the other, and notes that they differ.</summary>
    public bool KeepApart(string a, string b)
    {
        string x = a.Low(), y = b.Low();
        Drop(l => WordOf(l) is { } w && (w.Heard.Low(), w.Means.Low()) is var p && (p == (x, y) || p == (y, x)));
        return Facts.Any(f => f.Low() is var l && l.Contains(x) && l.Contains(y)) || Remember(L($"{a} 和 {b} 是两个应用，不能弄混", $"{a} and {b} are two different apps"));
    }
    /// <summary>All groups of the first match, the whole match first; null where a group took no part.</summary>
    static string?[]? Groups(string s, string pattern) { var m = Regex.Match(s, pattern); return m.Success ? [.. m.Groups.Cast<Group>().Select(g => g.Success ? g.Value : null)] : null; }
    /// <summary>The pieces that the first fitting pattern picks out.</summary>
    static string[]? Pieces(string s, params string[] patterns)
    {
        foreach (var p in patterns) { var m = Regex.Match(s, p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); if (m.Success) return [.. m.Groups.Cast<Group>().Skip(1).Where(g => g.Success).Select(g => g.Value.Trim())]; }
        return null;
    }
    const string quoted = "[“\"]?(.{1,30}?)[”\"]?", end = "[.!]?$";
    /// <summary>"When I say rock bot, I mean Grok Bot", "when I say notepad, open TextEdit", "remember that rock bot means Grok Bot", "rock bot = Grok Bot".</summary>
    static Word? TaughtEnglish(string s) => Pieces(s,
        $@"^(?:please\s+)?(?:remember[,.:]*\s+(?:that\s+)?)?when(?:ever)? i say\s+(?:open\s+)?{quoted}[,.;]*\s+(?:please\s+|you\s+|just\s+)*(?:i mean|it means|that means|write|open|launch|start)\s+{quoted}{end}",
        $@"^(?:please\s+)?remember[,:]?\s+(?:that\s+)?{quoted}\s+(?:means|is spelled|is written|stands for)\s+{quoted}{end}", $@"^{quoted}\s*[=＝]\s*{quoted}{end}") is [var a, var b] ? new(a, b) : null;
    /// <summary>"Say aye aye instead of OK", "change OK to aye aye".</summary>
    static string? AckEnglish(string s, string? now)
    {
        string ok = "[“\"]?(?:" + string.Join("|", new[] { "ok", "okay", now, UsualAck }.OfType<string>().Select(Regex.Escape)) + ")[”\"]?"; const string lead = @"^(?:please\s+|from now on,?\s+|remember to\s+)*";
        return Pieces(s, $@"{lead}say\s+{quoted}\s+instead of\s+(?:saying\s+)?{ok}{end}", $@"{lead}(?:instead of|don['’]t say)\s+(?:saying\s+)?{ok},?\s+say\s+{quoted}{end}", $@"{lead}(?:change|replace)\s+{ok}\s+(?:to|with)\s+{quoted}{end}", $@"{lead}acknowledge\s+(?:me\s+)?with[,.:]?\s+{quoted}{end}",
            $@"^(?:please\s+)?from now on[,.]?\s+(?:please\s+)?(?:(?:always\s+)?(?:answer|reply|respond)\s+(?:me\s+)?with|say)[,.:]?\s+{quoted}{end}") is [{ Length: > 0 } a, ..] ? char.ToUpperInvariant(a[0]) + a[1..] : null;   // it is shown as a sentence
    }

    /// <summary>Said the moment a request is heard, unless the user has chosen something else.</summary>
    public static string UsualAck => L("奴才遵旨", "As you wish");
    /// <summary>A few to pick from in the menu; anything else can be typed or said.</summary>
    public static string[] Acks => Zh ? [UsualAck, "好的老板", "遵命，董事长", "收到", "好"] : [UsualAck, "Yes, boss", "Aye aye, captain", "On it", "OK"];
    /// <summary>"把好改成奴才遵旨", "以后应声说好的老板" or "把奴才遵旨改成遵命董事长", understood without a model. `now` is what is said at present.</summary>
    public static string? AckTaught(string s, string? now = null)
    {
        if (!s.IsEastAsian()) return AckEnglish(s, now);
        var old = string.Join("|", new[] { now, UsualAck }.OfType<string>().Select(Regex.Escape).Prepend("好的?"));
        var pattern = "^(?:记住|以后|你|请|，|,|\\s)*(?:(?:把|将)?(?:应声|语音回复|回话|回应)(?:用语|的时候|时|的话)?[^改换说]{0,6}|(?:把|别说|不要说|不要再说)[“\"]?(?:" + old + ")[”\"]?[，,\\s]*)(?:都|就|要)*(?:改成|换成|改为|换为|改说|说成|说)[：:\\s]*[“\"「]?([^“”\"「」。！!]{1,12})[”\"」]?[。！!]?$";
        return AckRule(s) ?? (Groups(s, pattern) is [_, { } a] && !Vague(a.Trim()) ? a.Trim() : null);
    }
    /// <summary>"别抢话" asks for more patience (+1), "反应快一点" for less (-1).</summary>
    public static int Patience(string s)
    {
        var t = Reflex.Normalize(s); if (t.Length > (s.IsEastAsian() ? 14 : 30)) return 0;
        if (t.HasAny("抢话", "插嘴", "等我说完", "等我讲完", "多等一会", "多等我一会", "慢点回", "letmefinish", "dontinterrupt", "stopinterrupting", "dontcutmeoff", "waituntilimdone", "waittillimdone")) return 1;
        return t.HasAny("反应快一点", "反应快点", "回得快一点", "不用等那么久", "别等那么久", "respondfaster", "answerfaster", "replyfaster", "dontwaitsolong") ? -1 : 0;
    }
    /// <summary>The word entry named in "忘掉古罗伯", by either side.</summary>
    public Word? NamedToForget(string s)
    {
        var t = Reflex.Normalize(s); var p = new[] { "忘掉", "你忘掉", "不用记", "别记", "把", "forgetabout", "forget" }.FirstOrDefault(x => t.StartsWith(x, StringComparison.Ordinal)); if (p == null) return null;
        var y = t[p.Length..]; if (p == "把") { if (!y.EndsWith("忘掉", StringComparison.Ordinal)) return null; y = y[..^2]; }
        return Words.FirstOrDefault(w => Reflex.Normalize(w.Heard) == y || Reflex.Normalize(w.Means) == y);
    }
    /// <summary>Whether a reply claims that the memory was changed.</summary>
    public static bool ClaimsChange(string s) => s.HasAny("记住了", "已记住", "记下了", "记好了", "忘掉了", "忘了", "已经忘", "已忘", "删掉了", "已删除") || s.Says("remembered", "I’ll remember", "I'll remember", "I will remember", "noted", "forgotten", "I forgot", "removed", "saved");

    // MARK: correcting what was heard

    /// <summary>The table gives every character the sound it has most often. zh, ch, sh and ang, eng, ing count as z, c, s and an, en, in, because many people say them so.</summary>
    static readonly Lazy<Dictionary<char, string>> pinyin = new(() =>
    {
        var d = new Dictionary<char, string>(21000);
        using var r = new StreamReader(typeof(Notebook).Assembly.GetManifestResourceStream("pinyin.txt")!, Encoding.UTF8);
        while (r.ReadLine() is { } l) { var at = l.IndexOf(' '); if (at < 1) continue; var p = l[..at]; foreach (var c in l.AsSpan(at + 1)) d[c] = p; }
        return d;
    });
    /// <summary>One pinyin syllable without tone per Chinese character; other characters stand for themselves.</summary>
    internal static string[] Sounds(string s) => [.. s.Low().Select(c => c > 0x2E80 && pinyin.Value.TryGetValue(c, out var p) ? p : c.ToString())];
    /// <summary>Gives the positions where a word of a Chinese sentence begins or ends. Windows has a dictionary for that; without one, every position counts that no common word runs across.</summary>
    public static Func<string, IEnumerable<int>>? Edges { get; set; }

    /// <summary>Writes the user's own words the way they want them, including other characters with the same sound.</summary>
    public string Correct(string s)
    {
        if (Words.Count == 0 || s.Length == 0) return s;
        for (int n = 0; n < Words.Count; n++)
        {
            var w = Words[n];
            s = w.Heard.IsEastAsian() ? s.Replace(w.Heard, w.Means, StringComparison.OrdinalIgnoreCase)
                : Regex.Replace(s, $"(?<![A-Za-z0-9]){Regex.Escape(w.Heard)}(?![A-Za-z0-9])", w.Means.Replace("$", "$$"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);   // "rock" is not in "rocket"
            if (sounds[n].Length < 2 || w.Heard.Any(c => c <= 0x2E80)) continue;
            for (int guard = 0; guard < 20 && Find(sounds[n], s) is { } at; guard++) s = s[..at] + w.Means + s[(at + sounds[n].Length)..];
        }
        return s;
    }
    /// <summary>The same sounds between word boundaries. From three syllables on, one may differ if it starts alike ("古萝卜" for "古罗伯").</summary>
    static int? Find(string[] want, string s)
    {
        var have = Sounds(s); HashSet<int>? edges = null;
        for (int i = 0; i + want.Length <= have.Length; i++)
        {
            int off = 0; var ok = true;
            for (int j = 0; j < want.Length && ok; j++) if (have[i + j] != want[j] && (++off > 1 || want.Length < 3 || have[i + j].Length < 2 || have[i + j][0] != want[j][0])) ok = false;
            if (!ok) continue;
            edges ??= [.. (Edges ?? PlainEdges)(s), 0, s.Length];
            if (edges.Contains(i) && edges.Contains(i + want.Length)) return i;
        }
        return null;
    }
    /// <summary>Words of several characters that a name could be found in by mistake, and the small words after which a new one begins.</summary>
    static readonly string[] common = ["胡萝卜", "咖啡", "卡片", "萝卜", "信用卡", "银行卡", "公交卡", "打卡", "刷卡", "卡住", "熬夜", "骄傲"];
    static IEnumerable<int> PlainEdges(string s)
    {
        var inside = new HashSet<int>();
        foreach (var w in common) for (int at = s.IndexOf(w, StringComparison.Ordinal); at >= 0; at = s.IndexOf(w, at + 1, StringComparison.Ordinal)) for (int k = 1; k < w.Length; k++) inside.Add(at + k);
        return Enumerable.Range(0, s.Length + 1).Where(i => !inside.Contains(i));
    }
}
