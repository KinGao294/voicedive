namespace VoiceDive;

/// <summary>A PC that is only made up: nothing here touches a window, the mouse or the keyboard.</summary>
public sealed class Stage : IPlatform, IEyes, IHands, IVoice, IKeys, IMicrophone
{
    public IEyes Eyes => this; public IHands Hands => this; public IMicrophone Microphone { get; init; } = null!; public IVoice Voice => this; public IKeys Keys => this; public AppIndex Apps { get; }
    public Stage() { Microphone = this; Apps = new([.. Installed.Select(a => new AppEntry(a.Item1, a.Item2, a.Item2 + ".exe"))], new("Google Chrome", "chrome", "chrome.exe")); }
    static readonly (string, string)[] Installed =
    [
        ("微信", "weixin"), ("WhatsApp", "whatsapp"), ("Google Chrome", "chrome"), ("Microsoft Edge", "msedge"), ("记事本", "notepad"), ("飞书", "feishu"), ("设置", "systemsettings"), ("文件资源管理器", "explorer"), ("计算器", "calculatorapp"), ("日历", "calendar"), ("画图", "mspaint"), ("终端", "windowsterminal"),
        ("Claude", "claude"), ("ChatGPT", "chatgpt"), ("Codex", "codex"), ("Cursor", "cursor"), ("Grok Bot", "grok bot"), ("Orca", "orca"), ("Visual Studio Code", "code"), ("QQ音乐", "qqmusic"), ("Outlook", "olk"),
    ];
    public bool Opens(string scheme) => false;
    public void Show(string file) => Did?.Invoke(new Act.OpenApp(file));

    public ScreenState State { get; private set; } = new(); public bool Watching { get; private set; }
    public Task Start() { Watching = true; return Task.CompletedTask; }
    void IEyes.Stop() => Watching = false;
    public void Pretend(ScreenState s) => State = s with { Version = State.Version + 1 };
    public void Refresh(double after) { }
    public void Mark() { }
    /// <summary>How much of an area seems to have moved.</summary>
    public double Changed = 1;
    public double Moved(Rect area) => Changed;
    public double Repainted(Rect area) => Changed;
    public Task<Focus> Focus() => Task.FromResult(new Focus());
    public Task<(byte[] Jpeg, Rect Area)?> Picture() => Task.FromResult<(byte[], Rect)?>(null);
    public Task<List<(Pt At, Rect Area)>> ScrollSpots(WindowInfo w, Pt? keep) => Task.FromResult<List<(Pt, Rect)>>([(w.Frame.Center, w.Frame)]);
    public WindowInfo? Front() => State.Front;
    public WindowInfo? WindowOf(AppEntry a) => State.Windows.FirstOrDefault(w => w.Id == a.Id);
    public Dictionary<nint, string> Siblings(WindowInfo w) => State.Windows.Where(x => x.Id == w.Id).ToDictionary(x => x.Handle, x => x.Title);

    public Action<Act>? Did; int epoch;
    public bool Dry { get; set; } = true; public int Current => epoch; public void Stop() => epoch++;
    public Task<bool> Perform(Act a, int e) { if (e != epoch) return Task.FromResult(false); Did?.Invoke(a); return Task.FromResult(true); }
    public Task<bool> Scroll(int n, Pt at, double page, int e) => Perform(new Act.Scroll(n), e);
    public Pt? Pointer => null; public Pt? Put => null;

    public void Speak(string text, bool chinese) { } void IVoice.Stop() { } public bool Speaking => false; public double QuietSince => 0;
    public string? Key; public string? Read() => Key; public bool Write(string key) { Key = key; return true; }
    public void Start(Action<float[]> frame) { } void IMicrophone.Stop() { }

    /// <summary>A chat with names beside it, as in the rehearsals of the Mac version.</summary>
    public static ScreenState Chat()
    {
        var app = Lang.Zh ? "微信" : "WhatsApp"; var frame = new Rect(0, 0, 900, 700);
        (string, string)[] names = Lang.Zh ? [("标签", "通讯录"), ("标签", "收藏"), ("标签", "朋友圈"), ("搜索框", "搜索"), ("会话", "张伟"), ("会话", "产品讨论群"), ("会话", "李娜"), ("文字", "张伟：周五的评审改到下午三点了"), ("文字", "张伟：你那边材料好了吗"), ("输入框", "消息输入框"), ("按钮", "表情"), ("按钮", "发送文件"), ("按钮", "截图"), ("按钮", "视频通话"), ("按钮", "发送"), ("按钮", "聊天信息"), ("文字", "恭喜发财，大吉大利"), ("文字", "微信红包")]
            : [("标签", "Chats"), ("标签", "Calls"), ("标签", "Settings"), ("搜索框", "Search"), ("会话", "Sam Lee"), ("会话", "Product team"), ("会话", "Mia"), ("文字", "Sam: Friday’s review moved to 3 pm"), ("文字", "Sam: Is your part ready?"), ("输入框", "Type a message"), ("按钮", "Emoji"), ("按钮", "Attach"), ("按钮", "Video call"), ("按钮", "Send"), ("按钮", "Chat info")];
        return new()
        {
            App = app, Id = Lang.Zh ? "weixin" : "whatsapp", Title = app, Windows = [new(app, "", 1, frame, Lang.Zh ? "weixin" : "whatsapp"), new("Google Chrome", "", 2, frame, "chrome")],
            Items = [.. names.Select((n, i) => new ScreenItem(n.Item1, n.Item2, new(20, 20 + i * 40, 160, 30)))],
        };
    }
    /// <summary>What the made-up screen shows after this was done.</summary>
    public void Follow(Act a)
    {
        var n = State; var items = n.Items.ToList();
        if (a is Act.OpenApp o) { var id = Apps.Find(o.Name)?.Id ?? ""; n = n with { App = o.Name, Title = o.Name, Id = id, Windows = [new(o.Name, o.Name, 9, new(0, 0, 900, 700), id), .. n.Windows] }; items = [new("按钮", Lang.Zh ? "新建标签页" : "New tab", new(20, 20, 60, 24))]; }
        else if (a is Act.Type t) items.Add(new("输入框", "内容：" + t.Text, new(20, 700, 300, 30)));
        else if (a is Act.Key { Combo.Key: "return" } && items.FindLastIndex(x => x.Name.StartsWith("内容：", StringComparison.Ordinal)) is >= 0 and var i) items[i] = items[i] with { Kind = "文字", Name = "我：" + items[i].Name[3..] };
        else if (a is Act.Click { Item.Name: "微信红包" }) items = [new("文字", "开", new(400, 400, 40, 40))];   // a made-up red packet
        else if (a is Act.Click { Item.Name: "开" }) items = [new("文字", "8.88元", new(400, 300, 80, 40))];
        Pretend(n with { Items = items });
    }
}
