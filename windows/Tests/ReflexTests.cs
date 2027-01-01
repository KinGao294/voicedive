using VoiceDive;
using Xunit;
using static VoiceDive.Act;

namespace Tests;

static class H
{
    public static ScreenItem Item(string kind, string name, bool secure = false) => new(kind, name, new(10, 10, 50, 20), Secure: secure);
    public static Command? Cmd(string s, IReadOnlyList<WindowInfo>? w = null, Func<string, string?>? r = null) => Reflex.Match(s, w, r)?.Command;
    public static Command Do(Act a) => new Command.Do(a);
    public static void En(Action f) => Lang.With(Tongue.En, f);
}

public class ReflexTests
{
    [Fact] public void WholePhraseOnly()
    {
        Assert.Equal(H.Do(new Scroll(6)), H.Cmd("往下翻。")); Assert.Equal(H.Do(new Key(new("f5"))), H.Cmd("请帮我刷新一下"));
        Assert.Null(H.Cmd("我刚才说往下翻的时候它没动")); Assert.Equal(Command.Stop, H.Cmd("停")); Assert.Equal(Command.EndSession, H.Cmd("退下")); Assert.Null(H.Cmd(""));
    }
    [Fact] public void OpensKnownAppsAndWaitsForLongerSentences()
    {
        string? R(string n) => n == "设置" ? "系统设置" : null;
        Assert.Equal(H.Do(new OpenApp("系统设置")), H.Cmd("打开设置", r: R)); Assert.True(Reflex.Match("打开设置", null, R)!.Value.Settle > Reflex.Match("刷新")!.Value.Settle); Assert.Null(H.Cmd("打开设置里的蓝牙", r: R));
    }
    [Fact] public void SwitchesToOpenWindows() { var w = new WindowInfo("备忘录", "", 1, default); Assert.Equal(H.Do(new FocusWindow(w)), H.Cmd("切到备忘录", [w])); }
    [Theory, InlineData("深色模式", true), InlineData("天黑了，帮我换成深色模式。", true), InlineData("切换到深色模式吧", true), InlineData("Switch to dark mode, please.", true), InlineData("Please turn on dark mode", true), InlineData("换回来，用浅色模式", false), InlineData("switch to light mode", false), InlineData("关掉深色模式", false), InlineData("Switch back to light mode.", false)]
    public void Appearance(string s, bool dark) => Assert.Equal(H.Do(new Appearance(dark)), H.Cmd(s));
    [Theory, InlineData("深色模式是什么"), InlineData("不要打开深色模式"), InlineData("Don't turn on dark mode"), InlineData("写一段话介绍深色模式"), InlineData("What is dark mode"), InlineData("关掉"), InlineData("删了"), InlineData("发出去")]
    public void OtherSentencesAreNotCommands(string s) => Assert.Null(H.Cmd(s));
    [Theory, InlineData("往下滑", 6), InlineData("往下滑一下", 6), InlineData("网页往下滑", 6), InlineData("再往下滑一点", 2), InlineData("向下滑动", 6), InlineData("继续往下滑", 6), InlineData("鼠标往上滚", -6), InlineData("往上划一点", -2), InlineData("往下翻两页", 14), InlineData("滑到底", 200), InlineData("回到顶部", -200),
     InlineData("Scroll down.", 6), InlineData("Please scroll down a bit", 2), InlineData("scroll the page up", -6), InlineData("Keep scrolling down.", 6), InlineData("Scroll down two pages", 14), InlineData("scroll to the bottom", 200), InlineData("Go to the top.", -200), InlineData("Can you scroll down a little more?", 2), InlineData("go up", -6)]
    public void Scrolling(string s, int n) => Assert.Equal(H.Do(new Scroll(n)), H.Cmd(s));
    [Theory, InlineData("下一页"), InlineData("往下看看有没有价格"), InlineData("上海往下"), InlineData("把第二张往下拉到相册里"), InlineData("next page of results please open it"), InlineData("scroll down to the comments"), InlineData("move the file down"), InlineData("go up to the office"), InlineData("Is the market down?")]
    public void NotScrolling(string s) => Assert.False(H.Cmd(s) is Command.Do { Act: Scroll });
    [Fact] public void SpokenRepliesByVoice()
    {
        foreach (var t in new[] { "语音回复我", "用语音回复我", "你要用语音回复我", "打开语音回复", "语音回复要说话", "你怎么不说话", "你怎么没有语音回复我", "怎么没声音", "你说话", "Turn on spoken replies", "Talk to me.", "Why don't you speak?", "Why don’t you talk to me?" }) Assert.True(H.Cmd(t) == new Command.Voice(true), t);
        foreach (var t in new[] { "关闭语音回复", "把语音回复关掉", "不要语音回复", "只显示文字", "turn off spoken replies" }) Assert.True(H.Cmd(t) == new Command.Voice(false), t);
        foreach (var t in new[] { "用语音回复张伟", "别说话", "闭嘴", "他怎么不说话", "声音大一点", "打开声音设置", "talk to me about the weather", "tell Sam to speak to me" }) Assert.False(H.Cmd(t) is Command.Voice, t);
    }
    [Fact] public void PoliteRequestsAreNotQuestions()
    {
        foreach (var t in new[] { "能不能帮我打开微信", "你能帮我把音量调大吗", "可以帮我写首诗吗？", "帮我打开微信好吗", "把那几张图发给他", "帮我看看他说了什么", "打开第几集都行", "麻烦你搜一下附近有哪些咖啡店", "给张伟发消息说我几点到", "Can you open it?" }) Assert.False(Reflex.IsQuestion(t), t);
        foreach (var t in new[] { "他说了什么？", "现在几点了", "你能听到我说话吗", "这个多少钱", "为什么打不开", "帮我发了吗", "写什么好呢", "打开了没有", "What did he say?", "你是谁" }) Assert.True(Reflex.IsQuestion(t), t);
    }
    [Fact] public void Outcomes()
    {
        Assert.Equal("微信打开了", new OpenApp("微信").Outcome); Assert.Equal("写好了", new Act.Type("诗").Outcome); Assert.Equal("换成深色了", new Appearance(true).Outcome); Assert.Null(new Scroll(6).Outcome); Assert.Null(new Key(new("c", "ctrl")).Outcome);
        H.En(() => Assert.Equal("Notes is open", new OpenApp("Notes").Outcome));
    }
    [Fact] public void Fillers() { Assert.True(Reflex.IsFiller("嗯。") && Reflex.IsFiller("呃") && !Reflex.IsFiller("嗯打开微信") && !Reflex.IsFiller("好的")); Assert.True(Reflex.IsFiller("Um,") && Reflex.IsFiller("you know") && !Reflex.IsFiller("open it")); }
    [Fact] public void EnglishPhrases()
    {
        foreach (var (s, c) in new[] { ("Stop!", Command.Stop), ("Hold on.", Command.Stop), ("Never mind.", Command.Cancel), ("Don’t.", Command.Cancel), ("That's all.", Command.EndSession), ("Bye!", Command.EndSession), ("Go ahead.", Command.Confirm), ("Keep going", Command.Resume), ("Do it again.", Command.Again), ("Stop listening.", Command.Mute) }) Assert.True(H.Cmd(s) == c, s);
        Assert.Equal(H.Do(new Key(new("f5"))), H.Cmd("Could you refresh the page, please?"));
    }
    [Fact] public void OpensAppsInEnglish()
    {
        string? R(string n) => n switch { "notes" => "Notes", "grokbot" => "Grok Bot", "systemsettings" => "System Settings", _ => null }; var w = new WindowInfo("Edge", "", 1, default);
        foreach (var (s, a) in new[] { ("Open Notes.", "Notes"), ("open the notes app", "Notes"), ("Launch Grok Bot", "Grok Bot"), ("Can you open System Settings?", "System Settings") }) Assert.True(H.Cmd(s, r: R) == H.Do(new OpenApp(a)), s);
        foreach (var s in new[] { "switch to Edge", "Go back to Edge.", "go to the Edge window" }) Assert.True(H.Cmd(s, [w], R) == H.Do(new FocusWindow(w)), s);
        foreach (var s in new[] { "open the second link", "open notes and write milk", "start recording" }) Assert.True(H.Cmd(s, [w], R) == null, s);
    }
    [Fact] public void KeyNames()
    {
        Assert.Equal(new KeyCombo("z", "ctrl", "shift"), KeyCombo.Parse("Cmd+Shift+Z")); Assert.Equal(new KeyCombo("return"), KeyCombo.Parse("enter")); Assert.Equal(new KeyCombo("r", "win"), KeyCombo.Parse("win+r")); Assert.Equal("alt+left", Act.Back.ToString()); Assert.Null(KeyCombo.Parse(" "));
    }
    [Fact] public void FollowsThePc() => Assert.True(Lang.Of("zh-CN") == Tongue.Zh && Lang.Of("zh-Hant-TW") == Tongue.Zh && Lang.Of("en-GB") == Tongue.En && Lang.Of("fr-FR") == Tongue.En && Lang.Of(null) == Tongue.En);
}

public class GateTests
{
    static Gate.Way Click(string n) => Gate.Check(new Click(H.Item("按钮", n)), "x").Way;
    [Theory, InlineData("发送"), InlineData("删除"), InlineData("立即购买"), InlineData("确认付款"), InlineData("移到回收站"), InlineData("提交订单"), InlineData("Send"), InlineData("Delete"), InlineData("Place Order"), InlineData("Pay now"), InlineData("放弃所有更改"), InlineData("视频通话"), InlineData("Log out"), InlineData("Discard changes"), InlineData("清空回收站"), InlineData("Empty Recycle Bin")]
    public void RiskyButtonsAsk(string n) => Assert.Equal(new(Gate.Way.Confirm, "点按钮 " + n), Gate.Check(new Click(H.Item("按钮", n)), "x"));
    [Theory, InlineData("取消"), InlineData("设置"), InlineData("下一页"), InlineData("Posts"), InlineData("Information"), InlineData("搜索"), InlineData("撤销"), InlineData("Cancel"), InlineData("发送文件")]
    public void OrdinaryButtonsDoNot(string n) => Assert.Equal(Gate.Way.Allow, Click(n));
    [Fact] public void SecretsAreOffLimits()
    {
        Assert.Equal(Gate.Way.Deny, Gate.Check(new Click(H.Item("输入框", "密码", true)), "x").Way); Assert.Equal(Gate.Way.Deny, Gate.Check(new Act.Type("hi"), "x", focusSecure: true).Way);
        foreach (var id in new[] { "1password", "credentialuibroker", "consent", "bitwarden" }) Assert.Equal(Gate.Way.Deny, Gate.Check(new Scroll(1), id).Way);
    }
    [Fact] public void KeysThatNeedTheUsersWord()
    {
        var ret = new Key(new("return")); Assert.Equal(Gate.Way.Confirm, Gate.Check(ret, "x", justTyped: true).Way); Assert.Equal(Gate.Way.Allow, Gate.Check(ret, "x", justTyped: true, userSaidIt: true).Way);
        foreach (var k in new[] { "ctrl+w", "alt+f4", "delete", "win+r", "win+l" }) Assert.Equal(Gate.Way.Confirm, Gate.Check(new Key(KeyCombo.Parse(k)!), "x").Way);
        foreach (var k in new[] { "ctrl+s", "alt+left", "win+d", "f5", "tab" }) Assert.Equal(Gate.Way.Allow, Gate.Check(new Key(KeyCombo.Parse(k)!), "x").Way);
        Assert.Equal(Gate.Way.Confirm, Gate.Check(new Act.Type("dir\n"), "windowsterminal").Way);
    }
    [Fact] public void DirectModeDoesWhatWasSaidAndNothingMore()
    {
        Act del = new Click(H.Item("按钮", "删除")), send = new Click(H.Item("按钮", "发送")), ok = new Click(H.Item("按钮", "确定")), ret = new Key(new("return"));
        static Gate.Way D(Act a, string g, string id = "x") => Gate.Direct(a, g, id).Way;
        Assert.Equal(Gate.Way.Allow, D(del, "把它删了")); Assert.Equal(Gate.Way.Allow, D(send, "跟李娜说我到了，发出去")); Assert.Equal(Gate.Way.Deny, D(del, "看看这封邮件")); Assert.Equal(Gate.Way.Allow, D(ret, "搜一下天气", "chrome"));
        foreach (var vague in new[] { "可以", "继续", "快点", "这个东西真难用" }) { Assert.Equal(Gate.Way.Deny, D(send, vague)); Assert.Equal(Gate.Way.Deny, D(ok, vague)); }
        Assert.Equal(Gate.Way.Allow, D(new Click(H.Item("会话", "张伟")), "打开张伟的聊天")); Assert.Equal(Gate.Way.Deny, D(ret, "写一句我晚点到", "weixin"));
    }
    [Fact] public void OnlyWhatWasAskedForInEnglish()
    {
        var send = new Click(H.Item("按钮", "Send"));
        foreach (var g in new[] { "Reply that I'm late and send it", "Text Sam I'm on my way", "Tell Sam I'm late", "Open Mail and email Sam the notes", "Can you call Sam?", "Let Sam know I'm late", "Please order it" }) Assert.True(Gate.Direct(send, g, "x").Way == Gate.Way.Allow, g);
        foreach (var g in new[] { "Open display settings", "Show the reordered list", "Read the postscript", "I recall this one", "Looks great", "Show me this email", "Read the last message", "Open the text file", "Tell me what the post says", "Let me see the order", "Go to the commit list" }) Assert.True(Gate.Direct(send, g, "x").Way == Gate.Way.Deny, g);
    }
    [Fact] public void OnlyWebAddresses()
    {
        foreach (var u in new[] { "https://example.com", "mailto:a@b.example?subject=s", "lark://applink.feishu.cn/client/calendar/event/create?startTime=1", Page.CalendarFile }) Assert.True(Gate.Check(new OpenUrl(u), "x").Way == Gate.Way.Allow, u);
        foreach (var u in new[] { "lark://applink.feishu.cn/client/chat/open?openId=x", "ssh://host", "ms-settings:x", "file:///c:/windows/system32/cmd.exe", @"c:\windows\system32\cmd.exe", "javascript:alert(1)", "search-ms:query=x" }) Assert.True(Gate.Check(new OpenUrl(u), "x").Way == Gate.Way.Deny, u);
    }
}

public class RedPacketTests
{
    static ScreenItem At(string name, int y, int x = 400) => new("文字", name, new(x, y, 80, 16), Source.Text);
    [Theory, InlineData("抢红包"), InlineData("快抢红包！"), InlineData("帮我抢一下红包"), InlineData("打开红包"), InlineData("领一下红包"), InlineData("把红包领了"), InlineData("拆开这个红包"), InlineData("抢群里的红包")] public void Asked(string s) => Assert.True(RedPacket.IsAsked(s));
    [Theory, InlineData("发红包"), InlineData("给张伟发个红包"), InlineData("红包是谁发的"), InlineData("打开微信"), InlineData("有人发红包就告诉我"), InlineData("不要抢红包")] public void NotAsked(string s) => Assert.False(RedPacket.IsAsked(s));
    [Fact] public void TakesTheNewestUnopenedOne()
    {
        ScreenItem[] old = [At("恭喜发财，大吉大利", 100), At("微信红包", 140)], opened = [At("恭喜发财，大吉大利", 300), At("已领取", 320), At("微信红包", 344)];
        Assert.Equal(140, RedPacket.Newest([.. old, .. opened])?.Frame.Y); Assert.Null(RedPacket.Newest(opened)); Assert.Equal(500, RedPacket.Newest([.. old, At("微信红包", 500)])?.Frame.Y); Assert.Null(RedPacket.Newest([At("微信红包封面上线了", 100)]));
    }
    [Fact] public void ReadsWhatHappened()
    {
        Assert.Equal(90, RedPacket.Chat([At("[微信红包]恭喜发财", 200), At("张伟：[微信红包]恭喜发财", 90)])?.Frame.Y); Assert.Equal("8.88", RedPacket.Amount([At("恭喜发财，大吉大利", 1), At("8.88元", 2)])); Assert.Null(RedPacket.Amount([At("12:30", 1), At("3个红包共10.00元", 2)]));
        Assert.Equal("開", RedPacket.Button([At("张伟的红包", 1), At("開", 2)])?.Name); Assert.NotNull(RedPacket.Refusal([At("手慢了，红包派完了", 1)]));
    }
}
