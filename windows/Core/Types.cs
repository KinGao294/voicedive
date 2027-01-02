using static VoiceDive.Lang;

namespace VoiceDive;

public readonly record struct Pt(double X, double Y);

/// <summary>A rectangle on the screen in real pixels, measured from the top left of the main display.</summary>
public readonly record struct Rect(double X, double Y, double W, double H)
{
    public double MaxX => X + W; public double MaxY => Y + H;
    public double MidX => X + W / 2; public double MidY => Y + H / 2;
    public Pt Center => new(MidX, MidY);
    public bool Empty => W <= 0 || H <= 0;
    public bool Contains(Pt p) => p.X >= X && p.X < MaxX && p.Y >= Y && p.Y < MaxY;
    public Rect And(Rect o) { double x = Math.Max(X, o.X), y = Math.Max(Y, o.Y), r = Math.Min(MaxX, o.MaxX), b = Math.Min(MaxY, o.MaxY); return r > x && b > y ? new(x, y, r - x, b - y) : default; }
    public bool Touches(Rect o) => !And(o).Empty;
    public Rect Grow(double d) => new(X - d, Y - d, W + 2 * d, H + 2 * d);
}

public enum Source { Control, Text }

/// <summary>One thing visible on screen: a control read through UI Automation, or a line of recognised text.</summary>
public sealed record ScreenItem(string Kind, string Name, Rect Frame, Source Source = Source.Control, bool Secure = false)
{
    public string Label => L($"{Kind} {Name}", $"{English.GetValueOrDefault(Kind, Kind)} {Name}");
    /// <summary>Kind is always one of the Chinese words; this is what an English reader sees.</summary>
    internal static readonly Dictionary<string, string> English = new()
    {
        ["按钮"] = "button", ["链接"] = "link", ["输入框"] = "text box", ["搜索框"] = "search box", ["开关"] = "switch", ["选项"] = "option", ["下拉菜单"] = "pop-up menu", ["菜单按钮"] = "menu button", ["菜单项"] = "menu item", ["菜单"] = "menu", ["标签"] = "tab",
        ["展开箭头"] = "disclosure arrow", ["滑块"] = "slider", ["文字"] = "text", ["图片"] = "image", ["图标"] = "icon", ["会话"] = "chat",
    };
    /// <summary>A switch carries its state at the end of its name.</summary>
    public static string State(bool on) => on ? L("（开）", " (on)") : L("（关）", " (off)");
    /// <summary>The name of a switch without its state, and the state.</summary>
    internal static (string Bare, bool? On) Apart(string name)
    {
        foreach (var (s, on) in new[] { ("（开）", true), ("（关）", false), (" (on)", true), (" (off)", false) }) if (name.EndsWith(s, StringComparison.Ordinal)) return (name[..^s.Length], on);
        return (name, null);
    }
    public Pt Center => Frame.Center;
}

/// <summary>Id is the program's file name without ".exe", in small letters. Aumid names the app where it came from the Store.</summary>
public sealed record WindowInfo(string App, string Title, int Pid, Rect Frame, string Id = "", string Aumid = "", nint Handle = 0);

/// <summary>The live picture of the screen that every lane reads from.</summary>
public sealed record ScreenState
{
    public string App { get; init; } = "";
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public IReadOnlyList<WindowInfo> Windows { get; init; } = [];
    public IReadOnlyList<ScreenItem> Items { get; init; } = [];
    public int Version { get; init; }
    /// <summary>The front window runs as administrator, so Windows keeps other programs' clicks and keys away from it.</summary>
    public bool Elevated { get; init; }
    public WindowInfo? Front => Windows.Count > 0 ? Windows[0] : null;
}

public sealed record KeyCombo
{
    public string Key { get; }
    /// <summary>In alphabetical order, joined by "+".</summary>
    public string Mods { get; }
    public KeyCombo(string key, params string[] mods) { Key = key; Mods = string.Join("+", mods.Distinct().Order(StringComparer.Ordinal)); }
    public IEnumerable<string> Each => Mods.Length == 0 ? [] : Mods.Split('+');
    public bool Has(string m) => Each.Contains(m);
    static readonly Dictionary<string, string> names = new() { ["command"] = "ctrl", ["cmd"] = "ctrl", ["⌘"] = "ctrl", ["control"] = "ctrl", ["option"] = "alt", ["opt"] = "alt", ["windows"] = "win", ["meta"] = "win", ["super"] = "win" };
    static readonly Dictionary<string, string> keys = new() { ["enter"] = "return", ["esc"] = "escape", ["del"] = "delete", ["pgdn"] = "pagedown", ["pgup"] = "pageup", ["arrowleft"] = "left", ["arrowright"] = "right", ["arrowup"] = "up", ["arrowdown"] = "down" };
    /// <summary>Parses "ctrl+shift+z".</summary>
    public static KeyCombo? Parse(string s)
    {
        var t = s.Low().Replace(" ", "");
        var parts = t == "+" ? ["="] : t.Split('+', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var k = parts[^1]; return new(keys.GetValueOrDefault(k, k), [.. parts[..^1].Select(m => names.GetValueOrDefault(m, m))]);
    }
    public override string ToString() => Mods.Length == 0 ? Key : Mods + "+" + Key;
}

public abstract record Act
{
    public sealed record Click(ScreenItem Item) : Act;
    public sealed record OpenApp(string Name) : Act;
    public sealed record FocusWindow(WindowInfo Window) : Act;
    public sealed record OpenUrl(string Url) : Act;
    public sealed record Key(KeyCombo Combo) : Act;
    public sealed record Type(string Text) : Act;
    /// <summary>Positive = towards the end of the page; 6 is about three quarters of the visible part.</summary>
    public sealed record Scroll(int N) : Act;
    public sealed record Volume(int N) : Act;
    /// <summary>Dark (true) or light (false) look of the whole PC.</summary>
    public sealed record Appearance(bool Dark) : Act;
    /// <summary>Closes what is in front inside a window: a tab, a page, a document.</summary>
    public sealed record ClosePage : Act;
    /// <summary>Closes a whole window; null is the one in front.</summary>
    public sealed record CloseWindow(WindowInfo? Window = null) : Act;
    /// <summary>Closes every window of an app. What it does then, leave or stay beside the clock, is its own affair.</summary>
    public sealed record Quit(string App) : Act;

    public static readonly KeyCombo Back = new("left", "alt"), Minimize = new("minimize");
    public bool Closes => this is ClosePage or CloseWindow or Quit;

    public string Summary
    {
        get
        {
            switch (this)
            {
                case Click { Item: var i }:
                    // Say what the press will do, so "关掉蓝牙" lines up with a switch that is on.
                    if (i.Kind == "开关" && ScreenItem.Apart(i.Name) is (var n, { } on)) return on ? L($"关掉{n}（现在开着）", $"Turn off {n} (now on)") : L($"打开{n}（现在关着）", $"Turn on {n} (now off)");
                    return L($"点{i.Label}", i.Kind == "文字" ? $"Click the text “{i.Name}”" : $"Click the {i.Name} {ScreenItem.English.GetValueOrDefault(i.Kind, i.Kind)}");
                case OpenApp a: return L($"打开{a.Name}", $"Open {a.Name}");
                case FocusWindow { Window: var w }: var t = w.Title.Length == 0 ? "" : " " + w.Title; return L($"切到{w.App}{t}", $"Switch to {w.App}{t}");
                case OpenUrl u: return Page.Shown(u.Url);
                case Key { Combo: var k }: return k == Back ? L("返回上一页", "Go back to the previous page") : k == Minimize ? L("最小化窗口", "Minimize the window") : L($"按键 {k}", $"Press {k}");
                case Type { Text: var s }: var x = $"“{s.Head(40)}{(s.Length > 40 ? "…" : "")}”"; return L("输入" + x, "Type " + x);
                case Scroll s: return s.N > 0 ? L("往下滚动", "Scroll down") : L("往上滚动", "Scroll up");
                case Appearance a: return a.Dark ? L("换成深色模式", "Switch to dark mode") : L("换成浅色模式", "Switch to light mode");
                case ClosePage: return L("关闭最前面的标签页、网页、文章或文档", "Close the tab, page, article or document in front");
                case CloseWindow { Window: var w }: return w == null ? L("关闭最前面的整个窗口", "Close the whole front window") : L($"关闭{w.App}的窗口", $"Close the window of {w.App}");
                case Quit q: return L($"退出{q.App}", $"Quit {q.App}");
                case Volume v: return v.N > 0 ? L("调大音量", "Turn the volume up") : L("调小音量", "Turn the volume down");
                default: return "";
            }
        }
    }
    /// <summary>What to say when this was all there was to do. Scrolls and single keys are over before the acknowledgement is, so nothing follows it.</summary>
    public string? Outcome => this switch
    {
        OpenApp a => L($"{a.Name}打开了", $"{a.Name} is open"),
        FocusWindow w => L($"切到{w.Window.App}了", $"{w.Window.App} is in front"),
        OpenUrl => L("打开了", "It’s open"),
        Type => L("写好了", "It’s written"),
        Appearance a => a.Dark ? L("换成深色了", "Dark mode is on") : L("换成浅色了", "Light mode is on"),
        Click => L("办好了", "Done"),
        ClosePage or CloseWindow => L("关掉了", "Closed"),
        Quit q => L($"{q.App}关掉了", $"{q.App} is closed"),
        _ => null,
    };
}
