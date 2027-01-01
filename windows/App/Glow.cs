using System.Windows.Threading;

namespace VoiceDive;

/// <summary>
/// A soft blue light along the inside edge of the front window while the app is at work in it.
/// Clicks pass through it and it never takes the keyboard.
/// </summary>
sealed unsafe class Glow
{
    const double Depth = 58, Most = 1, Least = 0.78; readonly Func<WindowInfo?> front; readonly Func<nint> above; readonly Action<bool> lit; readonly nint handle; readonly DispatcherTimer timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    bool wanted; double since, strength, looked, until; (int X, int Y, int W, int H, int R) shape; int painting; byte shown;

    /// <param name="above">The small window, which the light never covers.</param>
    /// <param name="lit">Told when the light goes on and off.</param>
    public Glow(Func<WindowInfo?> front, Func<nint> above, Action<bool> lit)
    {
        this.front = front; this.above = above; this.lit = lit; timer.Tick += (_, _) => Step();
        handle = Native.CreateWindowEx(0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000, "Static", null, 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0);   // layered, lets clicks through, on top, not in the task list, never active
    }
    public void Show() { if (!wanted) { wanted = true; since = Clock.Now; } until = double.MaxValue; if (!timer.IsEnabled) { looked = 0; lit(true); timer.Start(); } }
    /// <summary>A quick action still shows long enough to be noticed.</summary>
    public void Hide() { if (!wanted) return; wanted = false; until = Math.Max(Clock.Now + 0.15, since + 0.9); }

    void Step()
    {
        var now = Clock.Now; if (now - looked > 0.08) { looked = now; Follow(); }
        strength = now < until ? Math.Min(1, strength + 0.033 / 0.22) : Math.Max(0, strength - 0.033 / 0.45);
        if (strength <= 0 && now >= until) { timer.Stop(); Alpha(0); Native.ShowWindow(handle, 0); shape = default; lit(false); return; }
        var breath = Look.Steady ? Most : (Most + Least) / 2 + (Most - Least) / 2 * Math.Cos((now - since) * Math.PI / 1.5); Alpha((byte)(255 * strength * strength * (3 - 2 * strength) * breath));
    }
    void Alpha(byte a) { if (a == shown) return; shown = a; var b = new Native.BLEND { Alpha = a, Format = 1 }; Native.UpdateLayeredWindow(handle, 0, null, null, 0, null, 0, &b, 2); }
    void Follow()
    {
        if (front() is not { } w || painting > 0) return;
        var all = new Rect(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79)); var f = w.Frame.And(all); if (f.Empty) return;
        var s = Native.Scale(w.Handle); var r = Native.IsZoomed(w.Handle) || Environment.OSVersion.Version.Build < 22000 ? 0 : (int)(8 * s); var n = ((int)f.X, (int)f.Y, (int)f.W, (int)f.H, r); if (n == shape) return;
        if (n.Item3 == shape.W && n.Item4 == shape.H && r == shape.R) { shape = n; Native.SetWindowPos(handle, above(), n.Item1, n.Item2, 0, 0, 0x0001 | 0x0010); return; }
        painting++; var ui = Dispatcher.CurrentDispatcher;
        Task.Run(() => Paint(n.Item3, n.Item4, r, s)).ContinueWith(t => ui.BeginInvoke(() => { painting--; if (t.IsCompletedSuccessfully && timer.IsEnabled) { Put(t.Result, n); shape = n; } }));
    }
    void Put(uint[] px, (int X, int Y, int W, int H, int R) n)
    {
        var screen = Native.GetDC(0); var dc = Native.CreateCompatibleDC(screen); var map = Native.CreateDIBSection(screen, new() { Size = 40, W = n.W, H = -n.H, Planes = 1, Bits = 32 }, 0, out var p, 0, 0);
        if (map != 0)
        {
            fixed (uint* q = px) Buffer.MemoryCopy(q, (void*)p, px.LongLength * 4, px.LongLength * 4); var old = Native.SelectObject(dc, map);
            var at = new Native.POINT { X = n.X, Y = n.Y }; var size = new Native.SIZE { W = n.W, H = n.H }; var from = default(Native.POINT); var b = new Native.BLEND { Alpha = shown, Format = 1 };
            Native.UpdateLayeredWindow(handle, screen, &at, &size, dc, &from, 0, &b, 2); Native.SelectObject(dc, old); Native.DeleteObject(map); Native.SetWindowPos(handle, above(), n.X, n.Y, n.W, n.H, 0x0010 | 0x0040);
        }
        Native.DeleteDC(dc); Native.ReleaseDC(0, screen);
    }
    static readonly (int R, int G, int B)[] colours = [(15, 140, 255), (61, 173, 255), (143, 217, 255), (61, 173, 255), (15, 140, 255), (5, 120, 250), (15, 140, 255), (61, 173, 255), (15, 140, 255), (5, 120, 250), (15, 140, 255)];
    /// <summary>How strong the light is, by distance from the edge: a fine bright line, then a long soft fade. Its blue changes a little on the way around.</summary>
    static uint[] Paint(int w, int h, int radius, double scale)
    {
        var px = new uint[w * h]; var depth = Depth * scale; int band = (int)depth; var soft = new double[band + 2]; for (int i = 0; i < soft.Length; i++) soft[i] = Math.Pow(1 - Math.Min(1, (i + 0.5) / depth), 2.6);
        Parallel.For(0, h, y =>
        {
            int ey = Math.Min(y, h - 1 - y);
            for (int x = 0; x < w; x++)
            {
                int ex = Math.Min(x, w - 1 - x); if (ex > band && ey > band) { x = w - 1 - band - 1; continue; }
                double d = ex < radius && ey < radius ? radius - Math.Sqrt((radius - ex - 0.5) * (radius - ex - 0.5) + (radius - ey - 0.5) * (radius - ey - 0.5)) : Math.Min(ex, ey) + 0.5; if (d <= -0.5) continue;
                var far = Math.Max(d, 0) / (1.6 * scale); var a = Math.Min(1, 0.62 * (1 - (1 - soft[Math.Min(ex, band + 1)]) * (1 - soft[Math.Min(ey, band + 1)])) + 0.38 * Math.Exp(-far * far)) * Math.Clamp(d + 0.5, 0, 1); if (a < 0.004) continue;
                var turn = (Math.Atan2(y - h / 2.0, x - w / 2.0) / (2 * Math.PI) + 0.5) * 10; var i = Math.Min(9, (int)turn); var t = turn - i; var (c, n) = (colours[i], colours[i + 1]); uint M(int p, int q) => (uint)((p + (q - p) * t) * a);
                px[y * w + x] = (uint)(a * 255) << 24 | M(c.R, n.R) << 16 | M(c.G, n.G) << 8 | M(c.B, n.B);
            }
        });
        return px;
    }
}
