using VoiceDive;
using Xunit;
using Word = VoiceDive.Notebook.Word;

namespace Tests;

public class NotebookTests
{
    static Notebook Book { get { var b = new Notebook(); b.Learn(new("古罗伯", "Grok Bot")); b.Learn(new("奥卡", "Orca")); return b; } }
    [Theory, InlineData("打开奥卡", "打开Orca"), InlineData("打开古罗伯", "打开Grok Bot"), InlineData("打开古萝卜。", "打开Grok Bot。"), InlineData("用古罗博搜一下", "用Grok Bot搜一下"), InlineData("切到奥咖看看", "切到Orca看看"), InlineData("帮我熬咖啡", "帮我熬咖啡"), InlineData("买两根胡萝卜", "买两根胡萝卜"), InlineData("打开微信", "打开微信"), InlineData("", "")]
    public void Corrects(string heard, string want) => Assert.Equal(want, Book.Correct(heard));
    [Fact] public void Teaching()
    {
        Assert.Equal(new Word("古罗伯", "Grok Bot"), Notebook.Taught("记住，古罗伯就是 Grok Bot。")); Assert.Equal(new Word("奥卡", "Orca"), Notebook.Taught("奥卡 = Orca")); Assert.Equal(new Word("奥卡", "Orca"), Notebook.Taught("你记住我说的奥卡是Orca"));
        foreach (var s in new[] { "记住明天下午是开会", "这个是 Orca", "打开微信", "记住我喜欢用 Safari" }) Assert.Null(Notebook.Taught(s));
    }
    [Theory, InlineData("请记住，我语音让你打开欧卡时是 Orca"), InlineData("请记住，我语音让你打开欧卡时，是 Orca。"), InlineData("记住，我说欧卡的时候是 Orca"), InlineData("记住我说打开欧卡，就打开 Orca"), InlineData("请记住我让你打开欧卡，指的是 Orca"), InlineData("以后我说欧卡就是 Orca"), InlineData("记住，打开欧卡是打开 Orca"), InlineData("记住，欧卡是 Orca"), InlineData("记住我语音说的“欧卡”是 Orca"), InlineData("以后欧卡 = Orca")]
    public void TheWordIsFoundInsideTheSentence(string s) { Assert.Equal(new Word("欧卡", "Orca"), Notebook.Taught(s)); var b = new Notebook(); b.Learn(Notebook.Taught(s)!); Assert.Equal("打开Orca", b.Correct("打开欧卡")); }
    [Theory, InlineData("记住我老板是 Tom"), InlineData("记住我的名字是 Kin"), InlineData("记住我用的是 Safari"), InlineData("以后我用 Safari"), InlineData("打开微信，然后打开 Safari"), InlineData("我说的是 Orca"), InlineData("记住打开微信之后打开 Safari")]
    public void FactsAreNotWords(string s) => Assert.Null(Notebook.Taught(s));
    [Fact] public void KeepsHandWrittenLinesAndReplacesWords()
    {
        var b = new Notebook("# 我的\r\n随手写的一行\r\n## 常用词\r\n- 奥卡 = 奥卡斯\r\n## 记住的事\r\n- 用户喜欢深色模式\r\n");   // Notepad ends lines with two characters
        Assert.True(b.Learn(new("奥卡", "Orca")) && b.Remember("用户周五下午不开会") && b.Remember("用户周五下午不开会"));
        Assert.Equal([new Word("奥卡", "Orca")], b.Words); Assert.Equal(["用户喜欢深色模式", "用户周五下午不开会"], b.Facts); Assert.Contains("随手写的一行", b.Text);
        Assert.Equal("用户喜欢深色模式", b.Forget("深色模式")); Assert.Single(b.Facts); Assert.Null(b.Forget("天气")); Assert.Equal(new Notebook(b.Text).Words, b.Words);
    }
    [Fact] public void AWordWrittenAsAFactIsStillAWord() { var b = Book; Assert.True(b.Remember("古罗伯=Grok Bot") && b.Facts.Count == 0 && b.Words.Count == 2); }
    [Fact] public void ForgettingAWordByName()
    {
        Assert.Equal(new Word("古罗伯", "Grok Bot"), Book.NamedToForget("忘掉古罗伯。")); Assert.Equal(new Word("奥卡", "Orca"), Book.NamedToForget("把Orca忘掉")); Assert.Null(Book.NamedToForget("忘掉昨天的事"));
        var b = Book; Assert.NotNull(b.Forget("古罗伯 = Grok Bot")); Assert.Equal([new Word("奥卡", "Orca")], b.Words);
    }
    [Fact] public void Acknowledgement()
    {
        foreach (var t in new[] { "把好改成奴才遵旨", "语音回复好改成奴才遵旨。", "以后应声说“奴才遵旨”", "别说好，改说奴才遵旨" }) Assert.Equal("奴才遵旨", Notebook.AckTaught(t));
        Assert.Equal("奴才遵旨", Notebook.UsualAck); foreach (var a in Notebook.Acks) { var c = new Notebook(); Assert.True(c.AnswerWith(a) && c.Ack == a); }
        foreach (var t in new[] { "把奴才遵旨改成好的老板", "以后应声说好的老板", "语音回复改成好的老板。", "别说奴才遵旨，改说好的老板" }) Assert.Equal("好的老板", Notebook.AckTaught(t));
        Assert.Equal("遵命，董事长", Notebook.AckTaught("以后应声说遵命，董事长")); Assert.Equal("好的老板", Notebook.AckTaught("把遵命改成好的老板", "遵命")); Assert.Null(Notebook.AckTaught("把遵命改成好的老板"));
        foreach (var t in new[] { "把标题改成奴才遵旨", "把好友备注改成小王", "回复张伟说好", "打开微信" }) Assert.Null(Notebook.AckTaught(t));
        var b = Book; Assert.True(b.Ack == null && b.AnswerWith("奴才遵旨") && b.AnswerWith("嗻") && b.Ack == "嗻" && b.Facts.Count == 0 && b.Words.Count == 2);
    }
    /// <summary>"语音回复要说话" once made "话" the acknowledgement.</summary>
    [Fact] public void AskingForAVoiceIsNotAnAcknowledgement()
    {
        foreach (var t in new[] { "语音回复要说话", "你语音回复说话", "回应我要说一声", "应声说一下", "回话的时候说话", "收到张伟的消息就回复他“我在路上”", "听到什么就说什么" }) Assert.Null(Notebook.AckTaught(t));
        var b = new Notebook("## 记住的事\n- 喜欢深色\n— 收到用户指令后，立即语音回复「奴才遵旨」\n## 说话方式\n- 应声：话\n"); Assert.Equal("奴才遵旨", b.Ack); Assert.Equal(["喜欢深色"], b.Facts);
        Assert.True(b.AnswerWith("嗻") && b.Ack == "嗻" && !b.Text.Contains("应声：话") && !b.Text.Contains("奴才遵旨"));
        Assert.Equal("好的老板", Notebook.AckTaught("收到指令后立即回复「好的老板」")); Assert.Null(new Notebook("- 应声：话").Ack); Assert.Empty(new Notebook("- 应声：话").Facts);
        Assert.Equal(["手写的一条", "另一条", "第三条"], new Notebook("— 手写的一条\n–另一条\n• 第三条\n---\n").Facts);
    }
    [Fact] public void Patience()
    {
        Assert.True(Notebook.Patience("别抢话") == 1 && Notebook.Patience("等我说完再回") == 1 && Notebook.Patience("反应快一点") == -1 && Notebook.Patience("打开微信") == 0);
        var b = Book; b.Wait(1.4); b.Wait(1.8); Assert.True(b.Pause == 1.8 && b.Facts.Count == 0 && b.Text.Contains("停顿：1.8 秒") && new Notebook("- 停顿：99 秒").Pause == 3);
    }
    [Fact] public void SecretsAreNotKept() { var b = new Notebook(); Assert.True(!b.Remember("用户的开机密码是 123") && !b.Learn(new("口令", "abc")) && b.Text == Notebook.Blank); }
    [Fact] public void NothingIsRememberedUnasked()
    {
        foreach (var s in new[] { "看看张伟说了什么", "打开朋友圈" }) Assert.False(Notebook.IsAsked(s));
        Assert.True(Notebook.IsAsked("记住我不吃辣") && Notebook.IsDirect("记住我不吃辣") && !Notebook.IsDirect("在备忘录里记一下明天开会")); Assert.True(Notebook.IsDirect("把不吃辣那条忘掉") && Notebook.IsDirect("我不吃辣，你要记住") && !Notebook.IsDirect("勾上记住密码"));
    }
    [Fact] public void TwoAppsAreKeptApart()
    {
        foreach (var t in new[] { "Grok Bot 不等于 Grok Build", "Grok Bot 不是 Grok Build，别打开错了", "记住，Grok Bot 不等于 Grok Build。", "Remember that Grok Bot is not Grok Build." }) { Assert.Equal(("Grok Bot", "Grok Build"), Notebook.Different(t)); Assert.Null(Notebook.Taught(t)); }
        foreach (var t in new[] { "Grok Bot 就是 Grok Build", "这个不是 Orca", "Grok Bot 不是很好用" }) Assert.Null(Notebook.Different(t));
        var b = new Notebook("## 常用词\n- 古罗伯 = Grok Bot\n- Grok Bot = Grok Build\n## 记住的事\n"); Assert.True(b.KeepApart("Grok Bot", "Grok Build")); Assert.Equal([new Word("古罗伯", "Grok Bot")], b.Words); Assert.True(b.Facts.Count == 1 && b.Correct("打开Grok Bot") == "打开Grok Bot");
        var once = b.Text; Assert.True(b.KeepApart("Grok Build", "Grok Bot") && b.Text == once);
    }
    [Fact] public void InEnglish() => H.En(() =>
    {
        foreach (var s in new[] { "When I say rock bot, I mean Grok Bot.", "Remember that rock bot means Grok Bot", "Please remember, when I say \"rock bot\" it means Grok Bot", "rock bot = Grok Bot" }) Assert.Equal(new Word("rock bot", "Grok Bot"), Notebook.Taught(s));
        foreach (var s in new[] { "Remember that my meeting is at three", "Remember I don't eat meat", "What does this mean?" }) Assert.Null(Notebook.Taught(s));
        var b = new Notebook(); Assert.True(b.Learn(new("rock", "Grok")) && b.Remember("The user does not eat meat") && b.AnswerWith("Aye aye, captain")); b.Wait(1.4);
        Assert.Equal("open Grok, not the rocket", b.Correct("open Rock, not the rocket")); Assert.True(b.Facts is ["The user does not eat meat"] && b.Ack == "Aye aye, captain" && b.Pause == 1.4 && !b.Text.IsEastAsian());
        Assert.Equal(new Word("rock", "Grok"), b.NamedToForget("Forget rock.")); Assert.True(b.Forget("eat meat") != null && b.Facts.Count == 0);
        var old = new Notebook("# 我的\n## 常用词\n- 奥卡 = Orca\n## 记住的事\n"); Assert.True(old.Remember("Likes dark mode") && old.Text.Split("##").Length == 3);   // a document begun in Chinese is carried on
        foreach (var s in new[] { "Say yes boss instead of OK", "From now on, say yes boss instead of okay.", "Change OK to yes boss", "Change as you wish to yes boss", "Instead of saying OK, say yes boss" }) Assert.Equal("Yes boss", Notebook.AckTaught(s));
        Assert.Null(Notebook.AckTaught("Change the title to yes boss")); Assert.Null(Notebook.AckTaught("Reply okay to Sam")); Assert.True(Notebook.Patience("Let me finish!") == 1 && Notebook.Patience("Respond faster") == -1 && Notebook.Patience("Finish the report") == 0);
        Assert.True(Notebook.IsAsked("Remember I don't eat meat") && Notebook.IsDirect("Remember I don't eat meat") && !Notebook.IsAsked("Open the calendar") && Notebook.ClaimsChange("OK, noted.") && !Notebook.ClaimsChange("There is a note"));
    });
    [Fact] public void AnAppByAnotherName()
    {
        foreach (var t in new[] { "Remember, when I say Notepad, open TextEdit.", "Remember when I say Notepad. Open TextEdit", "When I say open Notepad, open TextEdit", "Whenever I say Notepad, I mean TextEdit." }) Assert.Equal(new Word("Notepad", "TextEdit"), Notebook.Taught(t));
        foreach (var t in new[] { "Open Notepad", "When I say go, open the door for me and then tell everyone outside to come in", "Say yes, boss", "When does it open" }) Assert.Null(Notebook.Taught(t));
        foreach (var t in new[] { "From now on, answer with yes, boss.", "From now on, answer with. Yes, boss.", "From now on say yes, boss" }) Assert.Equal("Yes, boss", Notebook.AckTaught(t));
        Assert.Null(Notebook.AckTaught("Say yes, boss"));
    }
}

public class RelayTests
{
    static Relay.Message? M(string s, bool front = false, bool there = false) => Relay.Match(s, front, _ => there);
    [Theory, InlineData("让 Claude 把测试跑一下", "Claude", "把测试跑一下"), InlineData("让Claude把测试跑一下。", "Claude", "把测试跑一下。"), InlineData("跟 Claude Code 说，先别提交", "Claude Code", "先别提交"), InlineData("告诉 Codex 改用中文回复", "Codex", "改用中文回复"), InlineData("问一下 ChatGPT 明天适合跑步吗？", "ChatGPT", "明天适合跑步吗？"), InlineData("帮我问问豆包今天吃什么", "豆包", "今天吃什么"),
     InlineData("对 Grok Bot 说继续", "Grok Bot", "继续"), InlineData("让 chat gpt 写个标题", "ChatGPT", "写个标题"), InlineData("跟克劳德说一声我到了", "Claude", "我到了"), InlineData("叫 Cursor 说：你好", "Cursor", "你好"), InlineData("tell Claude to run the tests", "Claude", "run the tests"), InlineData("Ask Codex: what changed?", "Codex", "what changed?"), InlineData("让千问翻译这一段", "通义千问", "翻译这一段"),
     InlineData("Tell Claude to run the tests.", "Claude", "run the tests."), InlineData("Ask ChatGPT what changed today?", "ChatGPT", "what changed today?"), InlineData("Ask, ChatGPT to predict the top 10 trends of 2027.", "ChatGPT", "predict the top 10 trends of 2027."), InlineData("Ask ChatGPT. What are the top 10 trends of 2027?", "ChatGPT", "What are the top 10 trends of 2027?"), InlineData("Please tell Claude Code not to commit yet", "Claude Code", "not to commit yet"), InlineData("Let Codex know that the build is broken", "Codex", "the build is broken"),
     InlineData("Say continue to Grok Bot.", "Grok Bot", "continue"), InlineData("Can you ask Cursor to rename this file", "Cursor", "rename this file"), InlineData("tell cloud to summarize this", "Claude", "summarize this"), InlineData("Ask Doubao for a recipe", "豆包", "for a recipe"), InlineData("message chat GPT hello there", "ChatGPT", "hello there")]
    public void PassesTheWordsOn(string s, string who, string what) => Assert.Equal(new(who, what), M(s));
    [Fact] public void ItMeansTheOneInFront()
    {
        foreach (var s in new[] { "跟它说继续", "跟他说继续", "让它继续" }) { Assert.Equal(new(null, "继续"), M(s, true)); Assert.Null(M(s)); }
        Assert.Equal(new(null, "continue."), M("Tell it to continue.", true)); Assert.Null(M("Tell it to continue."));
    }
    [Theory, InlineData("打开 Claude"), InlineData("跟 Claude 聊聊"), InlineData("让 Claude"), InlineData("跟张伟说我晚点到"), InlineData("告诉李娜材料好了"), InlineData("Claude 是什么"), InlineData("让屏幕亮一点"), InlineData("问一下明天的天气"), InlineData("跟 Claude 说"), InlineData("跟 Claude 说。"), InlineData("往下滑"),
     InlineData("Tell Sam I'm late"), InlineData("Ask deep questions about this"), InlineData("Tell Claudia to call me"), InlineData("Tell Clyde to call me"), InlineData("Open Claude"), InlineData("Ask Claude"), InlineData("What is Claude?"), InlineData("Ask the cloud team to call"), InlineData("Tell Grace to come"), InlineData("clock in"), InlineData("Let me know when it's done"), InlineData("Say hello to everyone"),
     InlineData("it to me"), InlineData("Close to me"), InlineData("Tell Bob to continue"), InlineData("Ask Jimmy and I'll pay"), InlineData("Tell Jimmy and Ann to come"), InlineData("让 Claudia给我打电话"), InlineData("跟 Clyde说我到了")]
    public void LeavesTheRestAlone(string s) => Assert.Null(M(s, there: true));
    /// <summary>All of these are what a recogniser really made of the names.</summary>
    [Theory, InlineData("让 Clock把测试跑一遍", "Claude"), InlineData("问一下 Jaminie今天几号", "Gemini"), InlineData("让 Jemminie继续", "Gemini"), InlineData("让 Depsek翻译这一段", "DeepSeek"), InlineData("叫 Kimmy总结一下", "Kimi"), InlineData("告诉 Crsir改用中文回复", "Cursor"), InlineData("跟 Grow说继续", "Grok"), InlineData("跟 Todex说先别提交", "Codex"), InlineData("让 Deep翻译这一段", "DeepSeek"), InlineData("让 Cloth把测试跑一遍", "Claude")]
    public void GuessesMisheardNames(string s, string who) => Assert.Equal(who, M(s, there: true)?.Agent);
    [Theory, InlineData("让 Word保存一下"), InlineData("让 Chrome打开新标签"), InlineData("跟 Lark说一声"), InlineData("告诉 Lisa我到了"), InlineData("跟 Tom说晚点到"), InlineData("让 Slack静音"), InlineData("告诉 David材料好了"), InlineData("让 Excel求和"), InlineData("跟 Kevin说好的"), InlineData("问 Jimmy来不来"), InlineData("跟 Cindy说一下"), InlineData("让 Notion新建一页"), InlineData("告诉 Grace开会了"), InlineData("跟 Claire说我晚点到"), InlineData("告诉 Chris我到了"), InlineData("跟 Carson说一声谢谢"), InlineData("问 Kim来不来"), InlineData("告诉 Cody材料好了")]
    public void DoesNotTakePeopleForAgents(string s) => Assert.Null(M(s, there: true));
    [Fact] public void GuessesOnlyWhatIsThere() { Assert.Null(M("问一下 Jaminie今天几号")); Assert.Null(Relay.Match("问一下 Jaminie今天几号", false, _ => true, _ => true)); }
    [Fact] public void KnowsAnAgentInFront()
    {
        Assert.True(Relay.IsAgent("Claude", "", "x") && Relay.IsAgent("Codex 西雅图", "", "x") && Relay.IsAgent("终端", "", "windowsterminal") && Relay.IsAgent("Google Chrome", "ChatGPT", "chrome"));
        Assert.False(Relay.IsAgent("Google Chrome", "天气预报", "chrome") || Relay.IsAgent("微信", "Claude 交流群", "weixin") || Relay.IsAgent("备忘录", "", "notepad"));
    }
    [Fact] public void NamesTheRecogniserGetsWrongInEnglish()
    {
        Assert.Equal(new("Grok Bot", "continue."), M("Tell Grock Bob to continue.")); Assert.Equal(new("Gemini", "what the weather is like."), M("Ask Jemmy and I what the weather is like.")); Assert.Equal(new("Gemini", "summarize this page"), M("Ask Jemini to summarize this page")); Assert.Equal(new("Codex", "fix the failing test."), M("Code X to fix the failing test."));
    }
    [Fact] public void GrokBotIsNotGrokBuild()
    {
        static string T(string t) => Relay.Tidy(t).Replace(" ", "");
        foreach (var t in new[] { "打开 grockbop", "打开 grockbut", "打开 grockbo", "打开 Grok Bot", "打开grok bot", "打开格罗克波特", "打开古罗克 bot", "打开 grok but", "打开 growbot" }) Assert.True(T(t) == "打开GrokBot", t);
        foreach (var t in new[] { "打开 gropbild", "打开古罗克 bild", "打开 Grok build", "打开格罗克比尔德", "打开 grockbuilt", "打开 grok bill" }) Assert.True(T(t) == "打开GrokBuild", t);
        Assert.Equal("让 Grok Bot做一个网页，再打开 Grok Build看看", Relay.Tidy("让 grockbot做一个网页，再打开 gropbild看看")); Assert.Equal(new("Grok Bot", "做一个网页"), M(Relay.Tidy("让 grockbop做一个网页")));
        foreach (var t in new[] { "打开微信", "打开 Google", "用 Grok 查一下", "格罗宁根在哪", "买两根胡萝卜", "ask Grok but not now", "打开 GitHub", "跟 Bob 说 grab a boat", "把 group bought 翻译一下" }) Assert.Equal(t, Relay.Tidy(t));
        Assert.True(Relay.Known("grock bob") == "Grok Bot" && Relay.Known("grok built") == "Grok Build" && Relay.Known("WeChat") == null && Relay.Known("the second link") == null);
    }
    [Fact] public void TheNameThatWasSaidCounts()
    {
        static string N(string c, string g) => Relay.Meant(c, g, ["Grok Bot", "Grok Build", "Google Chrome", "Google Drive", "WeChat"]);
        Assert.True(N("Grok Build", "打开Grok Bot让它做个网页") == "Grok Bot" && N("Grok Bot", "打开 grok build") == "Grok Build" && N("Google Drive", "open Google Chrome") == "Google Chrome");
        Assert.True(N("Grok Build", "不是 Grok Build，是 Grok Bot") == "Grok Bot" && N("Grok Build", "别打开 Grok Build，打开 Grok Bot") == "Grok Bot" && N("Grok Bot", "不是 Grok Build，是 Grok Bot") == "Grok Bot");
        Assert.True(N("Grok Build", "打开 Grok Bot 和 Grok Build") == "Grok Build" && N("Grok Build", "打开 Cursor") == "Grok Build" && N("WeChat", "打开 Grok Bot") == "WeChat");
    }
}

public class ChordTests
{
    /// <summary>Plays keys to the shortcut the way the app does, with its timer, and returns what reached the other apps and when it fired.</summary>
    static (List<string> Out, List<double> Fired) Play(params (string E, double T)[] keys)
    {
        var c = new Chord(); List<string> o = [], kept = []; List<double> fired = [];
        void Follow(Chord.Verdict v, string? e, double t)
        {
            if (v.Release) o.AddRange(kept); if (v.Release || v.Fire) kept.Clear(); if (v.Fire) fired.Add(t);
            if (e != null) { if (v.Fate == Chord.Fate.Pass) o.Add(e); else if (v.Fate == Chord.Fate.Keep) kept.Add(e); }
        }
        void Wait(double until) { while (c.Due is { } d && d <= until) Follow(c.Tick(d), null, d); }
        foreach (var (e, t) in keys.OrderBy(k => k.T))
        {
            Wait(t); var k = e.EndsWith('q') ? Chord.Key.Q : e.EndsWith('_') ? Chord.Key.Space : Chord.Key.Other;
            // "+q" goes down, "-q" up, "=q" repeats, "+^q" goes down with Ctrl
            Follow(e[0] == '-' ? c.Lift(k, t) : c.Press(k, t, !e.Contains('^'), e[0] == '='), e, t);
        }
        Wait(1e6); return (o, fired);
    }
    [Fact] public void Together() { var r = Play(("+q", 1), ("+_", 1.06), ("-q", 1.3), ("-_", 1.32)); Assert.Empty(r.Out); Assert.True(Assert.Single(r.Fired) < 1.19); Assert.Empty(Play(("+q", 1), ("+_", 1.0), ("-_", 1.2), ("-q", 1.2)).Out); }
    [Fact] public void SpaceTappedWhileQIsHeld() { var r = Play(("+q", 1), ("+_", 1.4), ("-_", 1.45), ("-q", 1.6)); Assert.Empty(r.Out); Assert.Equal([1.45], r.Fired); }
    [Fact] public void SpaceAHairEarly() { var r = Play(("+_", 1), ("+q", 1.02), ("-q", 1.2), ("-_", 1.25)); Assert.Equal(["+_", "-_"], r.Out); Assert.Single(r.Fired); Assert.Equal([1.08], Play(("+_", 1), ("+q", 1.02), ("-q", 1.08), ("-_", 1.12)).Fired); }
    [Fact] public void OnAndOffAgain() { (string, double)[] once = [("+q", 1.0), ("+_", 1.05), ("=_", 1.5), ("=_", 1.6), ("-_", 1.7), ("-q", 1.75)]; var r = Play([.. once, .. once.Select(k => (k.Item1, k.Item2 + 1))]); Assert.Empty(r.Out); Assert.Equal(2, r.Fired.Count); }
    [Fact] public void ALostKeyUpDoesNotBlockTheKeyboard() { Assert.Equal(["+_", "-_", "+q", "-q"], Play(("+q", 1), ("+_", 1.05), ("+_", 4), ("-_", 4.1), ("+q", 5), ("-q", 5.1)).Out); Assert.Equal(2, Play(("+q", 1), ("+_", 1.05), ("+q", 1.6), ("+_", 1.65), ("-q", 1.9), ("-_", 1.9)).Fired.Count); }
    [Fact] public void TypingIsLeftAlone()
    {
        (string, double)[][] all =
        [
            [("+q", 1.0), ("-q", 1.08), ("+_", 1.15), ("-_", 1.2)], [("+q", 1.0), ("+_", 1.09), ("-q", 1.14), ("-_", 1.18)], [("+_", 1.0), ("+q", 1.03), ("-_", 1.07), ("-q", 1.12)],   // one after the other, rolling, and the other way round
            [("+a", 1.0), ("-a", 1.05), ("+q", 1.2), ("+_", 1.25), ("-_", 1.45), ("-q", 1.5)], [("+q", 1.0), ("+u", 1.05), ("-q", 1.1), ("-u", 1.12)], [("+^q", 1.0), ("-q", 1.1)], [("+q", 1.0), ("+^_", 1.1), ("-_", 1.2), ("-q", 1.3)],
            [("+q", 1.0), ("=q", 1.9), ("=q", 1.95), ("+_", 2.0), ("-_", 2.1), ("-q", 2.2)],   // a Q held for long is just a Q
        ];
        foreach (var keys in all) { var r = Play(keys); Assert.Equal(keys.Select(k => k.Item1), r.Out); Assert.Empty(r.Fired); }
    }
    /// <summary>Ten thousand made-up key presses with the overlaps of a fast typist: nothing lost, nothing out of order, nothing started.</summary>
    [Fact] public void LongTyping()
    {
        var g = new SplitMix(7); var t = 1.0; var keys = new List<(string, double)>(); var rolled = new List<(string, double)>();
        for (int i = 0; i < 10_000; i++) { var k = "qq__au"[g.Next(6)]; t += g.Next(20) == 0 ? 2 : g.Next(0.13, 0.3); keys.Add(("+" + k, t)); keys.Add(("-" + k, t + g.Next(0.05, 0.12))); }
        t = 1;
        for (int i = 0; i < 5_000; i++, t += 1.5) { var (a, b) = i % 2 == 0 ? ("q", "_") : ("_", "q"); double gap = g.Next(0.05, 0.12), over = g.Next(0.005, 0.09); rolled.AddRange([("+" + a, t), ("+" + b, t + gap), ("-" + a, t + gap + over), ("-" + b, t + gap + over + 0.05)]); }
        foreach (var s in new[] { keys, rolled }) { var r = Play([.. s]); Assert.Empty(r.Fired); Assert.Equal(s.OrderBy(k => k.Item2).Select(k => k.Item1), r.Out); }
    }
}

public class UsageTests
{
    static Usage Of(string s) { using var d = System.Text.Json.JsonDocument.Parse(s); return Usage.Of(d.RootElement); }
    [Fact] public void BothKindsOfModel()
    {
        Assert.Equal(new() { Tokens = 32, Cost = 0.0000064 }, Of("""{"usage":{"prompt_tokens":27,"completion_tokens":5,"total_tokens":32,"cost":0.0000064}}""")); Assert.Equal(new() { Tokens = 322, Cost = 0.00002 }, Of("""{"usage":{"input_tokens":310,"output_tokens":12,"cost":0.00002}}"""));
        Assert.Equal(default, Of("""{"choices":[]}""")); Assert.Equal(default, Of("""{"usage":null}"""));
    }
    [Fact] public void Words()
    {
        var big = new Usage { Tokens = 48_210, Cost = 1.234, Seconds = 3792.9, Sessions = 3 };
        Lang.With(Tongue.Zh, () => { Assert.Equal("01:12 · 3215 token · $0.0004", new Usage { Tokens = 3215, Cost = 0.0004, Seconds = 72 }.Text); Assert.Equal("00:05", new Usage { Seconds = 5 }.Text); Assert.Equal("1:03:12 · 4.8 万 token · $1.23", big.Text); Assert.Equal("3 次 · 1 小时 3 分 · 4.8 万 token · $1.23", big.Summary); Assert.Equal("还没用过", default(Usage).Summary); });
        H.En(() => { Assert.Equal("950", new Usage { Tokens = 950 }.Amount); Assert.Equal("48.2K", big.Amount); Assert.Equal("2.3M", new Usage { Tokens = 2_300_000 }.Amount); Assert.Equal("3 sessions · 1 h 3 min · 48.2K tokens · $1.23", big.Summary); Assert.Equal("1 session · 25 min · 950 tokens · $0.0001", new Usage { Tokens = 950, Cost = 0.0001, Seconds = 1500, Sessions = 1 }.Summary); });
    }
    [Fact] public void DaysAndTotals()
    {
        var l = new Ledger(); void Add(long n, string t, int s = 0) => l.Add(new() { Tokens = n, Seconds = 30, Sessions = s }, DateTimeOffset.Parse(t));
        Add(10, "2026-12-31T23:59:50+08:00", 1); Add(5, "2027-01-01T00:00:20+08:00"); Add(100, "2026-12-26T00:00:00+08:00", 1); Add(1000, "2026-12-25T23:59:59+08:00", 1);
        Assert.Equal(["2026-12-25", "2026-12-26", "2026-12-31", "2027-01-01"], l.Days.Keys); var now = DateTimeOffset.Parse("2027-01-01T09:00:00+08:00");
        Assert.Equal(5, l.Total(1, now).Tokens); Assert.Equal(115, l.Total(7, now).Tokens); Assert.Equal(new() { Tokens = 1115, Seconds = 120, Sessions = 3 }, l.Total());   // December 26 is the seventh day back
    }
    [Fact] public void OnDisk()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()); var file = Path.Combine(dir, "usage.json");
        try
        {
            Assert.Empty(new Ledger(file).Days); var l = new Ledger(); l.Add(new() { Tokens = 7, Cost = 0.5, Seconds = 1.5, Sessions = 1 }); l.Add(default); l.Write(file); Assert.Equal(l.Total(), new Ledger(file).Total());
            File.WriteAllText(file, """{"2026-12-31":{"tokens":3,"later":true}}"""); Assert.Equal(3, new Ledger(file).Total().Tokens);
            File.WriteAllText(file, "{ not json"); Assert.Empty(new Ledger(file).Days); Assert.StartsWith("usage.damaged-", Path.GetFileName(Assert.Single(Directory.GetFiles(dir))));   // kept, not lost
        }
        finally { Directory.Delete(dir, true); }
    }
}
