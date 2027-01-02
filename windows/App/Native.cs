using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace VoiceDive;

/// <summary>The functions of Windows that .NET does not offer itself.</summary>
static unsafe partial class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public readonly Rect Box => new(L, T, R - L, B - T); }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint Window; public uint Message; public nint W, L; public uint Time; public POINT At; }
    [StructLayout(LayoutKind.Sequential)] public struct KEY { public uint Code, Scan, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint Kind; public DATA Data; }
    [StructLayout(LayoutKind.Explicit)] public struct DATA { [FieldOffset(0)] public MOUSE Mouse; [FieldOffset(0)] public KEYS Keys; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSE { public int X, Y; public int Data; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYS { public ushort Code, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int Size, W, H; public short Planes, Bits; public int Compression, Bytes, X, Y, Used, Important; public int Colour; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWDEVICE { public ushort Page, Usage; public uint Flags; public nint Window; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWMOUSE { public uint Type, Size; public nint Device, W; public ushort Flags; public ushort Gap; public ushort Buttons, Data; public uint Raw; public int X, Y; public uint Extra; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct CREDENTIAL { public uint Flags, Type; public char* Target, Comment; public long Written; public int Size; public byte* Blob; public uint Persist, Count; public nint Attributes; public char* Alias, User; }

    public delegate nint Hook(int code, nint w, nint l);
    public delegate bool Each(nint window, nint l);

    [LibraryImport("user32", EntryPoint = "SetWindowsHookExW")] public static partial nint SetWindowsHookEx(int kind, nint f, nint module, uint thread);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnhookWindowsHookEx(nint h);
    [LibraryImport("user32")] public static partial nint CallNextHookEx(nint h, int code, nint w, nint l);
    [LibraryImport("user32", EntryPoint = "GetMessageW")] public static partial int GetMessage(out MSG m, nint w, uint from, uint to);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(in MSG m);
    [LibraryImport("user32")] public static partial nuint SetTimer(nint w, nuint id, uint ms, nint f);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool KillTimer(nint w, nuint id);
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint GetModuleHandle(string? name);
    [LibraryImport("user32")] public static partial short GetAsyncKeyState(int k);
    [LibraryImport("user32", EntryPoint = "MapVirtualKeyW")] public static partial uint MapVirtualKey(uint code, uint how);
    [LibraryImport("user32", SetLastError = true)] public static partial uint SendInput(uint n, INPUT* i, int size);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out POINT p);
    [LibraryImport("user32")] public static partial int GetSystemMetrics(int i);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool BringWindowToTop(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool ShowWindow(nint w, int how);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsZoomed(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsHungAppWindow(nint w);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(nint w, out RECT r);
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint w, out int pid);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool AttachThreadInput(uint a, uint b, [MarshalAs(UnmanagedType.Bool)] bool on);
    [LibraryImport("user32", EntryPoint = "GetWindowTextW")] internal static partial int GetWindowText(nint w, char* s, int n);
    [LibraryImport("user32", EntryPoint = "GetClassNameW")] internal static partial int GetClassName(nint w, char* s, int n);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool EnumWindows(nint f, nint l);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool EnumChildWindows(nint w, nint f, nint l);
    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")] public static partial nint GetWindowLongPtr(nint w, int i);
    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW")] public static partial nint SetWindowLongPtr(nint w, int i, nint v);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32")] public static partial nint GetDC(nint w);
    [LibraryImport("user32")] public static partial int ReleaseDC(nint w, nint dc);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool UpdateLayeredWindow(nint w, nint dst, POINT* at, SIZE* size, nint src, POINT* from, uint key, BLEND* b, uint flags);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateWindowEx(uint ex, string cls, string? title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint module, nint p);
    [LibraryImport("user32")] public static partial nint MonitorFromWindow(nint w, uint how);
    [LibraryImport("user32")] public static partial nint MonitorFromPoint(POINT p, uint how);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterRawInputDevices(RAWDEVICE* d, uint n, uint size);
    [LibraryImport("user32")] public static partial uint GetRawInputData(nint raw, uint what, void* data, ref uint size, uint header);
    [LibraryImport("user32", EntryPoint = "SendNotifyMessageW", StringMarshalling = StringMarshalling.Utf16)][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SendNotifyMessage(nint w, uint m, nint wp, string l);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool AllowSetForegroundWindow(int pid);
    [LibraryImport("user32", EntryPoint = "PostMessageW")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostMessage(nint w, uint m, nint wp, nint l);
    [LibraryImport("shcore")] public static partial int GetDpiForMonitor(nint m, int kind, out uint x, out uint y);
    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetMonitorInfo(nint m, int* info);
    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, in BITMAP b, uint use, out nint bits, nint section, uint offset);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint dc, nint o);
    [LibraryImport("gdi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint how);
    [LibraryImport("gdi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(nint dc);
    [LibraryImport("gdi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(nint o);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint w, int what, void* v, int size);
    [LibraryImport("dwmapi")] public static partial int DwmSetWindowAttribute(nint w, int what, void* v, int size);
    [LibraryImport("kernel32")] public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool CloseHandle(nint h);
    [LibraryImport("kernel32", EntryPoint = "QueryFullProcessImageNameW")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool QueryFullProcessImageName(nint p, uint flags, char* s, ref uint n);
    [LibraryImport("kernel32")] internal static partial int GetApplicationUserModelId(nint p, ref uint n, char* s);
    [LibraryImport("kernel32")] public static partial uint GetCurrentThreadId();
    [LibraryImport("advapi32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool OpenProcessToken(nint p, uint access, out nint token);
    [LibraryImport("advapi32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetTokenInformation(nint t, int what, out int v, int size, out int got);
    [LibraryImport("advapi32", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] public static partial bool CredRead(string target, uint type, uint flags, out CREDENTIAL* c);
    [LibraryImport("advapi32", EntryPoint = "CredWriteW", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] public static partial bool CredWrite(CREDENTIAL* c, uint flags);
    [LibraryImport("advapi32")] public static partial void CredFree(void* c);
    [LibraryImport("winmm")] public static partial uint timeBeginPeriod(uint ms);
    [LibraryImport("winmm")] public static partial uint timeEndPeriod(uint ms);
    [LibraryImport("shlwapi", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)] internal static partial int AssocQueryString(uint flags, int what, string assoc, string? extra, char* s, ref uint n);

    /// <summary>Marks our own input, so that it is never taken for the user's.</summary>
    public const nuint Tag = 0x564456;

    public static string Title(nint w) { var b = stackalloc char[512]; return new(b, 0, GetWindowText(w, b, 512)); }
    public static string Class(nint w) { var b = stackalloc char[256]; return new(b, 0, GetClassName(w, b, 256)); }
    public static void Windows(Func<nint, bool> f) { Each e = (w, _) => f(w); EnumWindows(Marshal.GetFunctionPointerForDelegate(e), 0); GC.KeepAlive(e); }
    public static void Children(nint parent, Func<nint, bool> f) { Each e = (w, _) => f(w); EnumChildWindows(parent, Marshal.GetFunctionPointerForDelegate(e), 0); GC.KeepAlive(e); }
    public static int Pid(nint w) { GetWindowThreadProcessId(w, out var p); return p; }
    /// <summary>A Store app that is asleep, or a window on another virtual desktop, counts as visible but is not there.</summary>
    public static bool Cloaked(nint w) { int v = 0; return DwmGetWindowAttribute(w, 14, &v, 4) == 0 && v != 0; }
    /// <summary>The window as it is seen, without the invisible border that Windows puts around it.</summary>
    public static Rect Frame(nint w) { RECT r; return DwmGetWindowAttribute(w, 9, &r, sizeof(RECT)) == 0 && r.R > r.L ? r.Box : GetWindowRect(w, out r) ? r.Box : default; }
    /// <summary>How much larger than usual things are on the display that shows this window.</summary>
    public static double Scale(nint w) => Scale(MonitorFromWindow(w, 2), 0);
    static double Scale(nint monitor, int _) => GetDpiForMonitor(monitor, 0, out var x, out var _) == 0 && x > 0 ? x / 96.0 : 1;
    /// <summary>The part of the display that the taskbar leaves free, and its scale.</summary>
    public static (Rect Free, double Scale) Display(Pt p)
    {
        var m = MonitorFromPoint(new() { X = (int)p.X, Y = (int)p.Y }, 2); var i = stackalloc int[10]; i[0] = 40; GetMonitorInfo(m, i);
        return (new(i[5], i[6], i[7] - i[5], i[8] - i[6]), Scale(m, 0));
    }
    public static (string Path, string Aumid, bool Elevated) Process(int pid)
    {
        var h = OpenProcess(0x1000, false, pid); if (h == 0) return ("", "", false);
        try
        {
            var b = stackalloc char[1024]; uint n = 1024; var path = QueryFullProcessImageName(h, 0, b, ref n) ? new string(b, 0, (int)n) : "";
            n = 512; var id = GetApplicationUserModelId(h, ref n, b) == 0 && n > 1 ? new string(b, 0, (int)n - 1) : "";
            var up = false; if (OpenProcessToken(h, 8, out var t)) { up = GetTokenInformation(t, 20, out var v, 4, out _) && v != 0; CloseHandle(t); }
            return (path, id, up);
        }
        finally { CloseHandle(h); }
    }
    /// <summary>The program that opens addresses of this kind.</summary>
    public static string? Opener(string scheme) { var b = stackalloc char[1024]; uint n = 1024; return AssocQueryString(0x1000, 2, scheme, "open", b, ref n) == 0 && n > 1 ? new(b, 0, (int)n - 1) : null; }

    public static void Send(ReadOnlySpan<INPUT> i) { fixed (INPUT* p = i) SendInput((uint)i.Length, p, sizeof(INPUT)); }
    public static INPUT Key(int code, bool up, uint scan = 0)
    {
        // The arrows and their neighbours share their numbers with the number pad; this says which ones are meant.
        var far = code is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x5B or 0x5C or 0x6F or 0x90 or 0xA3 or 0xA5 or >= 0xA6 and <= 0xB7;
        return new() { Kind = 1, Data = new() { Keys = new() { Code = (ushort)code, Scan = (ushort)(scan != 0 ? scan : MapVirtualKey((uint)code, 0)), Flags = (up ? 2u : 0) | (far ? 1u : 0), Extra = Tag } } };
    }
    public static INPUT Letter(char c, bool up) => new() { Kind = 1, Data = new() { Keys = new() { Scan = c, Flags = 4 | (up ? 2u : 0), Extra = Tag } } };
    public static INPUT Mouse(uint flags, int data = 0, int x = 0, int y = 0) => new() { Kind = 0, Data = new() { Mouse = new() { X = x, Y = y, Data = data, Flags = flags, Extra = Tag } } };

    /// <summary>Brings a window to the front. Windows allows that only to a program that has just had input, and an empty movement counts as such.</summary>
    public static bool Front(nint w)
    {
        if (IsIconic(w)) ShowWindow(w, 9);
        if (GetForegroundWindow() == w) return true;
        Send([Mouse(0)]); SetForegroundWindow(w);
        if (GetForegroundWindow() != w)
        {
            uint me = GetCurrentThreadId(), they = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            if (they != 0 && they != me) { AttachThreadInput(me, they, true); BringWindowToTop(w); SetForegroundWindow(w); AttachThreadInput(me, they, false); }
        }
        return GetForegroundWindow() == w;
    }
}
