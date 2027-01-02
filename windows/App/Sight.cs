using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Interop.UIAutomationClient;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using static VoiceDive.Lang;

namespace VoiceDive;

/// <summary>Keeps a live, local picture of the front window: its controls and its text. Nothing leaves this PC from here.</summary>
sealed class Sight(PC pc) : IEyes
{
    readonly Lock gate = new(), seeing = new(); ScreenState state = new(); volatile bool on; Thread? watcher, reader; readonly AutoResetEvent due = new(false); double when = double.MaxValue, first;
    readonly Shot canvas = new(); List<ScreenItem> text = []; string textWindow = ""; readonly ConcurrentDictionary<int, (string Name, string Id, string Aumid, bool Up)> programs = [];
    /// <summary>Where our own window is, so that it is not taken for something to read or click; and whether the light is on.</summary>
    public Func<Rect> Own = () => default; public volatile bool Lit;
    public ScreenState State { get { lock (gate) return state; } }
    public bool Watching => on;
    public void Forget() => programs.Clear();

    public Task Start()
    {
        if (on) return Task.CompletedTask;
        on = true; lock (gate) { when = Clock.Now; first = when; }
        watcher = new(Watch) { IsBackground = true, Name = "watching" }; watcher.Start(); reader = new(Reading) { IsBackground = true, Name = "reading", Priority = ThreadPriority.AboveNormal }; reader.Start(); return Task.CompletedTask;
    }
    public void Stop() { on = false; due.Set(); lock (seeing) canvas.Clear(); }
    public void Pretend(ScreenState s) { lock (gate) state = s with { Version = state.Version + 1 }; }

    // MARK: watching for changes

    double fastUntil;
    public void Mark() { lock (seeing) { canvas.Touched.Clear(); fastUntil = Clock.Now + 0.8; } }
    public double Moved(Rect area) { lock (seeing) { fastUntil = Clock.Now + 0.3; return canvas.Share(area); } }
    public double Repainted(Rect area) { lock (seeing) { fastUntil = Clock.Now + 0.3; return canvas.Part(area); } }
    public void Refresh(double after) => Schedule(after);
    /// <summary>Waits for quiet, but never longer than half a second while something keeps moving.</summary>
    void Schedule(double delay) { lock (gate) { var now = Clock.Now; if (when == double.MaxValue) first = now; when = now + Math.Min(delay, Math.Max(0, first + 0.5 - now)); } due.Set(); }
    void Watch()
    {
        nint last = 0; var title = "";
        while (on)
        {
            var c = Clock.Now;
            try
            {
                if (Front() is { } w)
                {
                    if (w.Handle != last || w.Title != title) { last = w.Handle; title = w.Title; Schedule(0.05); }
                    if (!Gate.Hidden.Contains(w.Id)) lock (seeing) if (on && canvas.Take(w.Handle, w.Frame, Own(), Lit)) Schedule(0.1);
                }
            }
            catch (Exception e) { Log.Note("watching: " + e.GetType().Name); }
            var took = Clock.Now - c; Thread.Sleep((int)(1000 * (Clock.Now < fastUntil ? 0.02 : Math.Clamp(took * 6, 0.11, 0.5))));   // never more than a seventh of one core
        }
    }
    void Reading()
    {
        while (on)
        {
            double wait; lock (gate) wait = when == double.MaxValue ? 5 : when - Clock.Now;
            if (wait > 0) { due.WaitOne((int)Math.Min(5000, wait * 1000 + 1)); continue; }
            lock (gate) when = double.MaxValue;
            var c = Clock.Now; try { Read(); } catch (Exception e) { Log.Note("reading: " + e.GetType().Name + " " + e.HResult.ToString("X")); }
            var took = Clock.Now - c; if (took > 0.15 && on) Thread.Sleep((int)Math.Min(400, took * 500));   // a slow app is not asked all the time
        }
    }

    // MARK: windows

    (string Name, string Id, string Aumid, bool Up) Program(int pid) => programs.GetOrAdd(pid, p =>
    {
        var (path, aumid, up) = Native.Process(p); var id = Path.GetFileNameWithoutExtension(path).Low(); var all = pc.Apps;
        var name = (aumid.Length > 0 ? all.ByTarget(aumid) : null)?.Name ?? (id.Length > 0 ? all.ByProgram(id) : null)?.Name; if (programs.Count > 400) programs.Clear();
        if (name == null) try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
        return (string.IsNullOrWhiteSpace(name) ? id : name.Trim(), id, aumid, up);
    });
    WindowInfo? About(nint h)
    {
        var pid = Native.Pid(h); if (pid == 0 || pid == Environment.ProcessId) return null;
        var frame = Native.Frame(h); if (frame.W <= 80 || frame.H <= 60) return null;
        if (Native.Class(h) == "ApplicationFrameWindow") Native.Children(h, c => { var p = Native.Pid(c); if (p == pid || Native.Class(c) != "Windows.UI.Core.CoreWindow") return true; pid = p; return false; });   // Windows draws the frame of older Store apps itself
        var (name, id, aumid, _) = Program(pid); return new(name, Gate.Hidden.Contains(id) ? "" : Native.Title(h), pid, frame, id, aumid, h);   // of a password manager not even the title is kept
    }
    static bool Shown(nint h) => Native.IsWindowVisible(h) && !Native.Cloaked(h);
    static bool Listed(nint h)
    {
        if (!Shown(h) || Native.IsIconic(h)) return false;
        var ex = (long)Native.GetWindowLongPtr(h, -20); return (ex & 0x80) == 0 && (ex & 0x08000000) == 0 && Native.Title(h) is { Length: > 0 } and not "Program Manager";
    }
    public WindowInfo? Front()
    {
        var h = Native.GetForegroundWindow(); if (h != 0 && Native.Pid(h) != Environment.ProcessId && Native.Class(h) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "ForegroundStaging" or "XamlExplorerHostIslandWindow") && Shown(h) && About(h) is { } w) return w.Title is "" or "Program Manager" && Native.Class(h) is "Progman" or "WorkerW" ? w with { App = L("桌面", "Desktop"), Title = L("桌面", "Desktop") } : w;
        WindowInfo? next = null; Native.Windows(x => { if (Listed(x)) next = About(x); return next == null; }); return next;   // our own window has the keyboard, or the taskbar does
    }
    List<WindowInfo> Windows(WindowInfo front) { List<WindowInfo> l = [front]; Native.Windows(h => { if (h != front.Handle && Listed(h) && About(h) is { } w) l.Add(w); return l.Count < 30; }); return l; }
    public WindowInfo? WindowOf(AppEntry a)
    {
        WindowInfo? found = null;
        Native.Windows(h =>
        {
            if (!Shown(h) || ((long)Native.GetWindowLongPtr(h, -20) & 0x80) != 0 || Native.Title(h).Length == 0) return true;
            var small = Native.IsIconic(h); var w = small ? Minimized(h) : About(h);
            if (w != null && Matches(a, w)) found = w; return found == null;
        });
        return found;
    }
    public Dictionary<nint, string> Siblings(WindowInfo w)
    {
        var o = new Dictionary<nint, string>(); var pid = Native.Pid(w.Handle); if (pid == 0) pid = w.Pid;
        Native.Windows(h => { if ((Listed(h) || h == w.Handle && Native.IsIconic(h)) && (Native.Pid(h) is var p && (p == pid || p == w.Pid) || w.Id.Length > 0 && About(h)?.Id == w.Id)) o[h] = Native.Title(h); return true; }); return o;
    }
    WindowInfo? Minimized(nint h)
    {
        var pid = Native.Pid(h); if (pid == 0 || pid == Environment.ProcessId) return null;
        if (Native.Class(h) == "ApplicationFrameWindow") Native.Children(h, c => { var p = Native.Pid(c); if (p == pid) return true; pid = p; return false; });
        var (name, id, aumid, _) = Program(pid); return new(name, Native.Title(h), pid, default, id, aumid, h);
    }
    static bool Matches(AppEntry a, WindowInfo w) => w.Title != "Program Manager" && (a.Id.Length > 0 && a.Id == w.Id || w.Aumid.Length > 0 && a.Target.EndsWith(w.Aumid, StringComparison.OrdinalIgnoreCase) || AppIndex.Norm(w.App) == AppIndex.Norm(a.Name) || a.Id.Length == 0 && Native.Class(w.Handle) == "ApplicationFrameWindow" && AppIndex.Norm(w.Title).EndsWith(AppIndex.Norm(a.Name), StringComparison.Ordinal));

    // MARK: reading

    void Read()
    {
        var c = Clock.Now; if (Front() is not { } front) return;
        var windows = Windows(front); List<ScreenItem> items = []; var hidden = Gate.Hidden.Contains(front.Id);
        if (!hidden)
        {
            items = Controls(front);
            if (on && Seeing.NeedsReading(items, front.Frame))
            {
                var lines = Letters(front); var known = items.ToList();
                items.AddRange(lines.Where(t => !known.Any(k => k.Frame.Contains(t.Center) && k.Frame.H < 80 * Native.Scale(front.Handle) && (k.Name.Contains(t.Name, StringComparison.Ordinal) || t.Name.Contains(k.Name, StringComparison.Ordinal)))));
            }
        }
        if (!on) return;
        lock (gate) state = new() { App = front.App, Id = front.Id, Title = front.Title, Windows = windows, Items = items, Version = state.Version + 1, Elevated = Program(front.Pid).Up && !Environment.IsPrivilegedProcess };
        Log.Note($"eyes {(Clock.Now - c) * 1000:0} ms, {items.Count} items, {items.Count(i => i.Source == Source.Text)} from text");
    }

    // MARK: controls

    static readonly Lazy<IUIAutomation> uia = new(() =>
    {
        var a = new CUIAutomation8(); if (a is IUIAutomation2 b) { b.ConnectionTimeout = 800; b.TransactionTimeout = 1500; } return a;
    });
    static readonly Dictionary<int, string> kinds = new()
    {
        [50000] = "按钮", [50031] = "按钮", [50035] = "按钮", [50005] = "链接", [50004] = "输入框", [50030] = "输入框", [50002] = "开关", [50013] = "选项", [50007] = "选项", [50024] = "选项", [50029] = "选项", [50003] = "下拉菜单", [50011] = "菜单项", [50019] = "标签", [50015] = "滑块", [50020] = "文字", [50006] = "图片",
    };
    const int Frame = 30001, Process = 30002, Type = 30003, Name = 30005, Enabled = 30010, AutomationId = 30011, ClassName = 30012, Help = 30013, Password = 30019, Offscreen = 30022, HasText = 30040, HasValue = 30043, ValueOf = 30045, ReadOnly = 30046, CanScroll = 30058, Toggled = 30086, HasToggle = 30041;
    static IUIAutomationCacheRequest Wanted(params int[] l) { var q = uia.Value.CreateCacheRequest(); foreach (var p in l) q.AddProperty(p); q.AutomationElementMode = AutomationElementMode.AutomationElementMode_Full; return q; }
    static readonly Lazy<(IUIAutomationCacheRequest Cache, IUIAutomationCondition Kinds, IUIAutomationCondition Visible)> ask = new(() =>
    {
        var u = uia.Value; var visible = u.CreatePropertyCondition(Offscreen, false);
        return (Wanted(Frame, Type, Name, Enabled, AutomationId, ClassName, Help, Password, HasValue, ValueOf, ReadOnly, Toggled, HasToggle), u.CreateAndCondition(visible, u.CreateOrConditionFromArray([.. kinds.Keys.Select(k => u.CreatePropertyCondition(Type, k))])), visible);
    });
    readonly Dictionary<nint, double> slow = [];   // windows that took too long to read in one go
    static Rect Box(tagRECT r) => new(r.left, r.top, r.right - r.left, r.bottom - r.top);
    static string Text(object? o) => o is string s ? s.Trim() : "";

    List<ScreenItem> Controls(WindowInfo front)
    {
        List<ScreenItem> all = []; if (Native.IsHungAppWindow(front.Handle)) return all;
        // Menus and drop-down lists are windows of their own in front of the one they belong to.
        List<nint> places = []; Native.Windows(h => { if (h == front.Handle) return false; if (Shown(h) && Native.Pid(h) == front.Pid && Native.GetWindowRect(h, out var r) && r.Box is { W: > 20, H: > 20 } && r.Box.Touches(front.Frame)) places.Add(h); return places.Count < 6; }); places.Add(front.Handle);
        foreach (var h in places) try { all.AddRange(Inside(h, h == front.Handle ? front.Frame : Native.Frame(h))); } catch (Exception e) when (e is COMException or InvalidOperationException or TimeoutException or UnauthorizedAccessException) { slow[h] = Clock.Now; Log.Note("controls: " + e.HResult.ToString("X")); }
        // A label inside a button says the same as the button.
        var named = all.Where(i => i.Kind != "文字").ToLookup(i => i.Name); return [.. all.Where(i => i.Kind is not ("文字" or "图片") || !named[i.Name].Any(o => o != i && o.Frame.Grow(2).Contains(i.Center)))];
    }
    List<ScreenItem> Inside(nint h, Rect bounds)
    {
        List<ScreenItem> o = []; var root = uia.Value.ElementFromHandle(h); var (cache, wanted, visible) = ask.Value; var c = Clock.Now;
        if (!(slow.TryGetValue(h, out var at) && c - at < 30))
        {
            var found = root.FindAllBuildCache(TreeScope.TreeScope_Descendants, wanted, cache); var n = Math.Min(found.Length, 1500); if (Clock.Now - c > 0.9) slow[h] = Clock.Now;
            for (int i = 0; i < n; i++) if (Item(found.GetElement(i), bounds) is { } x) o.Add(x);
            return o;
        }
        // One level at a time, as far as a third of a second goes.
        var queue = new Queue<IUIAutomationElement>([root]);
        while (queue.Count > 0 && Clock.Now - c < 0.35 && o.Count < 1500)
        {
            IUIAutomationElementArray kids; try { kids = queue.Dequeue().FindAllBuildCache(TreeScope.TreeScope_Children, visible, cache); } catch (COMException) { continue; }
            for (int i = 0; i < kids.Length; i++) { var k = kids.GetElement(i); if (Item(k, bounds) is { } x) o.Add(x); queue.Enqueue(k); }
        }
        return o;
    }
    static ScreenItem? Item(IUIAutomationElement e, Rect bounds)
    {
        var type = e.CachedControlType; if (!kinds.TryGetValue(type, out var kind) || e.CachedIsEnabled == 0) return null;
        var r = Box(e.CachedBoundingRectangle); if (r.W < 4 || r.H < 4 || !bounds.Contains(r.Center)) return null;
        var name = Text(e.CachedName); var secure = e.CachedIsPassword != 0; var cls = e.CachedClassName ?? "";
        var writable = e.GetCachedPropertyValue(HasValue) is true ? e.GetCachedPropertyValue(ReadOnly) is false : type == 50004;
        if (type == 50030 && !writable && !IsEditor(cls)) return null;   // a web page is a document as well
        if (type == 50004 && !writable && !secure) kind = "文字";
        if (type == 50000 && cls == "ToggleSwitch") kind = "开关";
        if (kind == "输入框" && (name + Text(e.CachedAutomationId)).Low().HasAny("搜索", "search")) kind = "搜索框";
        if (name.Length == 0 && type != 50020) name = Text(e.CachedHelpText);
        if (name.Length == 0 && !secure && kind is "输入框" or "搜索框" or "下拉菜单" or "文字") name = Text(e.GetCachedPropertyValue(ValueOf));
        if (kind == "开关" && e.GetCachedPropertyValue(HasToggle) is true && e.GetCachedPropertyValue(Toggled) is int t && t < 2 && name.Length > 0) name += ScreenItem.State(t == 1);
        if (name.Length == 0 && kind.EndsWith('框')) name = secure ? L("密码", "password") : L("未命名", "unnamed");
        return name.Length == 0 ? null : new(kind, name.ReplaceLineEndings(" ").Head(80), r, Secure: secure);
    }
    static bool IsEditor(string cls) => cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) || cls is "Edit" or "_WwG" or "Scintilla" or "TextBox";

    // MARK: the cursor

    static readonly Lazy<IUIAutomationCacheRequest> cursor = new(() => { var q = Wanted(Frame, Process, Type, Name, ClassName, Password, HasValue, ReadOnly, HasText); q.AddPattern(10014); q.AddPattern(10002); return q; });
    public Task<Focus> Focus() => Within(0.5, Cursored, new Focus());
    static Focus Cursored()
    {
        var e = uia.Value.GetFocusedElementBuildCache(cursor.Value); var type = e.CachedControlType; var cls = e.CachedClassName ?? ""; var secure = e.CachedIsPassword != 0; var frame = Box(e.CachedBoundingRectangle); Rect? box = frame.Empty ? null : frame;
        if (e.CachedProcessId == Environment.ProcessId) return new();
        var value = e.GetCachedPropertyValue(HasValue) is true; var writable = value && e.GetCachedPropertyValue(ReadOnly) is false;
        if (secure) return new(Cursor.Line, Frame: box, Secure: true);
        if (type is not (50004 or 50030 or 50003) && !writable) return new(type is 50033 or 50032 or 50025 or 50026 ? Cursor.Unknown : Cursor.None, Frame: box);   // a pane may be an app that draws everything itself
        if (type == 50030 && !writable && !IsEditor(cls)) return new(Cursor.None, Frame: box);
        if (type == 50004 && value && !writable) return new(Cursor.None, Frame: box);
        string text = ""; int? chosen = null; var scale = Math.Max(1, Native.Scale(Native.GetForegroundWindow()));
        if (e.GetCachedPattern(10014) is IUIAutomationTextPattern t)
        {
            text = t.DocumentRange.GetText(20_000) ?? "";
            try { var s = t.GetSelection(); chosen = 0; for (int i = 0; i < s.Length; i++) chosen += (s.GetElement(i).GetText(20_000) ?? "").Length; } catch (COMException) { }
        }
        else if (value && e.GetCachedPattern(10002) is IUIAutomationValuePattern v) text = v.CurrentValue ?? "";
        var area = type == 50030 || frame.H > 60 * scale || text.Contains('\r') || text.Contains('\n');
        return new(area ? Cursor.Area : Cursor.Line, Agent.IsCode(Text(e.CachedName)) ? null : text, chosen, text.Length, box);
    }
    /// <summary>An app that does not answer must not hold up everything else.</summary>
    static async Task<T> Within<T>(double seconds, Func<T> f, T or)
    {
        var t = Task.Run(() => { try { return f(); } catch (Exception e) when (e is COMException or InvalidOperationException or TimeoutException or InvalidCastException or UnauthorizedAccessException or NullReferenceException or ArgumentException) { Log.Note("looking: " + e.GetType().Name); return or; } });
        return await Task.WhenAny(t, Task.Delay(TimeSpan.FromSeconds(seconds))) == t ? await t : or;
    }

    // MARK: scrolling

    public async Task<List<(Pt At, Rect Area)>> ScrollSpots(WindowInfo w, Pt? keep)
    {
        var win = w.Frame; var own = Own();
        var areas = await Within(0.3, () =>
        {
            var u = uia.Value; var found = u.ElementFromHandle(w.Handle).FindAllBuildCache(TreeScope.TreeScope_Descendants, u.CreateAndCondition(u.CreatePropertyCondition(Offscreen, false), u.CreateOrCondition(u.CreatePropertyCondition(CanScroll, true), u.CreatePropertyCondition(Type, 50030))), Wanted(Frame));
            return Enumerable.Range(0, Math.Min(40, found.Length)).Select(i => Box(found.GetElement(i).CachedBoundingRectangle).And(win)).Where(r => r is { W: > 60, H: > 60 }).ToList();
        }, []);
        areas = [.. areas.Distinct().OrderByDescending(r => r.W * r.H)]; List<(Pt At, Rect Area)> o = [];
        void Add(Pt p, Rect a) { if (win.Contains(p) && !own.Contains(p) && !o.Any(x => Math.Abs(x.At.X - p.X) + Math.Abs(x.At.Y - p.Y) < 20)) o.Add((p, a)); }
        if (keep is { } k) Add(k, areas.LastOrDefault(a => a.Contains(k)) is { Empty: false } a ? a : win);
        foreach (var a in areas.Take(3)) foreach (var x in new[] { 0.5, 0.25 }) { var n = o.Count; Add(new(a.X + a.W * x, a.MidY), a); if (o.Count > n) break; }
        Add(new(win.X + win.W * 0.6, win.MidY), win); Add(new(win.X + win.W * 0.3, win.MidY), win); return [.. o.Take(4)];
    }

    // MARK: text in pictures

    static Tongue? spoken; static OcrEngine? engine;
    static OcrEngine? Engine()
    {
        if (engine != null && spoken == Lang.Current) return engine;
        spoken = Lang.Current; var all = OcrEngine.AvailableRecognizerLanguages; var want = Zh ? new[] { "zh-Hans", "zh" } : ["en"];
        var l = want.Select(w => all.FirstOrDefault(x => x.LanguageTag.StartsWith(w, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(x => x != null);
        engine = l != null ? OcrEngine.TryCreateFromLanguage(l) : OcrEngine.TryCreateFromUserProfileLanguages(); if (engine == null) Log.Note("no text recognition on this PC"); return engine;
    }
    List<ScreenItem> Letters(WindowInfo w)
    {
        if (Engine() is not { } ocr) return [];
        var id = $"{w.Handle}|{w.Title}|{w.Frame}"; byte[] px; int pw, ph; Rect area; var scale = Native.Scale(w.Handle); var big = scale < 1.4 ? 2 : 1;
        lock (seeing)
        {
            if (canvas.Window != w.Handle || canvas.Area != w.Frame.And(canvas.Area)) canvas.Take(w.Handle, w.Frame, Own(), Lit);
            area = canvas.Changed(); if (id != textWindow || area.W * area.H > 0.5 * canvas.Area.W * canvas.Area.H) { area = canvas.Area; text = []; textWindow = id; }
            if (area.Empty) return text;
            (px, pw, ph) = canvas.Copy(area, big);
        }
        if (Math.Max(pw, ph) > OcrEngine.MaxImageDimension) return text;
        using var picture = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, pw, ph, BitmapAlphaMode.Ignore); var r = ocr.RecognizeAsync(picture).AsTask().GetAwaiter().GetResult();
        text.RemoveAll(t => t.Frame.Touches(area)); var own = Own();
        foreach (var line in r.Lines)
        {
            string s = ""; Rect box = default;
            void Close() { var t = s.Trim(); if (t.Any(char.IsLetterOrDigit) && !own.Contains(box.Center)) text.Add(new("文字", t.Head(80), box, Source.Text)); s = ""; }
            foreach (var word in line.Words)
            {
                var b = word.BoundingRect; var f = new Rect(area.X + b.X / big, area.Y + b.Y / big, b.Width / big, b.Height / big);
                if (s.Length > 0 && f.X - box.MaxX > 1.4 * Math.Max(box.H, f.H)) Close();   // far apart: two things side by side
                if (s.Length == 0) { box = f; s = word.Text; continue; }
                var tight = s[^1] > 0x2E80 && word.Text[0] > 0x2E80 || f.X - box.MaxX < 0.12 * f.H; s += (tight ? "" : " ") + word.Text;
                double x = Math.Min(box.X, f.X), y = Math.Min(box.Y, f.Y); box = new(x, y, Math.Max(box.MaxX, f.MaxX) - x, Math.Max(box.MaxY, f.MaxY) - y);
            }
            Close();
        }
        return text;
    }

    public Task<(byte[] Jpeg, Rect Area)?> Picture() => Task.Run(() =>
    {
        if (Front() is not { } w || Gate.Hidden.Contains(w.Id)) return ((byte[], Rect)?)null;
        lock (seeing) { canvas.Take(w.Handle, w.Frame, Own(), Lit); return canvas.Area.Empty ? null : (canvas.Jpeg(1280), canvas.Area); }
    });
}

/// <summary>The latest picture of the front window, and which parts of it have changed.</summary>
sealed unsafe class Shot
{
    const int Cols = 32, Rows = 20;
    public nint Window { get; private set; } public Rect Area { get; private set; }
    public readonly HashSet<int> Touched = [];   // tiles that changed since the last mark
    nint dc, map, old; uint* bits; int w, h; readonly ulong[] whole = new ulong[Cols * Rows], inner = new ulong[Cols * Rows]; bool fresh = true, lit; Rect own; readonly HashSet<int> dirty = [];

    public void Clear() { if (dc != 0) { Native.SelectObject(dc, old); Native.DeleteObject(map); Native.DeleteDC(dc); } dc = map = 0; bits = null; w = h = 0; Window = 0; Area = default; Touched.Clear(); dirty.Clear(); fresh = true; }
    /// <summary>Takes a new picture; true when something has changed.</summary>
    public bool Take(nint window, Rect frame, Rect ours, bool light)
    {
        var all = new Rect(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79)); var r = frame.And(all); if (r.Empty) return false;
        var screen = Native.GetDC(0); if (screen == 0) return false;
        try
        {
            if (bits == null || w != (int)r.W || h != (int)r.H)
            {
                Clear(); w = (int)r.W; h = (int)r.H; dc = Native.CreateCompatibleDC(screen); map = Native.CreateDIBSection(screen, new() { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 }, 0, out var p, 0, 0); if (map == 0) { Native.DeleteDC(dc); dc = 0; return false; }
                bits = (uint*)p; old = Native.SelectObject(dc, map);
            }
            if (Window != window || Area != r) { fresh = true; Window = window; Area = r; }
            if (!Native.BitBlt(dc, 0, 0, w, h, screen, (int)r.X, (int)r.Y, 0x00CC0020)) return false;   // fails while the screen is locked
        }
        finally { Native.ReleaseDC(0, screen); }
        // The light around the window would count as a change all the time, and so would our own clock.
        var band = (int)(60 * Native.Scale(window)); int ox = (int)(ours.X - r.X), oy = (int)(ours.Y - r.Y), or = (int)(ours.MaxX - r.X), ob = (int)(ours.MaxY - r.Y); var moved = ours != own; var was = own; own = ours;
        ulong* a = stackalloc ulong[Cols * Rows], b = stackalloc ulong[Cols * Rows]; for (int i = 0; i < Cols * Rows; i++) a[i] = b[i] = 1469598103934665603;
        for (int y = 0; y < h; y += 8)
        {
            var row = bits + (long)y * w; var t = y * Rows / h * Cols; var edgeY = y < band || y >= h - band; var inY = y >= oy && y < ob;
            for (int x = 0; x < w; x += 8)
            {
                if (inY && x >= ox && x < or) continue;
                var i = t + x * Cols / w; var v = row[x] & 0x00F8F8F8u; a[i] = (a[i] ^ v) * 1099511628211; if (!edgeY && x >= band && x < w - band) b[i] = (b[i] ^ v) * 1099511628211;
            }
        }
        var changed = false; var dim = light || lit; lit = light;
        for (int i = 0; i < Cols * Rows; i++)
        {
            if (fresh || (dim ? inner[i] != b[i] : whole[i] != a[i]) && !(moved && (Tile(i).Touches(was) || Tile(i).Touches(ours)))) { Touched.Add(i); dirty.Add(i); changed = true; }
            whole[i] = a[i]; inner[i] = b[i];
        }
        fresh = false; return changed;
    }
    Rect Tile(int i) { double tw = Area.W / Cols, th = Area.H / Rows; return new(Area.X + i % Cols * tw, Area.Y + i / Cols * th, tw, th); }
    /// <summary>Share of the rows inside an area with a change since the last mark. Scrolling touches most rows even on a sparse page; a hover or a caret touches one or two.</summary>
    public double Share(Rect area)
    {
        var inside = Enumerable.Range(0, Cols * Rows).Where(i => area.Contains(Tile(i).Center)).ToList(); var rows = inside.Select(i => i / Cols).Distinct().Count();
        return rows == 0 ? 0 : (double)inside.Where(Touched.Contains).Select(i => i / Cols).Distinct().Count() / rows;
    }
    /// <summary>How much of an area has changed altogether. A scroll bar that lights up touches every row, but hardly any of the area.</summary>
    public double Part(Rect area) { var inside = Enumerable.Range(0, Cols * Rows).Where(i => area.Contains(Tile(i).Center)).ToList(); return inside.Count == 0 ? 0 : (double)inside.Count(Touched.Contains) / inside.Count; }
    /// <summary>The part that changed since this was last asked.</summary>
    public Rect Changed()
    {
        if (dirty.Count == 0) return default;
        double x = double.MaxValue, y = x, r = double.MinValue, b = r; foreach (var t in dirty.Select(Tile)) { x = Math.Min(x, t.X); y = Math.Min(y, t.Y); r = Math.Max(r, t.MaxX); b = Math.Max(b, t.MaxY); }
        dirty.Clear(); return new Rect(x, y, r - x, b - y).Grow(12).And(Area);
    }
    /// <summary>A part of the picture, twice as large if wished: small letters are read much better that way.</summary>
    public (byte[] Px, int W, int H) Copy(Rect part, int big)
    {
        int x0 = (int)(part.X - Area.X), y0 = (int)(part.Y - Area.Y), cw = Math.Min((int)part.W, w - x0), ch = Math.Min((int)part.H, h - y0); var o = new byte[cw * big * ch * big * 4];
        fixed (byte* p = o)
        {
            var q = (uint*)p;
            if (big == 1) { for (int y = 0; y < ch; y++) Buffer.MemoryCopy(bits + (long)(y0 + y) * w + x0, q + (long)y * cw, cw * 4, cw * 4); }
            else for (int y = 0; y < ch * 2; y++)
            {
                uint* r0 = bits + (long)(y0 + y / 2) * w + x0, r1 = y % 2 == 1 && y / 2 + 1 < ch ? r0 + w : r0; var d = q + (long)y * cw * 2;
                for (int x = 0; x < cw; x++)
                {
                    uint m = Mean(r0[x], r1[x]), n = x + 1 < cw ? Mean(r0[x + 1], r1[x + 1]) : m; d[2 * x] = m; d[2 * x + 1] = Mean(m, n);
                }
            }
        }
        return (o, cw * big, ch * big);
    }
    static uint Mean(uint a, uint b) => (a & b) + (((a ^ b) & 0xFEFEFEFEu) >> 1);
    public byte[] Jpeg(int side)
    {
        using var full = new System.Drawing.Bitmap(w, h, w * 4, PixelFormat.Format32bppRgb, (nint)bits); var k = Math.Min(1, (double)side / Math.Max(w, h)); int nw = Math.Max(1, (int)(w * k)), nh = Math.Max(1, (int)(h * k));
        using var small = new System.Drawing.Bitmap(nw, nh, PixelFormat.Format24bppRgb); using (var g = System.Drawing.Graphics.FromImage(small)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.DrawImage(full, 0, 0, nw, nh); }
        using var m = new MemoryStream(); using var q = new EncoderParameters(1); q.Param[0] = new(System.Drawing.Imaging.Encoder.Quality, 72L); small.Save(m, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), q); return m.ToArray();
    }
}
