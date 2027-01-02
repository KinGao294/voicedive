using VoiceDive;
using Xunit;
using static VoiceDive.Act;

namespace Tests;

/// <summary>Faults that people reported, so that they stay away.</summary>
public sealed class ClosingTests : IDisposable
{
    static readonly WindowInfo wechat = new("微信", "今天的新闻", 7, default, "weixin"), chrome = new("Google Chrome", "", 8, default, "chrome");
    static Command? Said(string s) => H.Cmd(s, [wechat, chrome], n => n switch { "微信" => "微信", "chrome" or "谷歌浏览器" => "Google Chrome", "蓝牙" => "蓝牙文件传送", "记事本" => "记事本", "notepad" => "Notepad", _ => null });

    [Theory, InlineData("关闭这个公众号文章。"), InlineData("关闭公众号文章"), InlineData("关掉这篇文章"), InlineData("把这篇文章关了"), InlineData("关闭网页"), InlineData("关闭当前标签页"), InlineData("帮我把这个网页关掉吧"), InlineData("关一下这个标签页"), InlineData("关闭这个文档"), InlineData("把当前页面关闭"), InlineData("Close this tab."), InlineData("Please close the page"), InlineData("close the article"), InlineData("close the browser tab")]
    public void Pages(string s) => Assert.Equal(H.Do(new ClosePage()), Said(s));
    [Theory, InlineData("关闭窗口"), InlineData("把这个窗口关了"), InlineData("关掉当前窗口"), InlineData("close the window"), InlineData("Close this window, please.")]
    public void Windows(string s) => Assert.Equal(H.Do(new CloseWindow()), Said(s));
    [Fact] public void AppsByName()
    {
        foreach (var s in new[] { "关闭微信", "把微信关了", "关掉微信的窗口" }) Assert.Equal(H.Do(new CloseWindow(wechat)), Said(s));
        foreach (var s in new[] { "关掉谷歌浏览器", "close Chrome" }) Assert.Equal(H.Do(new CloseWindow(chrome)), Said(s));
        Assert.Equal(H.Do(new Quit("微信")), Said("退出微信")); Assert.Equal(H.Do(new Quit("记事本")), Said("把记事本退出")); Assert.Equal(H.Do(new Quit("Notepad")), Said("Quit Notepad"));
    }
    /// <summary>These need a look at the screen, mean something else, or ask for the opposite.</summary>
    [Theory, InlineData("关掉"), InlineData("关掉它"), InlineData("关闭弹窗"), InlineData("关掉蓝牙"), InlineData("关闭所有标签页"), InlineData("关闭其他窗口"), InlineData("关闭记事本"), InlineData("关注这个公众号"), InlineData("关于这篇文章"), InlineData("不要关闭这个网页"), InlineData("关闭这个网页上的广告"), InlineData("退出登录"), InlineData("退出这个群"), InlineData("关机"), InlineData("close it"), InlineData("close friends"), InlineData("don't close this tab")]
    public void LeftToTheModel(string s) => Assert.False(Said(s) is Command.Do { Act.Closes: true }, s);
    [Fact] public void OlderPhrasesStay()
    {
        Assert.Equal(H.Do(new Appearance(false)), Said("关掉深色模式")); Assert.Equal(new Command.Voice(false), Said("关闭语音回复")); Assert.Equal(H.Do(new Key(new("f11"))), Said("退出全屏")); Assert.Equal(H.Do(new Key(new("escape"))), Said("退出弹窗")); Assert.Equal(Command.EndSession, Said("退下"));
    }

    /// <summary>Without it the model pressed Escape or went back, and reported that the article was closed.</summary>
    [Fact] public void TheModelIsOfferedToClose()
    {
        var s = new ScreenState { App = "微信", Id = "weixin", Windows = [wechat] }; List<Act> Offered(string g) => [.. Candidates.Build(g, s).Where(a => a.Closes)];
        Assert.Equal([new ClosePage(), new Quit("微信")], Offered("把微信里打开的这篇文章关了")); Assert.Equal([new ClosePage()], Offered("关掉它")); Assert.Equal([new ClosePage()], Offered("close it")); Assert.Equal([new ClosePage(), new CloseWindow()], Offered("窗口帮我关一下"));
        foreach (var g in new[] { "往下看看", "关注这个公众号", "别关这个网页", "打开张伟的聊天", "is it closed" }) Assert.Empty(Offered(g));
    }
    [Fact] public void OnlyOnTheUsersWord()
    {
        Act w = new Key(new("w", "ctrl")), q = new Key(new("q", "ctrl")), f = new Key(new("f4", "alt"));
        foreach (var a in new[] { w, q, f, new ClosePage(), new CloseWindow(), new Quit("微信") }) { Assert.Equal(Gate.Way.Confirm, Gate.Check(a, "x").Way); Assert.Equal(Gate.Way.Deny, Gate.Direct(a, "看看这篇文章讲什么", "x").Way); Assert.Equal(Gate.Way.Allow, Gate.Check(a, "x", userSaidIt: true).Way); }
        Assert.Equal(Gate.Way.Allow, Gate.Direct(w, "关掉它", "x").Way); Assert.Equal(Gate.Way.Allow, Gate.Direct(new ClosePage(), "Close it", "x").Way); Assert.Equal(Gate.Way.Allow, Gate.Direct(f, "关掉这个软件", "x").Way);
        Assert.Equal(Gate.Way.Deny, Gate.Direct(f, "关掉这个网页", "x").Way);   // that would be the whole browser
        Assert.Equal(Gate.Way.Deny, Gate.Direct(new Click(H.Item("按钮", "删除")), "关掉它", "x").Way);   // "close it" is no yes to what a window asks back
    }

    // What really happens after the key was pressed decides what is said.
    readonly Mock mock = new(); public void Dispose() => mock.Dispose();
    (List<Act> Acts, string Said) Try(string sentence, string id, Action<Stage, Act> then, Action<Stage>? first = null)
    {
        List<Act> acts = []; List<string> said = []; Log.Aloud = false;
        Lang.With(Tongue.Zh, () => Loop.Run(async () =>
        {
            var stage = new Stage { Dry = false }; stage.Pretend(new() { App = id, Id = id, Title = "一篇文章", Windows = [new(id, "一篇文章", 7, new(0, 0, 900, 700), id, Handle: 70), new("Google Chrome", "别的", 8, new(0, 0, 900, 700), "other", Handle: 80)] }); stage.Changed = 0; first?.Invoke(stage);
            var agent = new Agent(stage, new Brain(null, mock.At), new Settings(), null, null, () => throw new InvalidOperationException()); agent.Memory.Pretend(""); agent.Mouth.OnSay = said.Add; stage.Did = a => { acts.Add(a); then(stage, a); };
            agent.Spoken(sentence); var c = Clock.Now; while (agent.Busy && Clock.Now - c < 9) await Task.Delay(5); return 0;
        }));
        return (acts, said[^1]);
    }
    static void Gone(Stage s) => s.Pretend(s.State with { Windows = [.. s.State.Windows.Skip(1)] });
    static void Titled(Stage s, string t) => s.Pretend(s.State with { Windows = [s.State.Windows[0] with { Title = t }, .. s.State.Windows.Skip(1)] });
    [Fact] public void ClosedMeansGone()
    {
        Assert.Equal("关掉了", Try("关闭这个公众号文章", "weixin", (s, a) => Gone(s)).Said); Assert.Equal("关掉了", Try("关闭标签页", "chrome", (s, a) => Titled(s, "下一页")).Said);
        var (acts, said) = Try("关闭标签页", "chrome", (_, _) => { }); Assert.Equal([new ClosePage()], acts); Assert.Equal("没关掉，你看一眼", said);   // never the whole browser in place of a tab
        Assert.Equal("它在问你话，你看一眼", Try("关闭这个文档", "winword", (s, a) => s.Pretend(s.State with { Windows = [new("winword", "要保存吗", 7, default, "winword", Handle: 71), .. s.State.Windows] })).Said);
        // Two tabs with the same title: the number of tabs tells, or the picture.
        static ScreenItem Tab(int i) => new("标签", "同名网页" + i, new(i * 50, 5, 40, 20)); static void Tabs(Stage s, int n) => s.Pretend(s.State with { Items = [.. Enumerable.Range(0, n).Select(Tab)] });
        Assert.Equal("关掉了", Try("关闭标签页", "chrome", (s, a) => Tabs(s, 2), s => Tabs(s, 3)).Said); Assert.Equal("没关掉，你看一眼", Try("关闭标签页", "chrome", (s, a) => Tabs(s, 3), s => Tabs(s, 3)).Said); Assert.Equal("关掉了", Try("关闭标签页", "chrome", (s, a) => s.Changed = 0.9).Said);
        Assert.Equal("没关掉，你看一眼", Try("关闭窗口", "weixin", (_, _) => { }).Said);
    }
    [Fact] public void AWindowWithoutTabsIsThePage()
    {
        var (acts, said) = Try("关闭这个公众号文章", "weixin", (s, a) => { if (a is CloseWindow) Gone(s); }); Assert.Equal(2, acts.Count); Assert.IsType<ClosePage>(acts[0]); Assert.Equal(70, Assert.IsType<CloseWindow>(acts[1]).Window!.Handle); Assert.Equal("关掉了", said);
    }
    [Fact] public void AnAppIsClosedWhenItsWindowsAre()
    {
        Assert.Equal("微信关掉了", Try("退出微信", "weixin", (s, a) => Gone(s)).Said); var (acts, said) = Try("退出飞书", "weixin", (_, _) => { }); Assert.Empty(acts); Assert.Equal("飞书本来就没开", said);
    }
}

public class SeeingTests
{
    static readonly Rect window = new(0, 0, 1500, 960);
    static List<ScreenItem> Row(string kind, int n, double y, string name) => [.. Enumerable.Range(0, n).Select(i => new ScreenItem(kind, name + i, new(20 + i * 1400.0 / n, y, 30, 20)))];
    /// <summary>Thirty tabs and a row of bookmarks are many buttons, and not one of them says what is on the page.</summary>
    [Fact] public void ABrowserWithManyTabsStillHasItsPageRead()
    {
        List<ScreenItem> top = [.. Row("标签", 30, 15, "网页"), .. Row("按钮", 12, 80, "书签")]; Assert.True(Seeing.NeedsReading(top, window));
        Assert.True(Seeing.NeedsReading([.. top.Select(i => i with { Frame = i.Frame with { X = i.Frame.X + 1700, Y = i.Frame.Y + 300 } })], new(1700, 300, 1500, 960)));
        Assert.False(Seeing.NeedsReading([.. top, .. Enumerable.Range(0, 12).Select(i => new ScreenItem("文字", "段落" + i, new(400, 320 + i * 40, 700, 30)))], window)); Assert.True(Seeing.NeedsReading(Row("按钮", 5, 500, "大"), window));
    }
    [Fact] public void AHundredTabsDoNotPushThePageOut()
    {
        var tabs = Row("标签", 100, 15, "一个标题相当长的网页，讲的是别的事情，编号是"); List<ScreenItem> page = [.. Enumerable.Range(0, 60).Select(i => new ScreenItem("文字", $"正文的第{i}行，说的是这一页真正的内容", new(300, 200, 700, 20), Source.Text))];
        Lang.With(Tongue.Zh, () =>
        {
            var w = Seeing.Words([.. tabs, .. page], 2000); Assert.True(w.Count(x => x.Contains("正文")) >= 40); Assert.Equal(tabs[0].Label, w[0]); Assert.True(w.Sum(x => x.Length + 1) < 2100);
            Assert.Equal(160, Seeing.Words([.. tabs, .. page], 100_000).Count); Assert.Equal(60, Seeing.Words([.. page, .. page], 100_000).Count);
            Assert.Equal(3, Seeing.Words([.. tabs.Take(3), .. page], 900).Count(x => x.Contains("标题")));   // what one side does not need, the other gets
        });
    }
}
