using System.Text;
using System.Text.RegularExpressions;

namespace VoiceDive;

public abstract record Command
{
    public sealed record Do(Act Act) : Command;
    public sealed record Voice(bool On) : Command;   // spoken replies on or off
    sealed record Plain(string Name) : Command;
    public static readonly Command Stop = new Plain("stop"), EndSession = new Plain("end"), Mute = new Plain("mute"), Resume = new Plain("resume"), Again = new Plain("again"), Confirm = new Plain("confirm"), Cancel = new Plain("cancel");
}

/// <summary>Fixed phrases that run on this PC without any model. The whole utterance must match.</summary>
public static class Reflex
{
    const string Marks = "，。！？、,.!?;；：:~～…\"“”'‘’";
    public static bool IsPunctuation(char c) => char.IsWhiteSpace(c) || Marks.Contains(c);
    public static string TrimMarks(string s) { int a = 0, b = s.Length; while (a < b && IsPunctuation(s[a])) a++; while (b > a && IsPunctuation(s[b - 1])) b--; return s[a..b]; }
    public static string[] Words(string s) => new string([.. s.Select(c => IsPunctuation(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public static string Normalize(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var c in s.ToLowerInvariant()) if (!IsPunctuation(c)) b.Append(c);
        var t = b.ToString();
        foreach (var p in new[] { "请你", "请", "麻烦你", "麻烦", "帮我", "给我", "please", "canyou", "couldyou", "wouldyou", "please" }) if (t.Length > p.Length && t.StartsWith(p, StringComparison.Ordinal)) t = t[p.Length..];
        foreach (var p in new[] { "一下子", "一下", "吧", "呗", "啊", "呀", "哈", "了", "please", "forme" }) if (t.Length > p.Length + 1 && t.EndsWith(p, StringComparison.Ordinal)) t = t[..^p.Length];
        return t;
    }

    static readonly Dictionary<string, Command> table = Table();
    static Dictionary<string, Command> Table()
    {
        var d = new Dictionary<string, Command>();
        void Add(Command c, params string[] phrases) { foreach (var p in phrases) d[Normalize(p)] = c; }
        static Command Key(string k, params string[] m) => new Command.Do(new Act.Key(new(k, m)));
        static Command Scroll(int n) => new Command.Do(new Act.Scroll(n));
        static Command Volume(int n) => new Command.Do(new Act.Volume(n));
        Add(Scroll(6), "往下翻", "往下滚", "向下滚动", "往下滑", "下滑", "往下", "向下翻", "继续往下");
        Add(Scroll(-6), "往上翻", "往上滚", "向上滚动", "往上滑", "上滑", "往上", "向上翻", "继续往上");
        Add(Key("pagedown"), "下一屏", "往下翻一页", "page down");
        Add(Key("pageup"), "上一屏", "往上翻一页", "page up");
        Add(Scroll(-200), "回到顶部", "翻到最上面", "到顶", "最上面", "滑到顶", "滑到顶部", "滑到最上面", "拉到顶", "滚到顶", "翻到顶", "scroll to top", "scroll to the top", "scroll all the way up", "go to the top", "back to top", "back to the top", "top of the page");
        Add(Scroll(200), "翻到底部", "翻到最下面", "到底", "最下面", "滑到底", "滑到底部", "滑到最下面", "拉到底", "滚到底", "翻到底", "scroll to bottom", "scroll to the bottom", "scroll all the way down", "go to the bottom", "bottom of the page", "scroll to the end");
        Add(Key("tab", "ctrl"), "下一个标签", "下一个标签页", "next tab", "go to the next tab");
        Add(Key("tab", "ctrl", "shift"), "上一个标签", "上一个标签页", "previous tab", "go to the previous tab");
        Add(Key("t", "ctrl"), "新建标签", "新建标签页", "新标签页", "打开新标签页", "new tab", "open a new tab", "open new tab");
        Add(Key("n", "ctrl"), "新建窗口", "new window", "open a new window");
        Add(Key("c", "ctrl"), "复制", "拷贝", "copy", "copy that", "copy this", "copy it");
        Add(Key("v", "ctrl"), "粘贴", "paste", "paste it", "paste that", "paste it here");
        Add(Key("a", "ctrl"), "全选", "select all", "select everything");
        Add(Key("z", "ctrl"), "撤销", "撤回上一步", "undo", "undo that", "undo it");
        Add(Key("y", "ctrl"), "重做", "redo", "redo that");
        Add(Key("s", "ctrl"), "保存", "save", "save it", "save this", "save that");
        Add(Key("f", "ctrl"), "页内查找", "查找", "find", "find on page", "find in page");
        Add(Key("f5"), "刷新", "刷新页面", "重新加载", "reload", "refresh", "reload the page", "refresh the page", "refresh this page");
        Add(Key("left", "alt"), "后退", "返回上一页", "回到上一页", "上一页网页", "go back", "back", "previous page");
        Add(Key("right", "alt"), "前进", "go forward");
        Add(Key("=", "ctrl"), "放大", "zoom in");
        Add(Key("-", "ctrl"), "缩小", "zoom out");
        Add(Key("minimize"), "最小化", "minimize", "minimize this", "minimize the window", "minimise");
        Add(Key("f11"), "全屏", "退出全屏", "full screen", "enter full screen", "exit full screen", "go full screen", "leave full screen");
        Add(Key("tab", "win"), "显示所有窗口", "任务视图", "task view", "show all windows");
        Add(Key("d", "win"), "显示桌面", "回到桌面", "show the desktop", "show desktop", "go to the desktop");
        Add(Key("s", "win"), "系统搜索", "打开搜索", "windows search", "open search");
        Add(Key("return"), "回车", "按回车", "press enter", "press return", "hit enter", "hit return");
        Add(Key("tab"), "下一个输入框", "按tab", "press tab", "next field");
        Add(Key("escape"), "按esc", "退出弹窗", "escape", "press escape");
        Add(Volume(12), "大声点", "声音大一点", "音量大一点", "调大音量", "volume up", "louder", "turn it up", "turn up the volume", "turn the volume up");
        Add(Volume(-12), "小声点", "声音小一点", "音量小一点", "调小音量", "volume down", "quieter", "turn it down", "turn down the volume", "turn the volume down");
        Add(Command.Stop, "停", "停下", "停止", "停一停", "别动", "暂停", "先停", "stop", "pause", "stop it", "stop that", "hold on", "wait", "freeze");
        Add(Command.EndSession, "退下", "你退下", "结束会话", "可以退下了", "没事了", "goodbye", "bye", "bye bye", "end session", "end the session", "that's all", "that will be all", "we're done", "dismissed");
        Add(Command.Mute, "静音", "别听了", "mute", "stop listening", "mute yourself");
        Add(Command.Resume, "继续", "接着做", "继续做", "resume", "continue", "go on", "keep going", "carry on");
        Add(Command.Again, "再来一次", "再来", "重复一次", "again", "do it again", "one more time", "once more", "do that again");
        Add(Command.Confirm, "确认", "同意", "可以", "确定", "是的", "好的", "发吧", "行", "confirm", "yes", "ok", "okay", "yeah", "yep", "sure", "go ahead", "do it", "yes please");
        Add(Command.Cancel, "取消", "不要", "不行", "算了", "不用", "cancel", "no", "nope", "never mind", "forget it", "don't", "no thanks");
        return d;
    }

    static readonly HashSet<string> fillers = ["嗯", "嗯嗯", "呃", "额", "啊", "哦", "噢", "哎", "诶", "唉", "那个", "这个", "就是", "然后", "um", "uh", "uhm", "hmm", "mm", "er", "ah", "oh", "well", "so", "and", "like", "youknow"];
    /// <summary>A hesitation sound carries no request, so it must not replace work in progress.</summary>
    public static bool IsFiller(string s) => fillers.Contains(Normalize(s));

    /// <summary>"天黑了，帮我换成深色模式", "switch to dark mode": a reason may come first, but the request must close the sentence.</summary>
    static bool? Appearance(string t)
    {
        if (t.Length > 40) return null;
        foreach (var (dark, names) in new[] { (true, new[] { "深色模式", "暗色模式", "黑暗模式", "夜间模式", "darkmode" }), (false, ["浅色模式", "亮色模式", "明亮模式", "日间模式", "白天模式", "lightmode"]) })
        {
            if (names.FirstOrDefault(n => t.EndsWith(n, StringComparison.Ordinal)) is not { } n) continue;
            var before = t[..^n.Length];
            if (before.Length == 0) return dark;
            var not = before.HasAny("不要", "别", "dont", "donot");
            if (before.EndsWithAny("换成", "切换到", "切换成", "切到", "切成", "换到", "调成", "改成", "变成", "打开", "开启", "用", "switchto", "changeto", "goto", "turnon", "enable", "use", "backto")) return not ? null : dark;
            if (before.EndsWithAny("关掉", "关闭", "退出", "turnoff", "disable")) return not ? null : !dark;
        }
        return null;
    }
    /// <summary>"语音回复我", "你怎么不说话", "turn on spoken replies". Only the setting's own name turns the voice off, so that it never goes away by accident.</summary>
    static bool? Voice(string t)
    {
        if (t.Length > 40) return null;
        bool Fits(string p) => Regex.IsMatch(t, $"^(?:{p})$");
        if (Fits("(?:你|把|以后|先)*(?:关闭|关掉|关上|不要|不用|别用|取消)(?:语音|声音)(?:回复|回答|回话)(?:我)?|(?:把)?(?:语音|声音)(?:回复|回答|回话)(?:关闭|关掉|关上|关)|(?:以后)?只(?:显示|用)文字(?:回复)?(?:我)?") || Fits("(?:turnoff|disable|stop)(?:the)?(?:spokenreplies|voicereplies)")) return false;
        if (Fits("(?:你|把|以后|都|要|得|应该|可以|记得|必须|也)*(?:打开|开启|恢复|用|使用)?(?:语音|声音|说话)(?:来)?(?:回复|回答|回应|回话)(?:我|打开|开启|要|说话|出来|有声音)*|(?:你)?(?:怎么|为什么|为啥|咋)(?:都|又|还)?(?:不|没|没有)(?:用)?(?:语音|声音|说话|出声|吭声)(?:回复|回答|回应|回话)?(?:我)?|(?:你)?(?:开口|要|得|应该)*(?:说话|出声)") || Fits("(?:turnon|enable)(?:the)?(?:spokenreplies|voicereplies)|(?:speak|talk|reply|answer)(?:tome)?(?:outloud|aloud)|(?:speak|talk)tome|whyareyou(?:so)?(?:silent|quiet)|whydontyou(?:speak|talk)(?:tome)?")) return true;
        return null;
    }
    /// <summary>Whether the sentence only wants an answer. A request stays one when it is put politely ("能不能帮我打开微信") or has a question word in it ("把那几张图发给他").</summary>
    public static bool IsQuestion(string s)
    {
        if (!s.IsEastAsian()) return s.Like(@"^(?:so|and|but|well|hey)?[\s,]*(?:what|how|why|who|whose|where|which|when|is|are|am|do|does|did|was|were|has|have|should|will)\b");   // "can you open it?" is a request
        const string lead = @"^(?:请问|请|你|麻烦你?|再|先|然后|那|就|现在|，|,|\s)*", verb = "(?:给.{1,8}?(?:发|打|写|说|留言|回)|跟.{1,8}?说|帮我?|给我|替我|把|打开|关闭|关掉|关上|播放|搜索?|切换?到?|换成|新建|发给?|写|读一下|念一下|翻译|总结|整理|记住?|告诉|回复|约|订|放大|缩小|点一下|点击|往下|往上)(?!了|过|什么|谁|哪|几|多少)";
        if (s.Like(@"(?:了|过)(?:吗|没有|没)[？?。\s]*$")) return true;   // "帮我发了吗"
        if (s.Like(lead + "(?:能不能|可不可以|可以|能|可否|能否)(?:请|麻烦|再|先|也|你)*" + verb) || s.Like(lead + "(?:帮我|给我|替我|麻烦)(?!什么|谁|哪|几|多少)")) return false;
        if (s.Like(@"(?:吗|呢|没有|没)[？?。\s]*$") && !s.Like(@"(?:好|行|可以)吗[？?。\s]*$")) return true;
        if (s.Like(lead + verb)) return false;
        return s.HasAny("吗", "呢", "什么", "怎么", "为什么", "谁", "哪", "多少", "几", "是不是", "能不能", "有没有", "?", "？");
    }

    /// <summary>The many ways of asking for a scroll: "网页再往下滑一点", "向下划", "鼠标往上滚". Six steps are about three quarters of a page.</summary>
    static int? Scroll(string t)
    {
        var m = Regex.Match(t, "^(?:再|继续|接着|然后|把|让|网页|页面|屏幕|浏览器|鼠标|滚轮|窗口|内容|给我|帮我|你)*(?:往|向|朝)?(下|上)(?:面|边)?(?:滑动|滚动|滑|翻|滚|拉|划|刷|挪)(?:下去|上去|下来|上来|一下)?(?:网页|页面|屏幕|鼠标|滚轮)?(一点点|一点儿|一点|一些|点|半屏|半页|一页|一屏|两页|两屏|三页|三屏)?$");
        if (!m.Success) return ScrollEnglish(t);
        var much = m.Groups[2].Value;
        int n = much.Length == 0 ? 6 : much.StartsWith('两') ? 14 : much.StartsWith('三') ? 21 : much is "一页" or "一屏" ? 7 : much.StartsWith('半') ? 4 : 2;
        return m.Groups[1].Value == "下" ? n : -n;
    }
    /// <summary>"Scroll down a bit", "scroll the page up", "keep scrolling down", without the spaces.</summary>
    static int? ScrollEnglish(string t)
    {
        var m = Regex.Match(t, "^(?:now|then|and|just|keep|continue)*(?:scroll|scrolling|swipe|go|move)(?:the|this)?(?:page|window|screen)?(down|up)(?:the|this)?(?:page|window|screen)?(alittlebit|alittle|abit|slightly|halfapage|apage|onepage|ascreen|twopages|threepages)?(?:more|further|again)?$");
        if (!m.Success) return null;
        int n = m.Groups[2].Value switch { "" => 6, "halfapage" => 4, "apage" or "onepage" or "ascreen" => 7, "twopages" => 14, "threepages" => 21, _ => 2 };
        return m.Groups[1].Value == "down" ? n : -n;
    }

    /// <summary>Whether the user's own words ask for something to be closed.</summary>
    public static bool WantsClosed(string s)
    {
        if (!s.IsEastAsian()) return s.Like(@"\b(?:close|quit|exit)\b") && !s.Like(@"\b(?:don['’]?t|do not|never)\s+(?:close|quit|exit)\b");
        return s.Like("关闭|关掉|关上|关了|关一下|关下|叉掉|退出|把.+关|[帮给]我关|^关(?!注|于|机|键|心|系|联|节)") && !s.Like("(?:不要|别|不用|先别|不能)(?:给我|把.*)?(?:关|叉|退出)");
    }
    /// <summary>"关闭这个公众号文章", "把这个窗口关了", "close this tab", "退出微信". Nothing when the words leave open what is meant ("关掉它", "关闭弹窗"); then the model looks at the screen.</summary>
    static Act? Closing(string t, IReadOnlyList<WindowInfo>? windows, Func<string, string?>? resolveApp)
    {
        if (t.Length > 40) return null;
        string? Inside(string p) => Regex.Match(t, p) is { Success: true } m ? m.Groups[1].Value : null;
        if ((Inside("^(?:退出|quit|exit)(.+)$") ?? Inside("^(?:把|将)(.+?)(?:给我|给)?退出$")) is { } q) return (resolveApp?.Invoke(q) ?? resolveApp?.Invoke(Bare(q))) is { } app ? new Act.Quit(app) : null;
        if ((Inside("^(?:关闭|关掉|关上|关了|叉掉|关(?!注|于|机|键|心|系|联|节)|close)(?:一下)?(.+)$") ?? Inside("^(?:把|将)(.+?)(?:给我|给)?(?:关闭|关掉|关上|关|叉掉)$")) is not { } n) return null;
        const string these = "(?:这个|那个|这一个|这篇|那篇|这一篇|这条|这张|这份|这|那|当前|现在|最前面|前面|眼前|打开|正在看|我|的)*", that = "(?:the|this|that|my|current|front|browser|web)*";
        bool Fits(string p) => Regex.IsMatch(n, $"^(?:{p})$");
        if (Fits(these + "(?:标签页?|tab页?|网页|页面|(?:公众号)?文章|公众号|推文|帖子|文档|文件|图片|小程序)") || Fits(that + "(?:tab|page|webpage|website|site|article|post|document|doc|file|picture|image)")) return new Act.ClosePage();
        if (Fits(these + "窗口?") || Fits(that + "window")) return new Act.CloseWindow();
        // An app by its name. Only one that has a window, so that "关掉蓝牙" still means the switch.
        var name = n.EndsWith("的窗口", StringComparison.Ordinal) ? n[..^3] : n.EndsWith("窗口", StringComparison.Ordinal) ? n[..^2] : n;
        foreach (var a in new[] { name, Bare(name) }) if ((windows?.FirstOrDefault(w => Normalize(w.App) == a) ?? (resolveApp?.Invoke(a) is { } r ? windows?.FirstOrDefault(w => w.App == r) : null)) is { } w) return new Act.CloseWindow(w);
        return null;
    }

    static readonly string[] openPrefixes = ["打开", "切换到", "切到", "启动", "回到", "去", "open", "switchbackto", "switchto", "launch", "start", "gobackto", "goto", "bringup"];
    /// <summary>The name without "the" or "app" around it.</summary>
    static string Bare(string n)
    {
        var t = n;
        foreach (var p in new[] { "the", "my" }) if (t.Length > p.Length && t.StartsWith(p, StringComparison.Ordinal)) { t = t[p.Length..]; break; }
        foreach (var p in new[] { "application", "app", "window" }) if (t.Length > p.Length && t.EndsWith(p, StringComparison.Ordinal)) { t = t[..^p.Length]; break; }
        return t;
    }

    /// <summary>Returns the command and how long the text must stay unchanged before it may fire.</summary>
    public static (Command Command, double Settle)? Match(string heard, IReadOnlyList<WindowInfo>? windows = null, Func<string, string?>? resolveApp = null)
    {
        var t = Normalize(heard);
        if (t.Length == 0) return null;
        if (table.TryGetValue(t, out var c)) return (c, 0.12);
        if (Scroll(t) is { } n) return (new Command.Do(new Act.Scroll(n)), 0.12);
        if (Voice(t) is { } on) return (new Command.Voice(on), 0.2);
        if (Appearance(t) is { } dark) return (new Command.Do(new Act.Appearance(dark)), 0.2);
        if (Closing(t, windows, resolveApp) is { } shut) return (new Command.Do(shut), 0.3);
        foreach (var p in openPrefixes)
        {
            if (t.Length <= p.Length || !t.StartsWith(p, StringComparison.Ordinal)) continue;
            string full = t[p.Length..], brief = p[0].IsAscii() ? Bare(full) : full;
            foreach (var name in brief == full ? new[] { full } : [full, brief])
            {
                if (p is not ("打开" or "open" or "启动" or "launch" or "start") && windows?.FirstOrDefault(w => Normalize(w.App) == name || w.Title.Length > 0 && Normalize(w.Title) == name) is { } w) return (new Command.Do(new Act.FocusWindow(w)), 0.3);
                // "打开设置" may still grow into "打开设置里的蓝牙", so wait a little longer.
                if (resolveApp?.Invoke(name) is { } app) return (new Command.Do(new Act.OpenApp(app)), 0.3);
            }
        }
        return null;
    }
}

/// <summary>Takes the app's own voice out of what the microphone heard, for PCs where it comes back from the speaker. What is left is what the person said.</summary>
public static class Echo
{
    /// <param name="Going">Still being said, so only its beginning can have been heard yet, and only as the last thing.</param>
    /// <param name="Cut">Stopped before its end.</param>
    /// <param name="Late">Its beginning was heard earlier and is not in the text any more.</param>
    public readonly record struct Said(string Text, bool Going = false, bool Cut = false, bool Late = false);
    readonly record struct Token(string Key, int Start, int End);

    /// <summary>Words, or the sounds of single Chinese characters.</summary>
    static List<Token> Tokens(string s)
    {
        var l = new List<Token>(); var sounds = Notebook.Sounds(s);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] > 0x2E80) { if (char.IsLetter(s[i])) l.Add(new(sounds[i], i, i + 1)); continue; }
            if (!char.IsLetterOrDigit(s[i])) continue;
            int j = i; while (j < s.Length && s[j] <= 0x2E80 && (char.IsLetterOrDigit(s[j]) || s[j] is '\'' or '’')) j++; l.Add(new(s[i..j].Low().Replace("’", "'"), i, j)); i = j - 1;
        }
        return l;
    }
    public static int Count(string s) => Tokens(s).Count;
    /// <summary>Roughly how many syllables it takes to say this.</summary>
    public static int Syllables(string s) => Tokens(s).Sum(t => s[t.Start] > 0x2E80 ? 1 : Math.Max(1, Regex.Count(t.Key, "[aeiouy]+")));
    static int Distance(string a, string b)
    {
        var d = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++) { var corner = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { var up = d[j]; d[j] = Math.Min(Math.Min(d[j], d[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)); corner = up; } }
        return d[b.Length];
    }
    static bool Same(string a, string b) => a == b || a.Length > 3 && b.Length > 3 && Distance(a, b) <= Math.Max(a.Length, b.Length) / 4;

    /// <summary>How far this is, by its sound, from the nearest piece of what we said: 0 the same, 1 nothing alike. 奴才遵旨 heard as 我才真挚 is 0.3.</summary>
    public static double Far(string heard, IEnumerable<Said> said)
    {
        string a = string.Concat(Tokens(heard).Select(t => t.Key)), b = string.Concat(said.SelectMany(u => Tokens(u.Text)).Select(t => t.Key)); var d = new int[b.Length + 1]; if (a.Length == 0) return 0;
        for (int i = 1; i <= a.Length; i++) { var corner = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { var up = d[j]; d[j] = Math.Min(Math.Min(up, d[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)); corner = up; } }
        return (double)d.Min() / a.Length;
    }
    /// <summary>Words of ours that were heard as others: "I'm here" as "On here". Only for sounds from the time we were speaking. The limits are measured: seven of eight of our own are found, and one in thirty of the person's would be lost.</summary>
    public static bool Garbled(string heard, IReadOnlyCollection<Said> said, bool speaking = false) => Reflex.Match(heard) == null && Far(heard, said) <= (Count(heard) <= 2 ? 0.34 : speaking ? 0.5 : 0.43);

    public static string Strip(string heard, IEnumerable<Said> said)
    {
        var h = Tokens(heard); var gone = false;
        foreach (var u in said)
        {
            var s = Tokens(u.Text); if (s.Count == 0 || h.Count == 0) continue;
            if (Find(h, s, u) is not { } f)
            {
                // Only our first word was heard before the person spoke over us: "I scroll down" is a command behind the "I" of "I am looking".
                if ((u.Cut || u.Going) && h.Count > 1 && h[0].Key == s[0].Key && Reflex.Match(heard) == null && Reflex.Match(heard[h[1].Start..]) != null) { h.RemoveAt(0); gone = true; continue; }
                // All of it was heard as other words, up to a comma, and the person went on from there.
                if (u.Cut || u.Late || h.Count < 3) continue; var ours = string.Concat(s.Select(t => t.Key)); int w = 0; var least = 0.4;
                for (int n = 2; n < h.Count && n <= s.Count + 2; n++) { if (!heard[h[n - 1].End..h[n].Start].Any(char.IsPunctuation)) continue; var t = string.Concat(h.Take(n).Select(x => x.Key)); var far = (double)Distance(t, ours) / Math.Max(t.Length, ours.Length); if (far <= least) (least, w) = (far, n); }
                if (w > 0) { h.RemoveRange(0, w); gone = true; } continue;
            }
            // The end of what was said may have been heard as some other word: "a stand-in" as "a standian".
            var tail = string.Concat(s.Skip(f.To).Select(t => t.Key)); int more = 0;
            if (tail.Length > 2) for (int n = 1; n <= 3 && f.Start + f.Length + n <= h.Count; n++) { var t = string.Concat(h.Skip(f.Start + f.Length).Take(n).Select(x => x.Key)); if (Distance(t, tail) <= Math.Max(t.Length, tail.Length) * 0.4) more = n; }
            if (tail.Length == 2 && f.To == s.Count - 1 && f.Start + f.Length < h.Count && h[f.Start + f.Length] is var x0 && x0.Key.Length == 2 && x0.Key[0] == tail[0] && heard[x0.Start] > 0x2E80) more = 1;   // 了 heard as 啦
            h.RemoveRange(f.Start, f.Length + more); gone = true;
        }
        if (!gone) return heard; if (h.Count == 0) return "";
        var o = new System.Text.StringBuilder(); int at = -1;   // the words that are left, with the marks that follow them
        foreach (var t in h) { if (at >= 0 && heard[at..t.Start].Any(char.IsLetterOrDigit)) { var c = o.ToString().TrimEnd(); o.Clear().Append(c).Append(c[^1] > 0x2E80 || heard[t.Start] > 0x2E80 ? "" : " "); } else if (at >= 0) o.Append(heard, at, t.Start - at); o.Append(heard, t.Start, t.End - t.Start); at = t.End; }
        if (!heard[at..].Any(char.IsLetterOrDigit)) o.Append(heard, at, heard.Length - at); return o.ToString().Trim();
    }
    /// <summary>Where the sentence was heard, if it was: the stretch of both that is most alike, as long as it is long enough and begins where the sentence begins.</summary>
    static (int Start, int Length, int To)? Find(List<Token> h, List<Token> s, Said u)
    {
        bool Like(int i, int j) => Same(h[i - 1].Key, s[j - 1].Key) || u.Going && i == h.Count && s[j - 1].Key.StartsWith(h[i - 1].Key, StringComparison.Ordinal);   // the last word may be half said
        var d = new int[h.Count + 1, s.Count + 1]; int best = 0, bi = 0, bj = 0;
        for (int i = 1; i <= h.Count; i++)
            for (int j = 1; j <= s.Count; j++)
            {
                d[i, j] = Math.Max(0, Math.Max(d[i - 1, j - 1] + (Like(i, j) ? 2 : -1), Math.Max(d[i - 1, j], d[i, j - 1]) - 1));
                if (d[i, j] > best || d[i, j] == best && best > 0 && j > bj && bi < i && Like(i, j)) (best, bi, bj) = (d[i, j], i, j);
            }
        if (best == 0) return null;
        int a = bi, b = bj, same = 0;
        while (a > 0 && b > 0 && d[a, b] > 0) { var m = Like(a, b); if (d[a, b] == d[a - 1, b - 1] + (m ? 2 : -1)) { if (m) same++; a--; b--; } else if (d[a, b] == d[a - 1, b] - 1) a--; else b--; }
        int inHeard = bi - a, inSaid = bj - b, n = s.Count; var atEnd = bi == h.Count;
        if (same < 0.6 * Math.Max(inHeard, inSaid)) return null;
        var part = u.Late && same >= 3 || u.Cut && b == 0 && same >= 2 || u.Going && (atEnd && (b == 0 || u.Late) || b == 0 && same >= 3); if (part) return (a, inHeard, bj);
        if (b > Math.Max(0, n / 4)) return null;   // it is heard from its beginning, or somebody else is saying those words
        return n <= 3 ? same == n ? (a, inHeard, bj) : null : same >= 0.6 * n ? (a, inHeard, bj) : null;
    }
}

/// <summary>"抢红包" in WeChat, found on the screen without asking a model, because others are quick too. It opens one when told to; it never waits for them by itself.</summary>
public static class RedPacket
{
    public static bool IsAsked(string s)
    {
        var t = Reflex.Normalize(s);
        return Regex.IsMatch(t, "^(?:快|赶紧|快点|去|微信)*(?:抢|领|拆开|拆|开|打开|点开|收)(?:一下|个|这个|那个|微信|新|最新的|他的|她的|群里的)*红包(?:快|快点)?$") || Regex.IsMatch(t, "^(?:把)?(?:这个|那个|微信|群里的)*红包(?:抢|领|拆|打开|点开|收)(?:了|掉|一下)?$")
            || t is "openredpacket" or "opentheredpacket" or "grabtheredpacket" or "grabredpacket" or "opentheredenvelope" or "grabtheredenvelope";
    }
    /// <summary>The newest packet in the open chat that nobody has opened yet: the lowest one on the screen.</summary>
    public static ScreenItem? Newest(IReadOnlyList<ScreenItem> items)
    {
        var done = items.Where(i => i.Name.Length < 14 && i.Name.HasAny("已领取", "已被领完", "已过期", "已退还", "Opened", "Expired")).ToList();
        return items.Where(i => i.Name is "微信红包" or "WeChat Red Packet" or "Red Packet" && !done.Any(d => Math.Abs(d.Frame.X - i.Frame.X) < 160 && i.Frame.MidY - d.Frame.MidY is >= 0 and < 90)).MaxBy(i => i.Frame.MidY);
    }
    /// <summary>The chat in the list whose last message is a packet; the highest is the latest.</summary>
    public static ScreenItem? Chat(IReadOnlyList<ScreenItem> items) => items.Where(i => i.Name.HasAny("[微信红包]", "［微信红包］", "【微信红包】", "[Red Packet]")).MinBy(i => i.Frame.MidY);
    /// <summary>The round gold button on an unopened packet.</summary>
    public static ScreenItem? Button(IReadOnlyList<ScreenItem> items) => items.FirstOrDefault(i => i.Name.Trim() is "開" or "开" or "Open");
    /// <summary>Why there is nothing to open, in WeChat's own words.</summary>
    public static string? Refusal(IReadOnlyList<ScreenItem> items) => items.FirstOrDefault(i => i.Name.Length < 40 && i.Name.HasAny("手慢了", "派完了", "已超过24小时", "在手机上", "手机微信"))?.Name;
    /// <summary>The amount shown once it is open.</summary>
    public static string? Amount(IReadOnlyList<ScreenItem> items) => items.FirstOrDefault(i => Regex.IsMatch(i.Name, @"^[¥￥]?\s*\d{1,5}\.\d{2}\s*元?$")) is { } x ? new string([.. x.Name.Where(c => char.IsAsciiDigit(c) || c == '.')]) : null;
}
