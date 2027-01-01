using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VoiceDive;

/// <summary>The shapes and colours shared by the small window, the welcome window and the icon beside the clock.</summary>
static class Look
{
    public static Color Of(uint h, double a = 1) => Color.FromArgb((byte)(a * 255), (byte)(h >> 16), (byte)(h >> 8), (byte)h);
    public static SolidColorBrush Brush(uint h, double a = 1) { var b = new SolidColorBrush(Of(h, a)); b.Freeze(); return b; }
    public static readonly Color Blue = Of(0x0F8CFF), Sky = Of(0x5CBDFF), Deep = Of(0x0566EB);
    public static readonly FontFamily Words = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei"), Titles = new("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI, Microsoft YaHei"), Signs = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    /// <summary>The five bars of the app icon: how far each one reaches above and below the water line, as a share of the whole height.</summary>
    static readonly (double Up, double Down)[] bars = [.. new[] { (58, 62), (128, 140), (196, 372), (128, 140), (58, 62) }.Select(b => (b.Item1 / 568.0, b.Item2 / 568.0))];
    public const double Water = 196 / 568.0, Gap = 120 / 568.0, Thick = 66 / 568.0;
    public static System.Windows.Rect Bar(int i, double size, double h, double mid, double top)
    {
        double w = Thick * size, up = Math.Max(w / 2, bars[i].Up * size * h), down = Math.Max(w / 2, bars[i].Down * size * h); return new(mid + (i - 2) * Gap * size - w / 2, top + Water * size - up, w, up + down);
    }
    public static TextBlock Text(string s, double size, Brush? c = null, FontWeight? w = null, bool wrap = false) { var t = new TextBlock { Text = s, FontSize = size, FontWeight = w ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap }; if (c != null) t.Foreground = c; return t; }
    public static TextBlock Sign(string glyph, double size) => new() { Text = glyph, FontFamily = Signs, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    public static StackPanel Row(double gap, params UIElement[] l) => Stack(Orientation.Horizontal, gap, l);
    public static StackPanel Column(double gap, params UIElement[] l) => Stack(Orientation.Vertical, gap, l);
    static StackPanel Stack(Orientation o, double gap, UIElement[] l) { var s = new StackPanel { Orientation = o }; for (int i = 0; i < l.Length; i++) { if (i > 0 && l[i] is FrameworkElement e && gap > 0) e.Margin = o == Orientation.Horizontal ? new(gap + e.Margin.Left, e.Margin.Top, e.Margin.Right, e.Margin.Bottom) : new(e.Margin.Left, gap + e.Margin.Top, e.Margin.Right, e.Margin.Bottom); s.Children.Add(l[i]); } return s; }
    public static void Show(this UIElement e, bool yes) => e.Visibility = yes ? Visibility.Visible : Visibility.Collapsed;

    static ControlTemplate Face(double radius) => (ControlTemplate)XamlReader.Parse($$"""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid x:Name="all" Background="Transparent">
            <Border CornerRadius="{{radius}}" Background="{TemplateBinding Background}"/>
            <Border x:Name="over" CornerRadius="{{radius}}" Background="{TemplateBinding Foreground}" Opacity="0"/>
            <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="over" Property="Opacity" Value="0.1"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="over" Property="Opacity" Value="0.1"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="over" Property="Opacity" Value="0.2"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="all" Property="Opacity" Value="0.4"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static readonly Dictionary<double, ControlTemplate> faces = [];
    public static Button Press(object content, double height, double radius, Thickness pad, Brush fill, Brush ink, string name, Action f)
    {
        if (!faces.TryGetValue(radius, out var t)) faces[radius] = t = Face(radius);
        var b = new Button { Template = t, Content = content, Height = height, Padding = pad, Background = fill, Foreground = ink, Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = null }; AutomationProperties.SetName(b, name); b.Click += (_, _) => f(); return b;
    }
    /// <summary>A round button without a frame until the pointer is on it.</summary>
    public static Button Dot(string glyph, string name, Brush ink, Action f) { var b = Press(Sign(glyph, 13), 26, 13, default, Brushes.Transparent, ink, name, f); b.Width = 26; b.ToolTip = name; return b; }
    /// <summary>A button in the small window.</summary>
    public static Button Chip(string s, bool strong, Brush ink, Brush quiet, Action f) => Press(Text(s, 12, null, FontWeights.SemiBold), 26, 13, new(13, 0, 13, 1), strong ? new SolidColorBrush(Blue) : quiet, strong ? Brushes.White : ink, s, f);
    /// <summary>A button of the welcome window.</summary>
    public static Button Pill(string s, bool quiet, Action f) => quiet ? Press(Text(s, 13, null, FontWeights.SemiBold), 30, 15, new(14, 0, 14, 1), Brush(0xFFFFFF, 0.18), Brushes.White, s, f) : Press(Text(s, 15, null, FontWeights.SemiBold), 42, 21, new(28, 0, 28, 1), Brushes.White, Brush(0x053366), s, f);
    public static Button Plain(string s, double size, double strength, Action f) => Press(Text(s, size), 28, 8, new(8, 0, 8, 1), Brushes.Transparent, Brush(0xFFFFFF, strength), s, f);
    /// <summary>A key as it looks on the keyboard.</summary>
    public static Border Key(string s, Brush ink, bool big = false)
    {
        var c = ((SolidColorBrush)ink).Color; SolidColorBrush Tint(double a) => new(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B));
        return new() { CornerRadius = new(big ? 12 : 5.5), MinWidth = big ? 56 : 20, MinHeight = big ? 48 : 19, Padding = new(big ? 16 : 6, 0, big ? 16 : 6, 1), Background = Tint(big ? 0.14 : 0.07), BorderBrush = Tint(big ? 0.28 : 0.14), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = s, Foreground = ink, FontSize = big ? 19 : 11, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
    }
    public static bool Steady => !SystemParameters.ClientAreaAnimation;
    /// <summary>The app's sign for the area beside the clock; quieter when no session is open.</summary>
    public static System.Drawing.Icon Tray(bool on, int size, bool dark)
    {
        using var b = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb); using (var g = System.Drawing.Graphics.FromImage(b))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using var ink = new System.Drawing.SolidBrush(on ? System.Drawing.Color.FromArgb(0x1E, 0x96, 0xFF) : dark ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(0x20, 0x20, 0x20));
            for (int i = 0; i < 5; i++) { var r = Bar(i, size, on ? 1 : 0.62, size / 2.0, on ? 0 : size * 0.15); using var p = new System.Drawing.Drawing2D.GraphicsPath(); float d = (float)r.Width, x = (float)r.X, y = (float)r.Y, h = (float)r.Height; p.AddArc(x, y, d, d, 180, 180); p.AddArc(x, y + h - d, d, d, 0, 180); p.CloseFigure(); g.FillPath(ink, p); }
        }
        return System.Drawing.Icon.FromHandle(b.GetHicon());
    }
}

/// <summary>The app icon's sound wave, alive: it follows the voice while listening and runs along while thinking.</summary>
sealed class Wave : FrameworkElement
{
    public enum Motions { Still, Calm, Voice, Run, Work, Flat }
    readonly DispatcherTimer timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) }; readonly double[] now = [1, 1, 1, 1, 1]; readonly bool white; int settled; Motions motion;
    public Func<float> Loud = () => 0;
    public Motions Motion { get => motion; set { if (motion == value) return; motion = value; Go(); } }
    public Wave(double w, double h, bool white = false, Motions m = Motions.Still) { Width = w; Height = h; this.white = white; motion = m; VerticalAlignment = VerticalAlignment.Center; timer.Tick += (_, _) => Step(); IsVisibleChanged += (_, _) => Go(); }
    void Go()
    {
        settled = 0; if (!IsVisible || motion == Motions.Still || Look.Steady) { timer.Stop(); Array.Fill(now, motion == Motions.Flat ? 0.12 : 1); InvalidateVisual(); } else timer.Start();
    }
    void Step()
    {
        double t = Clock.Now, v = Loud(), far = 0;
        for (int i = 0; i < 5; i++) { var g = At(motion, i, t, v); now[i] += (g - now[i]) * (g > now[i] ? 0.45 : 0.2); far = Math.Max(far, Math.Abs(g - now[i])); }
        InvalidateVisual(); if (motion == Motions.Flat) { settled = far < 0.004 ? settled + 1 : 0; if (settled > 3) timer.Stop(); }   // nothing left to move
    }
    static double At(Motions m, int i, double t, double v) => m switch
    {
        Motions.Flat => 0.12, Motions.Calm => 0.72 + 0.2 * Math.Sin(t * 1.5 - i * 0.75), Motions.Voice => 0.36 + 0.06 * Math.Sin(t * 2.2 - i * 0.8) + v * (0.62 + 0.28 * Math.Sin(t * 13 + i * 2.1)),
        Motions.Run => 0.3 + 0.62 * Math.Pow(Math.Max(0, Math.Sin(t * 5.2 - i * 0.85)), 2), Motions.Work => 0.78 + 0.22 * Math.Sin(t * 7 - i * 1.1), _ => 1,
    };
    protected override void OnRender(DrawingContext d)
    {
        double s = Math.Min(ActualHeight, ActualWidth / 0.96); if (s <= 0) return;
        Brush b = motion == Motions.Flat && !white ? Look.Brush(0x8A94A0) : new LinearGradientBrush(white ? [new(Look.Of(0xFFFFFF, 0.72), 0), new(Look.Of(0xFFFFFF), 1)] : [new(Look.Sky, 0), new(Look.Blue, 0.5), new(Look.Deep, 1)], new Point(0, 0), new Point(0, ActualHeight)) { MappingMode = BrushMappingMode.Absolute };
        // Short bars sit in the middle; only at full height does the wave hang from the water line as in the icon.
        for (int i = 0; i < 5; i++) { var r = Look.Bar(i, s, now[i], ActualWidth / 2, (ActualHeight - s) / 2 + (0.5 - Look.Water) * s * (1 - now[2])); d.DrawRoundedRectangle(b, null, r, r.Width / 2, r.Width / 2); }
    }
}

/// <summary>Deep water with a slow swell, behind the welcome window.</summary>
sealed class Ocean : Grid
{
    public Ocean()
    {
        ClipToBounds = true; Background = new LinearGradientBrush([new(Look.Of(0x2196D2), 0), new(Look.Of(0x0F5E9E), 0.42), new(Look.Of(0x06264C), 0.8), new(Look.Of(0x031730), 1)], new Point(0.5, 0), new Point(0.5, 1));
        Light(0x3DB8EC, 0.75, 620, -0.05, -0.35, 70, 34, 13); Light(0x1C8FCB, 0.6, 560, 0.62, 0.02, -80, 50, 17); Light(0x0B4F8C, 0.9, 700, -0.3, 0.5, 90, -40, 21); Light(0x0A3A78, 0.7, 520, 0.55, 0.62, -60, -46, 15);
    }
    void Light(uint c, double a, double size, double x, double y, double dx, double dy, double s)
    {
        var move = new TranslateTransform(x * 640, y * 560); var e = new Ellipse { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransform = move, IsHitTestVisible = false, Fill = new RadialGradientBrush([new(Look.Of(c, a), 0), new(Look.Of(c, a * 0.45), 0.5), new(Look.Of(c, 0), 1)]) };
        Children.Add(e); if (Look.Steady) return;
        void Run(DependencyProperty p, double from, double by, double d) { var n = new DoubleAnimation(from, from + by, TimeSpan.FromSeconds(d)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(n, 24); move.BeginAnimation(p, n); }
        Run(TranslateTransform.XProperty, x * 640, dx, s); Run(TranslateTransform.YProperty, y * 560, dy, s * 0.77);
    }
}
