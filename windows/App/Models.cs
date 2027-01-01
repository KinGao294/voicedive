using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static VoiceDive.Lang;
using static VoiceDive.Look;

namespace VoiceDive;

/// <summary>Choose a provider, or try and save a draft. Closing or changing the draft invalidates its test.</summary>
sealed class Models : Window
{
    readonly Profiles profiles;
    readonly Action connect;
    readonly StackPanel page = new() { Margin = new(26, 22, 26, 22) };
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly TextBlock status = Text("", 13, null, FontWeights.Medium, true);
    CancellationTokenSource? testing;
    static readonly Brush ink = Brush(0x122840), muted = Brush(0x475F77), blue = Brush(0x0566CF), pale = Brush(0xE4EFFC);

    public Models(Profiles profiles, Action connect)
    {
        this.profiles = profiles; this.connect = connect;
        Title = L("模型配置", "Models") + " · VoiceDive";
        Width = 540; Height = Math.Min(660, SystemParameters.WorkArea.Height); MinWidth = 465; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Words; FontSize = 14; Foreground = ink; Background = Brush(0xF6F9FD);
        Content = scroll; scroll.Background = Background; scroll.Content = page;
        Closed += (_, _) => Forget();
        List();
    }

    static Button ActionButton(string label, Action click, bool primary = false) =>
        Press(Text(label, 14, null, FontWeights.SemiBold), 36, 10, new(14, 0, 14, 0), primary ? blue : pale, primary ? Brushes.White : blue, label, click);

    void Add(FrameworkElement e, double top = 12)
    {
        e.Margin = new(0, top, 0, 0); page.Children.Add(e);
    }
    void Start(string title)
    {
        Forget(); page.Children.Clear(); scroll.ScrollToTop();
        Add(Text(title, 24, ink, FontWeights.SemiBold), 0);
    }
    void Forget() { testing?.Cancel(); testing = null; status.Text = ""; }
    void Tell(string words, bool good = false)
    {
        status.Foreground = good ? Brush(0x09714A) : Brush(0xAB2B27); status.Text = words;
        status.BringIntoView();
    }
    void Done(bool saved)
    {
        if (!saved) { Tell(L("配置未保存，请检查文件权限后重试。", "Could not save settings. Check file permissions and retry.")); return; }
        List();
    }

    void List()
    {
        Start(L("模型配置", "Models"));
        if (profiles.Unreadable)
        {
            Add(Text(L("无法读取 models.dat。为保护原配置，已暂停模型连接和写入。请检查文件和 Windows 用户。", "Cannot read models.dat. Connections and edits are paused. Check the file and Windows account."), 14, muted, null, true)); return;
        }
        Add(Text(L("默认使用 OpenRouter。也可以添加兼容 OpenAI 的服务或本机模型。", "OpenRouter is the default. You can also add an OpenAI-compatible service or a model running on this PC."), 14, muted, null, true));
        void Entry(ApiProfile? p)
        {
            bool active = profiles.Active == p?.Id;
            var row = new DockPanel();
            void Right(Button b) { DockPanel.SetDock(b, Dock.Right); b.Margin = new(6, 0, 0, 0); row.Children.Add(b); }
            if (p != null) Right(ActionButton(L("编辑", "Edit"), () => Edit(p)));
            if (!active) Right(ActionButton(L("使用", "Use"), () => Done(profiles.Choose(p))));
            else if (p == null) Right(ActionButton(L("连接设置", "Connection"), connect));
            var name = Text(p?.Model ?? "OpenRouter", 16, ink, FontWeights.SemiBold);
            var host = Text((active ? L("✓ 当前使用   ", "✓ Selected   ") : "") + (p?.Root.Authority ?? L("默认", "Default")), 13, active ? blue : muted);
            name.TextTrimming = host.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = p?.Model; host.ToolTip = p?.Address;
            row.Children.Add(Column(3, name, host));
            Add(new Border { Background = Brushes.White, CornerRadius = new(12), Padding = new(15), Child = row });
        }
        Entry(null);
        foreach (var p in profiles.Items) Entry(p);
        Add(ActionButton(L("添加模型", "Add model"), () => Edit(null), true), 20);
        Add(status);
    }

    void Edit(ApiProfile? old)
    {
        Start(old == null ? L("添加模型", "Add model") : L("编辑模型", "Edit model"));
        var providers = new (string Name, string Address)[]
        {
            (L("自定义", "Custom"), ""), ("DeepSeek", "https://api.deepseek.com/v1"),
            (L("通义千问（阿里云百炼）", "Qwen (Alibaba Cloud, China)"), "https://dashscope.aliyuncs.com/compatible-mode/v1"),
            (L("Kimi（月之暗面）", "Kimi (Moonshot, China)"), "https://api.moonshot.cn/v1"),
            (L("智谱", "Zhipu (China)"), "https://open.bigmodel.cn/api/paas/v4"),
            (L("硅基流动", "SiliconFlow (China)"), "https://api.siliconflow.cn/v1"),
            ("OpenAI", "https://api.openai.com/v1"), ("Ollama", "http://localhost:11434/v1"), ("LM Studio", "http://localhost:1234/v1")
        };
        void Field(string label, Control input)
        {
            Add(Text(label, 13, muted, FontWeights.SemiBold)); AutomationProperties.SetName(input, label);
            input.Height = 34; input.Padding = new(8, 0, 8, 0); input.VerticalContentAlignment = VerticalAlignment.Center;
            input.BorderBrush = Brush(0xBCCDE0); Add(input, 4);
        }
        var preset = new ComboBox { ItemsSource = providers.Select(p => p.Name), SelectedIndex = Math.Max(0, Array.FindIndex(providers, p => p.Address == old?.Address)) };
        var address = new TextBox { Text = old?.Address ?? "", ToolTip = "https://api.example.com/v1" };
        var model = new TextBox { Text = old?.Model ?? "" };
        var key = new PasswordBox();
        var images = new CheckBox { Foreground = ink, Content = L("允许向此服务发送截图", "Allow screenshots for this service"), IsChecked = old?.Images == true };
        Field(L("常用服务", "Provider preset"), preset); Field("Base URL", address); Field(L("模型名", "Model ID"), model); Field("API Key", key);
        var hint = Text("", 12, muted, null, true); Add(hint, 4); Add(images, 14);
        void Hint() => hint.Text = old?.HasKey == true && old.SameServer(address.Text)
            ? L("留空沿用已保存的密钥。", "Leave blank to keep the saved key.")
            : L("本机可留空。切换服务器后需重新填写密钥。", "Optional on this PC. Enter a new key when changing servers.");
        Hint();
        Add(Text(L("使用时会发送语音转写、屏幕文字和记忆，不上传录音。测试只发模拟界面文字，可能消耗少量额度。", "During use, transcripts, screen text and memory go to this service. Audio stays here. Testing sends only a fictional screen as text and may use a few tokens."), 13, muted, null, true));
        bool sure = false;
        Button test = null!, remove = null!;
        test = ActionButton(L("测试连接", "Test connection"), () => _ = Try());
        remove = ActionButton(L("删除", "Delete"), Delete);
        void Changed()
        {
            Forget(); test.IsEnabled = true;
            if (sure) Confirm(false);
        }
        preset.SelectionChanged += (_, _) => { if (preset.SelectedIndex > 0) address.Text = providers[preset.SelectedIndex].Address; };
        address.TextChanged += (_, _) =>
        {
            Changed(); key.Clear(); images.IsChecked = false; Hint();
            if (preset.SelectedIndex >= 0 && address.Text != providers[preset.SelectedIndex].Address) preset.SelectedIndex = 0;
        };
        model.TextChanged += (_, _) => Changed(); key.PasswordChanged += (_, _) => Changed();
        images.Checked += (_, _) => Changed(); images.Unchecked += (_, _) => Changed();
        ApiProfile? Draft()
        {
            Changed();
            try { return ApiProfile.Create(address.Text, model.Text, key.Password, images.IsChecked == true, old); }
            catch (ArgumentException e) { Tell(e.Message); return null; }
        }
        async Task Try()
        {
            if (Draft() is not { } p) return;
            using var cts = testing = new CancellationTokenSource(); test.IsEnabled = false;
            status.Foreground = muted; status.Text = L("正在测试…", "Testing…");
            try
            {
                var result = await Brain.Test(p, cts.Token);
                if (testing == cts) Tell(result.Words, result.Good);
            }
            catch (OperationCanceledException) { }
            finally { if (testing == cts) { testing = null; test.IsEnabled = true; } }
        }
        void Confirm(bool yes)
        {
            sure = yes;
            var label = yes ? L("确认删除", "Confirm delete") : L("删除", "Delete");
            remove.Content = Text(label, 14); AutomationProperties.SetName(remove, label);
        }
        void Delete()
        {
            Forget(); test.IsEnabled = true;
            if (sure) Done(profiles.Remove(old!));
            else Confirm(true);
        }
        var buttons = new WrapPanel();
        void Button(Button b) { b.Margin = new(0, 0, 7, 5); buttons.Children.Add(b); }
        Button(ActionButton(L("保存并使用", "Save and use"), () => { if (Draft() is { } p) Done(profiles.Save(p)); }, true));
        Button(test); Button(ActionButton(L("返回", "Back"), List)); if (old != null) Button(remove);
        Add(buttons, 18); Add(status, 5);
    }
}
