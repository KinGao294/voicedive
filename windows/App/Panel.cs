using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>
/// The small window: a thin strip between sessions, and what was heard and done during one.
/// It never takes the keyboard away from the app the user is in, except while they type into it.
/// </summary>
sealed class Panel : Window
{
    const double Wide = 380, Tall = 470, Edge = 26;
    readonly Agent agent; readonly Action start, setUp; readonly Settings settings; readonly Border card = new(), shade = new(); readonly Canvas sea = new(); readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    FrameworkElement? inner; nint handle, before; bool right = true, below, dark, typing, placed; (double X, double Y)? spot; System.Windows.Size size; Rect own;
    Wave wave = null!; TextBlock words = null!, reply = null!, used = null!, hint = null!, asked = null!, warning = null!; FrameworkElement dots = null!, ask = null!, warn = null!, entry = null!; Button stop = null!, keys = null!, mute = null!, speaker = null!; TextBox field = null!; bool session, chinese;

    public Panel(Agent agent, Settings settings, Action start, Action setUp)
    {
        this.agent = agent; this.settings = settings; this.start = start; this.setUp = setUp; dark = PC.Dark;
        Title = "VoiceDive"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Width = Wide + 2 * Edge + 20; Height = Tall; FontFamily = Look.Words; UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.Manual; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        card.Child = sea; sea.ClipToBounds = true; card.BorderThickness = new(1); shade.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 5, Direction = 270, Opacity = 0.3, Color = Colors.Black }; var all = new Grid(); all.Children.Add(shade); all.Children.Add(card); Content = all;
        card.MouseLeftButtonDown += Drag; clock.Tick += (_, _) => used.Text = agent.Used.Text;
        if (settings.List("panelAt") is [var x, var y, var r, var b] && double.TryParse(x, out var px) && double.TryParse(y, out var py)) { spot = (px, py); right = r == "true"; below = b == "true"; }
        SourceInitialized += (_, _) => { handle = new WindowInteropHelper(this).Handle; Quiet(true); HwndSource.FromHwnd(handle)!.AddHook(Hear); };
        Build(); Refresh();
    }
    public nint Handle => handle;
    /// <summary>Where it can be seen, on the screen, in real pixels.</summary>
    public Rect Own { get { lock (sea) return own; } }
    nint Hear(nint h, int m, nint w, nint l, ref bool done)
    {
        if (m is 0x7E or 0x2E0 || m == 0x1A && w is 0x2F or 0) Dispatcher.BeginInvoke(Place, DispatcherPriority.Background);   // displays, their scale or the taskbar changed
        return 0;
    }
    /// <summary>Whether clicks on it leave the keyboard where it is.</summary>
    void Quiet(bool yes) { var s = (long)Native.GetWindowLongPtr(handle, -20) | 0x80; Native.SetWindowLongPtr(handle, -20, (nint)(yes ? s | 0x08000000 : s & ~0x08000000L)); }

    // MARK: what is in it

    Brush Ink => dark ? Look.Brush(0xF3F6FA) : Look.Brush(0x14181D); Brush Soft => dark ? Look.Brush(0xF3F6FA, 0.62) : Look.Brush(0x14181D, 0.6); Brush Faint => dark ? Look.Brush(0xFFFFFF, 0.1) : Look.Brush(0x0A1420, 0.07); static Brush Blue => new SolidColorBrush(Look.Blue); static Brush Red => Look.Brush(0xE5484D);
    /// <summary>Windows was switched between light and dark.</summary>
    public void Dress() { if (dark == PC.Dark) return; dark = !dark; Build(); Refresh(); }
    void Build()
    {
        session = agent.Mode != Agent.Phase.Off; chinese = Zh; clock.Stop();
        card.Background = dark ? new LinearGradientBrush(Look.Of(0x232A33, 0.97), Look.Of(0x1A2028, 0.97), 90) : new LinearGradientBrush(Look.Of(0xFDFEFF, 0.97), Look.Of(0xF3F8FC, 0.97), 90); card.BorderBrush = dark ? Look.Brush(0xFFFFFF, 0.13) : Look.Brush(0x0A2540, 0.1); card.CornerRadius = shade.CornerRadius = new(22); shade.Background = Look.Brush(dark ? 0x1A2028u : 0xF3F8FCu);
        speaker = Look.Dot("\uE74F", L("语音回复关着，点一下打开", "Spoken replies are off. Click to turn them on"), Red, () => agent.Speak(true)); used = Look.Text("", 11, Soft); if (inner != null) inner.SizeChanged -= Fit; sea.Children.Clear(); inner = session ? Session() : Strip();
        inner.SizeChanged += Fit; TextElement(inner); sea.Children.Add(inner); if (session) clock.Start(); AutomationProperties.SetName(this, "VoiceDive");
        void TextElement(DependencyObject o) => System.Windows.Documents.TextElement.SetForeground(o, Ink);
    }
    FrameworkElement Strip()
    {
        var play = Look.Press(Look.Sign("\uF5B0", 12), 28, 14, default, Brushes.Transparent, Blue, L("开始", "Start"), start); play.Width = 28; used.Margin = new(3, 0, 0, 0);
        var s = Look.Row(0, new Wave(19, 20), Look.Row(4, Look.Key("Q", Ink), Look.Key(L("空格", "Space"), Ink), Look.Text(L("说话", "Talk"), 13, Soft)), used, speaker, play); foreach (FrameworkElement e in s.Children.Cast<FrameworkElement>().Skip(1)) e.Margin = new(9, 0, 0, 0); speaker.Margin = new(4, 0, 0, 0); play.Margin = new(4, 0, 0, 0);
        return new Border { Child = s, Height = 44, Padding = new(14, 0, 8, 0) };
    }
    FrameworkElement Session()
    {
        wave = new(25, 26) { Loud = () => agent.Ear.Loud, VerticalAlignment = VerticalAlignment.Top }; words = Look.Text("", 15, null, FontWeights.Medium, true); words.Margin = new(12, 2, 12, 2); words.LineHeight = 21;
        stop = Look.Dot("\uE71A", L("停止", "Stop"), Blue, () => { agent.Halt(); agent.Told(L("停了", "Stopped")); }); keys = Look.Dot("\uE765", L("打字", "Type"), Soft, () => Typing(!typing)); mute = Look.Dot("\uE720", L("静音", "Mute"), Soft, () => agent.Muted = !agent.Muted);
        var buttons = Look.Row(0, stop, keys, speaker, mute, Look.Dot("\uE711", L("结束会话", "End session"), Soft, agent.End)); buttons.VerticalAlignment = VerticalAlignment.Top;
        var top = new Grid(); foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) top.ColumnDefinitions.Add(new() { Width = w }); void Put(UIElement e, int c) { Grid.SetColumn(e, c); top.Children.Add(e); } Put(wave, 0); Put(words, 1); Put(buttons, 2);
        reply = Look.Text("", 13, Soft, null, true); reply.MaxHeight = 114; reply.LineHeight = 19; reply.TextTrimming = TextTrimming.CharacterEllipsis; hint = Look.Text("", 12, Soft, null, true); hint.LineHeight = 17; dots = Dots(); asked = Look.Text("", 13, Soft, null, true);
        ask = Look.Column(8, asked, Look.Row(8, Look.Chip(L("确认", "Yes"), true, Ink, Faint, () => agent.Settle(true)), Look.Chip(L("取消", "No"), false, Ink, Faint, () => agent.Settle(false))));
        var said = Look.Column(0, reply, hint, dots, ask); said.Margin = new(37, 3, 8, 2);
        used.HorizontalAlignment = HorizontalAlignment.Right; used.Margin = new(0, 5, 8, 0); used.ToolTip = L("这次会话的时长、token 和花费。合计在任务栏图标的“用量统计”里", "Time, tokens and money of this session. Totals are under Statistics, in the menu of the icon beside the clock");
        warning = Look.Text("", 12, null, null, true); var fix = Look.Chip(L("去连接", "Connect"), true, Ink, Faint, setUp); var line = new DockPanel { Margin = new(0, 9, 4, 0) }; DockPanel.SetDock(fix, Dock.Right); var mark = Look.Sign("\uE7BA", 14); mark.Foreground = Look.Brush(0xF08C00); mark.Margin = new(0, 0, 8, 0); DockPanel.SetDock(mark, Dock.Left); line.Children.Add(fix); line.Children.Add(mark); line.Children.Add(warning); warn = line;
        field = new() { FontSize = 13, Background = Brushes.Transparent, Foreground = Ink, CaretBrush = Ink, BorderThickness = default, VerticalContentAlignment = VerticalAlignment.Center, Padding = new(8, 0, 8, 0) }; AutomationProperties.SetName(field, L("打字也行，回车发送", "Type instead, Enter to send")); field.KeyDown += Key; field.PreviewMouseDown += (_, _) => { if (!IsActive) Typing(true); };
        var ghost = Look.Text(L("打字也行，回车发送", "Type instead, Enter to send"), 13, Soft); ghost.Margin = new(11, 0, 0, 0); ghost.IsHitTestVisible = false; field.TextChanged += (_, _) => ghost.Show(field.Text.Length == 0); var box = new Grid(); box.Children.Add(field); box.Children.Add(ghost); entry = new Border { CornerRadius = new(10), Background = Faint, Height = 32, Child = box, Margin = new(0, 9, 4, 0) };
        return new Border { Width = Wide, Padding = new(15, 11, 9, 11), Child = Look.Column(0, top, said, used, warn, entry) };
    }
    static FrameworkElement Dots()
    {
        var l = Enumerable.Range(0, 3).Select(i => { var e = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = Blue, Opacity = 0.35 }; if (!Look.Steady) e.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1, TimeSpan.FromSeconds(0.42)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(i * 0.16) }); return (UIElement)e; }).ToArray();
        var r = Look.Row(4, l); r.Height = 18; return r;
    }

    static string End(string s) { var max = s.IsEastAsian() ? 44 : 84; return s.Length > max ? "…" + s.Tail(max) : s; }   // the newest words matter most
    /// <summary>Shows the state of the session.</summary>
    public void Refresh()
    {
        var on = agent.Mode != Agent.Phase.Off; if (on != session || chinese != Zh) { if (!on) Typing(false); Build(); }
        speaker.Show(agent.Silent); var u = agent.Used;
        if (!on) { used.Show(u.Sessions > 0); used.Text = u.Tokens > 0 ? $"{u.Time} · {u.Money}" : u.Time; used.ToolTip = L("上次会话：", "Last session: ") + u.Text; return; }
        var busy = agent.Mode is Agent.Phase.Thinking or Agent.Phase.Acting; var (motion, state) = agent.Mode switch
        {
            Agent.Phase.Starting => (Wave.Motions.Run, L("正在准备", "Getting ready")), Agent.Phase.Thinking => (Wave.Motions.Run, L("在想", "Thinking")), Agent.Phase.Acting => (Wave.Motions.Work, L("在做", "Working")), Agent.Phase.Asking => (Wave.Motions.Calm, L("等你点头", "Waiting for your OK")),
            _ => agent.Muted ? (Wave.Motions.Flat, L("已静音", "Muted")) : (Wave.Motions.Voice, L("在听", "Listening")),
        };
        wave.Motion = motion; AutomationProperties.SetName(wave, state); var heard = agent.Heard.Length > 0; var thinking = agent.Reply == "…"; words.Text = heard ? End(agent.Heard) : agent.Reply.Length == 0 || thinking ? state : agent.Reply;
        stop.Show(busy); keys.Show(!busy); keys.Foreground = typing ? Blue : Soft; mute.Foreground = agent.Muted ? Red : Soft; ((TextBlock)mute.Content).Text = agent.Muted ? "\uF781" : "\uE720"; mute.ToolTip = agent.Muted ? L("恢复收音", "Unmute") : L("静音", "Mute");
        var q = agent.Question; ask.Show(q != null); if (q != null) asked.Text = L($"要{q}吗？也可以直接说", $"{q}? You can also just say it");
        reply.Show(q == null && heard && agent.Reply.Length > 0 && !thinking); reply.Text = agent.Reply; reply.Foreground = agent.Mode == Agent.Phase.Acting ? Blue : Soft; dots.Show(q == null && heard && thinking);
        hint.Show(q == null && agent.Hints && !heard && agent.Mode == Agent.Phase.Listening && !agent.Muted); hint.Text = L($"试着说：往下滑 · 打开记事本 · {agent.Example}", $"Try: Scroll down · Open Notepad · {agent.Example}");
        used.Text = u.Text; warn.Show(agent.Keyless); warning.Text = L("还没连接模型，只听得懂固定口令", "No model connected, so only fixed phrases work"); entry.Show(typing || agent.Deaf);
    }

    // MARK: typing

    void Typing(bool yes)
    {
        if (yes == typing && yes == IsActive) return;
        typing = yes; if (!session) return;
        if (yes) { var f = Native.GetForegroundWindow(); if (f != handle) before = f; entry.Show(true); Quiet(false); Activate(); Native.Front(handle); Dispatcher.BeginInvoke(() => field.Focus(), DispatcherPriority.Input); }
        else { Quiet(true); if (IsActive && before != 0) Native.Front(before); field.Text = ""; }
        Refresh();
    }
    void Key(object s, KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { Typing(false); return; }
        if (e.Key != System.Windows.Input.Key.Return || field.Text.Trim() is not { Length: > 0 } t) return;
        e.Handled = true; field.Text = ""; if (before != 0) Native.Front(before); Quiet(true); agent.Submit(t); Quiet(false);   // what is done next belongs in the app the user came from
    }

    // MARK: its place

    void Fit(object s, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width < 1 || e.NewSize.Height < 1) return;
        size = new(e.NewSize.Width + 2, e.NewSize.Height + 2); if (!placed) { Put(size.Width, size.Height); Place(); return; }
        void Go(DependencyProperty p, double from, double to) { foreach (var b in new[] { card, shade }) { if (Look.Steady) { b.BeginAnimation(p, null); b.SetValue(p, to); } else b.BeginAnimation(p, new DoubleAnimation(from, to, TimeSpan.FromSeconds(0.24)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); } }
        Go(WidthProperty, card.ActualWidth, size.Width); Go(HeightProperty, card.ActualHeight, size.Height); Place();
    }
    void Put(double w, double h) { foreach (var b in new[] { card, shade }) { b.Width = w; b.Height = h; } }
    /// <summary>Puts the window where the user last dragged it to, moved only as far as needed to stay visible. The thin strip keeps to the nearer edge of the screen.</summary>
    void Place()
    {
        if (handle == 0 || size.Width < 1) return;
        placed = true; var (free, s) = Native.Display(spot is { } p ? new(p.X + (right ? -40 : 40), p.Y + (below ? -20 : 20)) : default); var (x, y) = spot ?? (free.MaxX - 16 * s, free.Y + 14 * s);
        x = right ? Math.Clamp(x, free.X + size.Width * s, free.MaxX) : Math.Clamp(x, free.X, Math.Max(free.X, free.MaxX - size.Width * s)); y = below ? Math.Clamp(y, Math.Min(free.MaxY, free.Y + size.Height * s), free.MaxY) : Math.Clamp(y, free.Y, Math.Max(free.Y, free.MaxY - size.Height * s));
        foreach (var b in new[] { card, shade }) { b.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left; b.VerticalAlignment = below ? VerticalAlignment.Bottom : VerticalAlignment.Top; b.Margin = new(Edge); }
        if (inner != null) { Canvas.SetTop(inner, 0); Canvas.SetLeft(inner, 0); }
        Native.SetWindowPos(handle, -1, (int)Math.Round(x - (right ? Width - Edge : Edge) * s), (int)Math.Round(y - (below ? Height - Edge : Edge) * s), 0, 0, 0x0001 | 0x0010);
        lock (sea) own = IsVisible ? new(right ? x - size.Width * s : x, below ? y - size.Height * s : y, size.Width * s, size.Height * s) : default;
    }
    void Drag(object o, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        Native.GetWindowRect(handle, out var was); try { DragMove(); } catch (InvalidOperationException) { return; }
        Native.GetWindowRect(handle, out var r); if (r.L == was.L && r.T == was.T) return;
        var s = Native.Scale(handle); double w = size.Width * s, h = size.Height * s, left = right ? r.R - Edge * s - w : r.L + Edge * s, top = below ? r.B - Edge * s - h : r.T + Edge * s; var (free, _) = Native.Display(new(left + w / 2, top + h / 2));
        right = left + w / 2 > free.MidX; below = top + h / 2 > free.Y + free.H * 0.62; spot = (right ? left + w : left, below ? top + h : top); Place();
        settings.Set("panelAt", new System.Text.Json.Nodes.JsonArray(spot.Value.X.ToString("0"), spot.Value.Y.ToString("0"), right ? "true" : "false", below ? "true" : "false"));
    }
    public void Appear() { Show(); Place(); }
    public void Vanish() { Hide(); lock (sea) own = default; }
}
