using System.Text.RegularExpressions;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>Local safety rules. Model risk scores may add a confirmation, never remove one. Programs go by their file name in small letters.</summary>
public static class Gate
{
    public enum Way { Allow, Confirm, Deny }
    public readonly record struct Verdict(Way Way, string Text = "");
    static readonly Verdict Allow = new(Way.Allow);
    static Verdict Deny(string s) => new(Way.Deny, s);
    static Verdict Ask(string s) => new(Way.Confirm, s);

    public static readonly HashSet<string> Hidden = ["1password", "bitwarden", "keepass", "keepassxc", "dashlane", "lastpass", "enpass", "keeperpasswordmanager", "nordpass", "protonpass", "credentialuibroker", "consent", "logonui", "lockapp", "credwiz"];
    public static readonly HashSet<string> Terminals = ["windowsterminal", "cmd", "powershell", "pwsh", "conhost", "openconsole", "wezterm-gui", "alacritty", "warp", "tabby", "mintty", "hyper", "wsl", "ubuntu", "kitty", "putty", "mobaxterm", "ghostty"];
    public static readonly HashSet<string> Chats = ["wechat", "weixin", "qq", "feishu", "lark", "dingtalk", "wxwork", "slack", "telegram", "discord", "whatsapp", "whatsapp.root", "ms-teams", "teams", "line", "signal"];
    static readonly string[] risky =
    [
        "发送", "发出", "发布", "发表", "提交", "删除", "移除", "移到废纸篓", "移到回收站", "清空", "清除", "抹掉", "放弃", "丢弃", "还原", "重置", "付款", "支付", "购买", "下单", "结算", "转账", "充值", "订阅",
        "拨打", "语音通话", "视频通话", "退出登录", "注销", "卸载", "格式化", "授权", "同意并", "推送", "同步更改", "关机", "重新启动", "接受邀请", "群发",
        "send", "post", "publish", "submit", "delete", "remove", "trash", "recycle", "erase", "discard", "reset", "pay", "purchase", "buy", "checkout", "place order", "transfer",
        "subscribe", "call", "sign out", "log out", "uninstall", "format", "authorize", "push", "commit", "merge", "shut down", "restart", "empty",
    ];
    static readonly string[] harmless = ["取消", "撤销", "发送文件", "已发送", "通话记录", "cancel", "undo", "posts", "callback", "formatting", "information"];

    public static bool IsRisky(string name)
    {
        var n = name.Low();
        foreach (var h in harmless) n = n.Replace(h, " ");
        return risky.Any(w => w[0].IsAscii() ? Regex.IsMatch(n, $@"\b{Regex.Escape(w)}\b") : n.Contains(w, StringComparison.Ordinal));
    }

    static readonly string[] intents = ["发", "回复", "回他", "回她", "回一句", "回个", "回条", "通知", "传给", "结账", "告诉", "删", "扔", "清", "移除", "卸载", "买", "付", "下单", "支付", "转账", "提交", "推送", "打电话", "打个", "拨", "通话", "视频", "语音", "退出", "注销", "关机", "重启", "重置", "放弃", "订阅", "授权", "同意", "执行", "运行", "跑", "确认", "确定"];
    static readonly string[] intentsEnglish = ["send", "sends", "sending", "delete", "remove", "erase", "buy", "purchase", "pay", "check out", "submit", "publish", "log out", "sign out", "quit", "shut down", "restart", "reboot", "discard", "execute", "confirm", "accept", "approve", "authorize", "subscribe", "unsubscribe", "uninstall"];
    /// <summary>Words that are things as often as deeds: "email Sam" asks for something, "show me this email" does not. They count where a sentence has its verb.</summary>
    const string verbs = @"(?:^|[,.;:!?]\s*|\b(?:and|then|please|just|now|also|you|you to|want to|need to|have to|remember to)\s+)(?:reply|respond|answer|text|message|email|e-mail|dm|say|tell(?!\s+me)|let(?!\s+me|\s+us|['’]s)|forward|share|trash|clear|empty|order|transfer|post|push|commit|merge|call|dial|ring|facetime|reset|run|agree|allow|book|format|cancel)\b";
    /// <summary>Whether the user's own words ask for something of consequence.</summary>
    public static bool Asked(string goal) { var g = goal.Low(); return !g.IsEastAsian() ? g.Says(intentsEnglish) || Regex.IsMatch(g, verbs) : IsRisky(g) || g.HasAny(intents) || g.Says(intentsEnglish); }

    /// <summary>"Click Format" asks for that very thing, whatever it is called.</summary>
    static bool Named(string goal, string name)
    {
        var m = Regex.Match(goal.Low(), @"\b(?:click|press|tap|hit|choose|select|pick)\s+(?:on\s+)?(?:the\s+)?(.+?)(?:\s+(?:button|menu|link|tab|item|menu item|option))?[.!]?$");
        return m.Success && Reflex.Normalize(name) is { Length: > 1 } n && Reflex.Normalize(m.Groups[1].Value) == n;
    }

    /// <summary>What to do with a consequential step when the user does not want to be asked: do it if their own words ask for it, otherwise leave it alone.
    /// The model's opinion of what they want never counts as permission.</summary>
    public static Verdict Direct(Act a, string goal, string app)
    {
        if (Asked(goal) || a is Act.Click { Item: var b } && Named(goal, b.Name)) return Allow;
        // Closing is all that "关掉" allows: the buttons of a window that asks back stay with the user.
        if (Reflex.WantsClosed(goal) && (a.Closes || a is Act.Key { Combo: { Key: "w", Mods: "ctrl" } } || a is Act.Key { Combo: { Key: "q", Mods: "ctrl" } or { Key: "f4", Mods: "alt" } } && (goal.HasAny("退出", "应用", "软件", "程序", "窗") || goal.Like(@"\b(?:quit|exit|app|window)\b")))) return Allow;
        if (a is Act.Key { Combo: { Key: "return", Mods: "" } } && !Chats.Contains(app) && !Terminals.Contains(app)) return Allow;
        if (a is Act.Click { Item: var i } && !IsRisky(i.Name) && i.Name.Low() is not ("确定" or "确认" or "好" or "好的" or "是" or "继续" or "允许" or "ok" or "yes" or "confirm" or "continue" or "allow" or "done")) return Allow;
        return Deny(L($"{a.Summary}这一步你没说要做，我先没动。要做就直接说", $"I held back on “{a.Summary}”, because you didn’t ask for it. Just say so if you want it"));
    }

    /// <param name="userSaidIt">True for fixed phrases the user spoke word for word.</param>
    public static Verdict Check(Act a, string app, bool justTyped = false, bool userSaidIt = false, bool focusSecure = false, double modelRisk = 0)
    {
        if (Hidden.Contains(app) && a is not (Act.OpenApp or Act.FocusWindow or Act.Volume or Act.Appearance)) return Deny(L("这是密码或系统授权窗口，我不操作", "This is a password or system permission window. I leave those alone"));
        switch (a)
        {
            case Act.Click { Item: var i }:
                if (i.Secure) return Deny(L("这是密码框，请自己输入", "That’s a password box. Please type it yourself"));
                if (IsRisky(i.Name) || modelRisk >= 0.7) return Ask(a.Summary);
                break;
            case Act.Type { Text: var t }:
                if (focusSecure) return Deny(L("这是密码框，请自己输入", "That’s a password box. Please type it yourself"));
                if (Terminals.Contains(app) && t.Contains('\n')) return Ask(L($"在终端执行：{t.Head(80)}", $"Run in the terminal: {t.Head(80)}"));
                break;
            case Act.Key { Combo: var k }:
                if (focusSecure && !userSaidIt) return Deny(L("焦点在密码框", "The cursor is in a password box"));
                if (k.Key == "return" && !userSaidIt && (justTyped || Terminals.Contains(app) || Chats.Contains(app))) return Ask(L("按回车（可能会发送或执行）", "Press Enter (this may send or run something)"));
                if (!userSaidIt && (k.Has("ctrl") && k.Key is "w" or "q" || k.Has("alt") && k.Key == "f4" || k.Key == "delete")) return Ask(a.Summary);
                // Win+R and the like start programs and change the system; they are for the user's own fingers.
                if (!userSaidIt && k.Has("win") && k.Key is not ("tab" or "d" or "s" or "left" or "right" or "up" or "down")) return Ask(a.Summary);
                break;
            case Act.ClosePage or Act.CloseWindow or Act.Quit: if (!userSaidIt) return Ask(a.Summary); break;
            case Act.OpenUrl { Url: var u }:
                if (!(Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Scheme is "http" or "https" || Page.IsForm(u))) return Deny(L("只能打开网页地址", "I can only open web addresses"));
                break;
        }
        return Allow;
    }
}
