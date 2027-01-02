using System.Text.Json;
using VoiceDive;
using Xunit;
using static VoiceDive.Act;
using Line = VoiceDive.ScriptLine;

namespace Tests;

public class DecisionTests
{
    static ScreenState State => new() { App = "微信", Items = [H.Item("按钮", "发送"), H.Item("标签", "通讯录"), .. Enumerable.Range(0, 100).Select(i => new ScreenItem("文字", $"行{i}", new(0, i * 20, 50, 18), Source.Text))] };
    [Fact] public void CandidatesKeepTheRelevantOnes() { var c = Candidates.Build("看看通讯录", State, ["日历"], 20); Assert.Contains(c, a => a.Summary == "点标签 通讯录"); Assert.True(c.Count < 40); }
    [Fact] public void RepeatedNamesGetNumbers() => Assert.Contains(Candidates.Build("打开第三个详情", new() { Items = [.. Enumerable.Range(0, 3).Select(i => new ScreenItem("链接", "详情", new(0, i * 40, 40, 20)))] }), a => a.Summary == "点链接 详情（第3个）");
    [Fact] public void SwitchesSayWhatTheyWillDo() { Assert.Equal("关掉蓝牙（现在开着）", new Click(H.Item("开关", "蓝牙（开）")).Summary); Assert.Equal("打开蓝牙（现在关着）", new Click(H.Item("开关", "蓝牙（关）")).Summary); }
    [Fact] public void ControlsBeatTheirLabels()
    {
        var names = Candidates.Build("把蓝牙关了", new() { Items = [new("文字", "蓝牙", new(0, 0, 30, 16)), new("开关", "蓝牙（开）", new(40, 0, 38, 20)), new("文字", "蓝牙", new(0, 300, 30, 16))] }).Select(a => a.Summary).ToList();
        Assert.Contains("关掉蓝牙（现在开着）", names); Assert.Single(names, n => n == "点文字 蓝牙");
    }
    [Fact] public void EverySentenceIsTakenAsMeantForTheApp()
    {
        using var sent = JsonDocument.Parse(new DecisionRequest("哎你中午吃的什么呀", State, [], before: ["用户说“打开微信”，已经做了：打开微信"]).Body("a/b"));
        Assert.False(sent.RootElement.GetProperty("questions").TryGetProperty("to_me", out _)); Assert.DoesNotContain(DecisionRequest.Exits, e => e.Id == "none"); Assert.Contains("打开微信", sent.RootElement.GetProperty("state").GetString());
    }
    [Fact] public void RoundTrip()
    {
        var acts = Candidates.Build("通讯录", State); var r = new DecisionRequest("通讯录", State, acts);
        using var sent = JsonDocument.Parse(r.Body("a/b-1")); Assert.Equal("a/b-1", sent.RootElement.GetProperty("model").GetString()); Assert.Equal(acts.Count, r.Actions.Count); Assert.Equal(acts.Count + 5, sent.RootElement.GetProperty("questions").GetProperty("next").GetProperty("criteria").EnumerateObject().Count());
        var id = r.Actions.First(a => a.Value.Summary == "点标签 通讯录").Key;
        var d = Decision.Read("""{"answers":{"next":{"choice":"ID","probabilities":{"ID":0.97}},"risky":{"noul":0.02},"finished":{"noul":0.9},"single":{"noul":1}},"usage":{"input_tokens":310,"output_tokens":12,"cost":0.00002}}""".Replace("ID", id), r.Actions);
        Assert.NotNull(d); Assert.True(d.Confidence == 0.97 && d.Single == 1 && d.Usage.Tokens == 322); Assert.Equal("通讯录", ((Click)d.Act!).Item.Name);
        foreach (var bad in new[] { "{}", "", "[1]", "<html>", """{"answers":{"next":{"choice":"c999"}}}""" }) Assert.Null(Decision.Read(bad, r.Actions));
        Assert.Equal("plan", Decision.Read("""{"answers":{"next":{"choice":"plan","confidence":0.5}}}""", r.Actions)?.Choice);
    }
    [Fact] public void ShowsAndAsksInEnglish() => H.En(() =>
    {
        Assert.Equal("Turn off Bluetooth (now on)", new Click(H.Item("开关", "Bluetooth (on)")).Summary); Assert.Equal("Click the Send button", new Click(H.Item("按钮", "Send")).Summary); Assert.Equal("Scroll down", new Scroll(6).Summary);
        var s = new ScreenState { App = "Mail", Title = "Inbox", Items = [H.Item("按钮", "Reply"), H.Item("开关", "Wi-Fi (off)")] };
        var body = new DecisionRequest("Reply to this", s, Candidates.Build("Reply to this", s), ["Open Mail"], ["x"], ["y"]).Body("a/b");
        Assert.False(body.IsEastAsian(), body); Assert.False(Notebook.Blank.IsEastAsian() || string.Concat(Notebook.Acks).IsEastAsian());
        var v = Gate.Direct(new Click(H.Item("按钮", "Delete")), "Show me this email", "x"); Assert.Equal(Gate.Way.Deny, v.Way); Assert.False(v.Text.IsEastAsian());
    });
}

public class StreamTests
{
    [Fact] public void Lines()
    {
        var s = new Splitter(false); var got = new List<Line>();
        foreach (var chunk in new[] { "SAY 好", "的\nOPEN 备忘录\nTYPE 你好\\n世界\nKEY ctrl", "+s\n随便说说\nDONE" }) got.AddRange(s.Feed(chunk).Select(Line.Read).OfType<Line>());
        got.AddRange(s.Finish().Select(Line.Read).OfType<Line>());
        Assert.Equal([new Line.Say("好的"), new Line.Open("备忘录"), new Line.Type("你好\n世界"), new Line.Key(new("s", "ctrl")), new Line.Done()], got);
    }
    [Fact] public void Sentences() { var s = new Splitter(true); Assert.Equal(["今天有雨。"], s.Feed("今天有雨。记得带")); Assert.Equal(["记得带"], s.Finish()); }
    [Fact] public void ATextOfSeveralLinesIsTypedWhole()
    {
        const string s = "SAY Here it is\nSTEP click the page\nTYPE In the abyss,\nOpen your eyes,\n\nthe light is gone.\nKEY ctrl+s\nTYPE one\\ntwo\nDONE";
        foreach (var n in new[] { 1, 3, 50, 500 })
        {
            var r = new Script(); var o = new List<Line>(); for (int i = 0; i < s.Length; i += n) o.AddRange(r.Feed(s[i..Math.Min(s.Length, i + n)])); o.AddRange(r.Finish());
            Assert.Equal([new Line.Say("Here it is"), new Line.Step("click the page"), new Line.Type("In the abyss,\nOpen your eyes,\n\nthe light is gone."), new Line.Key(new("s", "ctrl")), new Line.Type("one\ntwo"), new Line.Done()], o);
        }
    }
    [Fact] public void NewTextGoesOverOldTextOnlyWhenAsked()
    {
        foreach (var s in new[] { "把这段改成英文", "清空，重新写一首诗", "把全文翻译成英文", "Rewrite this in a friendlier tone", "Make it shorter", "Delete everything and start over" }) Assert.True(Script.Replaces(s), s);
        foreach (var s in new[] { "帮我写一首深海的诗", "写一封邀请信", "Write a short poem about the deep sea.", "Write an email to Tom", "Add milk to the list" }) Assert.False(Script.Replaces(s), s);
    }
    [Fact] public void TheSameTextOnceMore()
    {
        const string poem = "In depths where sunlight fades to black,\nSilent giants wander back.\nBioluminescent sparks ignite,\nThe endless, cold, and dark delight.";
        Assert.True(Script.Repeats(poem, poem)); Assert.True(Script.Repeats("In depths where sunlight fades to black,\nThe silent giants wander back.\nWith glowing eyes and ancient grace,\nThey rule the cold, forgotten space.", poem)); Assert.True(Script.Repeats("嘿，这周六一起去潜水吗？期待你的回复！", "嗨，这周六一起去潜水吗？期待你的回复。"));
        foreach (var (a, b) in new[] { ("Diving Trip This Saturday!", "Hey, want to go diving this Saturday? Let me know if you're in!"), ("milk", "eggs"), ("Buy milk tomorrow", "Call the dentist on Monday"), ("第一段讲海面的光和浪。", "第二段讲深海里的黑暗和安静。") }) Assert.False(Script.Repeats(b, a), a);
    }
    [Fact] public void WhatTheRecogniserWrites()
    {
        foreach (var (a, b) in new[] { ("Go diving on Saturday.. and give it a subject.", "Go diving on Saturday and give it a subject."), ("Open notes and write... Buy milk", "Open notes and write. Buy milk"), ("Ready?. Then go", "Ready? Then go"), ("Version 1.5 is out.", "Version 1.5 is out."), ("Wait...", "Wait."), ("what is this?", "What is this?"), ("往下滑", "往下滑") }) Assert.Equal(b, Punctuation.Tidy(a));
        foreach (var (a, b) in new[] { ("打开 O R C A，新建一个标签", "打开 ORCA，新建一个标签"), ("让 Chat G P T 写个标题", "让 ChatGPT 写个标题"), ("好的， 知道了 。", "好的，知道了。"), ("二零二七年十大趋势", "2027年十大趋势"), ("大开微信", "打开微信"), ("帮我大开微信", "帮我打开微信"), ("大开眼界", "大开眼界"), ("弯掉这个标签页", "关掉这个标签页"), ("帮我弯掉这个网页", "帮我关掉这个网页"), ("把这个窗口弯掉", "把这个窗口关掉"), ("玩掉这瓶酒", "玩掉这瓶酒"), ("把它拧弯掉一点", "把它拧弯掉一点"), ("I have a plan", "I have a plan"), ("Plan A B testing", "Plan AB testing") }) Assert.Equal(b, Punctuation.Spoken(a));
        Assert.Equal("open the page and", Punctuation.Join("open the page", "and")); Assert.Equal("打开微信", Punctuation.Join("打开", "微信")); Assert.Equal("打开Orca", Punctuation.Join("打开", "Orca")); Assert.Equal("a", Punctuation.Join("", "a"));
    }
}

public class EndpointerTests
{
    readonly Endpointer e = new(); const Endpointer.Verdict Commit = Endpointer.Verdict.Commit;
    [Fact] public void ABreathDoesNotEndASentence() { foreach (var f in new double?[] { null, 0.5, 0.99 }) Assert.NotEqual(Commit, e.Judge("打开张伟的聊天", 0.7, 0.7, finished: f)); }
    [Fact] public void CompleteSentencesEndFirst() { Assert.Equal(Commit, e.Judge("打开张伟的聊天", 0.8, 0.8, finished: 0.9)); Assert.Equal(Commit, e.Judge("打开张伟的聊天", 1.1, 1.1)); }
    [Fact] public void CutOffSentencesGetMoreTime() { Assert.NotEqual(Commit, e.Judge("给李娜发消息说我想要", 1.7, 1.7)); Assert.NotEqual(Commit, e.Judge("打开张伟的聊天", 1.7, 1.7, finished: 0.1)); Assert.Equal(Commit, e.Judge("给李娜发消息说我想要", 1.8, 1.8, finished: 0.1)); }
    [Fact] public void TheModelOverrulesTheLastWord() { Assert.NotEqual(Commit, e.Judge("就说我晚点到", 0.9, 0.9, finished: 0.95)); Assert.Equal(Commit, e.Judge("就说我晚点到", 1.1, 1.1, finished: 0.95)); }
    [Fact] public void FixedPhrasesAreQuickButNotMidSentence() { Assert.Equal(Endpointer.Verdict.Wait, e.Judge("往下翻", 0.3, 0.05, true)); Assert.Equal(Commit, e.Judge("往下翻", 0.45, 0.45, true)); }
    [Fact] public void Noise() { Assert.NotEqual(Commit, e.Judge("打开张伟的聊天", 1.5, 0.05)); Assert.Equal(Commit, e.Judge("打开张伟的聊天", 2.6, 0)); Assert.Equal(Endpointer.Verdict.Speculate, e.Judge("打开", 0.13, 0.05)); }
    [Fact] public void PatienceStretchesEverything() => Assert.NotEqual(Commit, new Endpointer { Pause = 1.5 }.Judge("打开张伟的聊天", 1.15, 1.15, finished: 0.9));
    [Fact] public void LocalGuess()
    {
        foreach (var s in new[] { "打开张伟的聊天", "你看得到现在的屏幕吗？", "刷新一下", "open the second link", "Open the chat with Sam.", "Zoom in", "Turn it on.", "What does this say?", "Log in" }) Assert.True(Endpointer.LooksFinished(s), s);
        foreach (var s in new[] { "帮我把", "打开设置然后", "给李娜发消息说我想要", "我想", "把它移到", "打开", "Open the", "Tell Sam that I am going to", "Search for flights and", "Ask", "Write an email to my", "Click the," }) Assert.False(Endpointer.LooksFinished(s), s);
    }
}

public class PageTests
{
    [Fact] public void AddressesAreOpenedNotTyped()
    {
        Assert.True(Page.IsAddress("https://mail.google.com") && Page.IsAddress(" https://a.example/x?y=1\n") && !Page.IsAddress("see https://a.example") && !Page.IsAddress("hello"));
        Assert.True(Page.IsAddressBar("地址和搜索栏") && Page.IsAddressBar("Address and search bar") && !Page.IsAddressBar("收件地址") && !Page.IsAddressBar("Subject")); Assert.True(Page.MeansAddressBar("点一下地址栏") && !Page.MeansAddressBar("打开我的邮箱"));
    }
    [Fact] public void AMailIsOneAddress()
    {
        Assert.Equal("https://a.example/?su=%E6%96%B0%E5%B9%B4%20%E5%A5%BD&body=%E4%BD%A0%E5%A5%BD%0A%E8%B0%A2%E8%B0%A2%20100%25", Page.Url("https://a.example/?su=新年 好&body=你好%0A谢谢 100%")); Assert.Equal("https://a.example/x?y=%E4%BD%A0#z", Page.Url("https://a.example/x?y=%E4%BD%A0#z"));
        var m = Page.Mail("a@b.example", "新年 & 好", "你好\n再见", true);
        Assert.Equal("https://mail.google.com/mail/?view=cm&fs=1&to=a@b.example&su=%E6%96%B0%E5%B9%B4%20%26%20%E5%A5%BD&body=%E4%BD%A0%E5%A5%BD%0A%E5%86%8D%E8%A7%81", m);
        Assert.Contains("“新年 & 好”", Page.Shown(m)); Assert.EndsWith(" a.example/x", Page.Shown("https://a.example/x?y=1")); Assert.Equal("mailto:a@b.example?subject=s&body=b", Page.Mail("a@b.example", "s", "b", false)); Assert.Contains("“s”", Page.Shown("mailto:a@b.example?subject=s&body=b"));
        var sp = new Script(); List<Line> got = [.. sp.Feed("SAY 写好了\nMAIL a@b.example | 新年快乐 | 您好：\n\n谢谢您。\\n祝好\nDONE\n"), .. sp.Finish()];
        Assert.Equal([new Line.Say("写好了"), new Line.Mail("a@b.example", "新年快乐", "您好：\n\n谢谢您。\n祝好"), new Line.Done()], got);
        foreach (var s in new[] { "给客户写一封新年邮件，谢谢他这一年的支持，标题你来定", "帮我写封邮件，约朋友这周六去潜水", "Write an email to Tom about Friday", "Draft a mail to the client" }) Assert.True(Page.WritesMail(s), s);
        foreach (var s in new[] { "打开我的邮箱", "写得很好，发出去吧", "点写邮件", "Open my mail", "Reply to this email", "帮我写一首深海的诗" }) Assert.False(Page.WritesMail(s), s);
    }
    [Fact] public void AMeetingIsOneStep()
    {
        DateTimeOffset from = Page.Moment("2027-01-01 16:00")!.Value, to = Page.Moment("2027-01-01T17:00")!.Value; Assert.Equal(3600, (to - from).TotalSeconds);
        Assert.Equal(new Line.Event("飞书会议", "2027-01-01 16:00", "2027-01-01 17:00"), Line.Read("EVENT 飞书会议 | 2027-01-01 16:00 | 2027-01-01 17:00")); Assert.Null(Line.Read("EVENT 飞书会议 | 明天 | 后天")); Assert.Null(Line.Read("EVENT 会 | 2027-01-01 17:00 | 2027-01-01 16:00"));
        var u = Page.FeishuEvent("周会 A&B", from, to); Assert.Contains("“周会 A&B”", Page.Shown(u)); Assert.Contains($"startTime={from.ToUnixTimeSeconds()}&", u); Assert.Contains("SUMMARY:a\\, b\r\n", Page.Calendar("a, b", from, to));
        foreach (var s in new[] { "帮我约一个飞书会议，明天下午四点到五点", "新建日程，周五 15:00 体检，开会", "Schedule a meeting tomorrow at 4 pm" }) Assert.True(Page.MakesEvent(s), s);
        foreach (var s in new[] { "播放最新的一期视频", "看看他最近发的文章", "Play the latest video", "Open her newest post" }) Assert.True(Page.WantsNewest(s), s);
        foreach (var s in new[] { "播放第一个视频", "最近怎么样", "打开视频会议", "Play the video", "What is the latest news" }) Assert.False(Page.WantsNewest(s), s);
        foreach (var s in new[] { "告诉 Kin 明天十点开会", "打开飞书", "今天有什么会", "Open the meeting" }) Assert.False(Page.MakesEvent(s), s);
    }
}

public class EchoTests
{
    static string Left(string heard, params string[] said) => Echo.Strip(heard, said.Select(x => new Echo.Said(x)));
    /// <summary>All of these were really heard, from a speaker into a microphone.</summary>
    [Fact] public void OurOwnVoiceIsTakenOut()
    {
        Assert.Equal("", Left("I'm here", "I’m here")); Assert.Equal("", Left("As you wish, it is written", "As you wish", "It is written")); Assert.Equal("", Left("As you wish, I am only a stand in", "As you wish", "I am only a stand-in"));
        foreach (var x in new[] { "As you wish, I am only his hand in", "As you wish, I am only a standian", "As you wish, I am only as hand in", "As you wish. I am only a sand in", "As you wish, I am only a standing" }) Assert.Equal("", Left(x, "As you wish", "I am only a stand-in"));
        Assert.Equal("", Left("奴才遵旨，记事本打开了", "奴才遵旨", "记事本打开了")); Assert.Equal("", Left("奴才尊旨记事本打开啦", "奴才遵旨", "记事本打开了"));
    }
    [Fact] public void WhatThePersonSaysIsLeft()
    {
        Assert.Equal("type by some milk tomorrow", Left("As you wish, I am only a standing type by some milk tomorrow", "As you wish", "I am only a stand-in")); Assert.Equal("scroll down", Left("As you wish, it is written scroll down", "As you wish", "It is written"));
        Assert.Equal("What is this text about?", Left("As you wish, I am only a stand-in What is this text about?", "As you wish", "I am only a stand-in")); Assert.Equal("打开浏览器。", Left("奴才遵旨，打开浏览器。", "奴才遵旨"));
        Assert.Equal("然后往下滑", Left("记事本打开了，然后往下滑", "记事本打开了")); Assert.Equal("帮我把这个发给张伟", Left("帮我把这个奴才遵旨发给张伟", "奴才遵旨"));
    }
    [Fact] public void TheSameWordsFromThePersonAreNotTaken()
    {
        foreach (var (heard, said) in new[] { ("打开浏览器", "记事本打开了"), ("打开浏览器", "打开了"), ("yes", "Send it, yes or no?"), ("scroll down", "I scrolled down the page for you"), ("open the settings and turn off bluetooth", "Sam says the review moved to three on Friday."), ("打开微信", "张伟说周五的评审改到下午三点"), ("Is it written down anywhere", "It is written") }) Assert.Equal(heard, Left(heard, said));
    }
    [Fact] public void AShortReplyHeardWrongly()
    {
        Assert.True(Echo.Garbled("On here", [new("I’m here")]) && Echo.Garbled("我债", [new("我在")])); Assert.False(Echo.Garbled("打开记事本", [new("我在")]) || Echo.Garbled("停", [new("我在")]) || Echo.Garbled("Open Notepad", [new("I’m here")]) || Echo.Garbled("stop", [new("Done")]) || Echo.Garbled("yes", [new("Done")]));
    }
    sealed class Voice : IVoice { public bool Speaking { get; set; } public double QuietSince { get; set; } public void Speak(string text, bool chinese) => Speaking = true; public void Stop() => Speaking = false; }
    /// <summary>What a microphone made of the replies, again as it really happened, and the same with a person speaking right after them.</summary>
    [Fact] public void RepliesAreNeverTakenForThePerson() => Lang.With(Tongue.Zh, () =>
    {
        static string Hear(string heard, bool after, params string[] said)
        {
            var v = new Voice(); var m = new Mouth(v); var from = Clock.Now; foreach (var s in said) m.Say(s); v.Speaking = false; v.QuietSince = Clock.Now; return m.Without(heard, from, v.QuietSince + (after ? 1.5 : 0.1), (_, _) => true);
        }
        foreach (var (heard, said) in new[] { ("我", "我在"), ("也好吧", "写好了"), ("奴才真值", "奴才遵旨"), ("那一撇地打开了", "Notepad打开了"), ("我饰演练的假模型", "我是演练用的假模型"), ("无财政指", "奴才遵旨"), ("我才真挚", "奴才遵旨"), ("无财政治", "奴才遵旨"), ("我才真止", "奴才遵旨") }) Assert.Equal("", Hear(heard, false, said));
        Assert.Equal("", Hear("奴才真值，那一撇地打开了", false, "奴才遵旨", "Notepad打开了")); Assert.Equal("往下滑", Hear("奴才真值，往下滑", true, "奴才遵旨")); Assert.Equal("停", Hear("奴才遵旨停", false, "奴才遵旨")); Assert.Equal("打开微信", Hear("打开微信", true, "奴才遵旨"));
        foreach (var x in new[] { "无财真值，那", "吾才争执，那就", "无财真值，那一撇地打开了" }) Assert.Equal("", Hear(x, false, "奴才遵旨", "Notepad打开了"));
        Assert.Equal("点第一个", Hear("我才真挚，点第一个", true, "奴才遵旨")); Assert.Equal("打开飞书", Hear("我才真挚，打开飞书", true, "奴才遵旨"));
        foreach (var x in new[] { "打开微信", "给张三回一句晚点到", "今天星期几", "他刚才说了什么", "写一首关于大海的诗", "关掉它", "点第一个", "下一首", "open WeChat" }) { Assert.Equal(x, Hear(x, false, "奴才遵旨")); Assert.Equal(x, Hear(x, false, "奴才遵旨", "写好了")); Assert.Equal(x, Hear(x, true, "奴才遵旨", "Notepad打开了")); }
    });
    /// <summary>At the start of a session the echo canceller leaves a little of the first replies, blurred, and it is heard as anything. Really happened: 奴才遵旨 as 摩擦产品.</summary>
    [Fact] public void WhatIsLeftOfOurVoiceIsNobody()
    {
        string Hear(string heard, double left, double after) { var v = new Voice(); var m = new Mouth(v); var from = Clock.Now; m.Say("奴才遵旨"); v.Speaking = false; v.QuietSince = Clock.Now; return m.Without(heard, from, v.QuietSince + after, (_, _) => true, (_, _) => left); }
        Assert.Equal("", Hear("摩擦产品", 0.03, 0.1)); Assert.Equal("", Hear("摩擦产品", 0.2, 0.1)); Assert.Equal("摩擦产品", Hear("摩擦产品", 1, 0.1)); Assert.Equal("停", Hear("停", 0.03, 0.1)); Assert.Equal("给张三回一句", Hear("给张三回一句", 0.03, 1)); Assert.Equal("给张三回一句晚点到", Hear("给张三回一句晚点到", 0.2, 0.1));
    }
    [Fact] public void WhetherItWasAllHeardWhileSpeaking()
    {
        var v = new Voice(); var m = new Mouth(v); var from = Clock.Now; Assert.False(m.Covers(from, from + 0.1, (_, _) => true)); m.Say("Done"); v.Speaking = false; v.QuietSince = Clock.Now;
        Assert.True(m.Covers(from, v.QuietSince + 0.2, (_, _) => true)); Assert.False(m.Covers(from, v.QuietSince + 0.6, (_, _) => true)); Assert.False(m.Covers(from, v.QuietSince + 0.2, (_, _) => false)); Assert.False(m.Covers(v.QuietSince + 5, v.QuietSince + 5.1, (_, _) => true));
    }
    [Fact] public void OnlyOurFirstWordBeforeThePerson()
    {
        string Cut(string heard, string said) => Echo.Strip(heard, [new(said, Cut: true)]);
        Assert.Equal("scroll down", Cut("I scroll down", "I am only a stand-in")); Assert.Equal("往下滑", Cut("我往下滑", "我是演练用的假模型")); Assert.Equal("I like it", Cut("I like it", "I am only a stand-in")); Assert.Equal("你往下滑", Cut("你往下滑", "我是演练用的假模型")); Assert.Equal("I scroll down", Echo.Strip("I scroll down", [new("I am only a stand-in")]));
    }
    [Fact] public void ASentenceStillBeingSaid()
    {
        string Going(string heard, string said) => Echo.Strip(heard, [new(said, Going: true)]);
        Assert.Equal("", Going("Sam says the re", "Sam says the review moved to three on Friday.")); Assert.Equal("", Going("张伟说周五", "张伟说周五的评审改到下午三点")); Assert.Equal("停", Going("张伟说周五的评审停", "张伟说周五的评审改到下午三点"));
        Assert.Equal("", Echo.Strip("评审改到下午三点", [new("张伟说周五的评审改到下午三点", Late: true)])); Assert.Equal("不对，重来", Echo.Strip("张伟说周五不对，重来", [new("张伟说周五的评审改到下午三点", Cut: true)]));
    }
}
