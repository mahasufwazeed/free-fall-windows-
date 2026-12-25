using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// The icon by the clock, plus the shortcuts that work from any app.
public sealed class Tray : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize; public nint hWnd; public uint uID, uFlags, uCallbackMessage; public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public nint hBalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public int cbSize; public nint hWnd; public uint uID; public Guid guidItem; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint m, ref NOTIFYICONDATA d);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER i, out RECT r);
    [DllImport("user32.dll")] static extern nint CreateIconFromResourceEx(byte[] b, int n, bool icon, uint ver, int cx, int cy, uint flags);

    const int Callback = 0x8001;
    readonly HwndSource _w;
    readonly AppState _app;
    readonly uint _taskbarCreated = Win32.RegisterWindowMessageW("TaskbarCreated");
    /// Another start of Freefall asks this one to show itself.
    public static readonly uint ShowMessage = Win32.RegisterWindowMessageW("Freefall.Windows.Show");
    nint _icon;
    readonly Dictionary<string, nint> _icons = [];
    public event Action? Clicked, Keyed;
    public event Action? MenuWanted;

    public Tray(AppState app)
    {
        _app = app;
        _w = new HwndSource(new HwndSourceParameters("Freefall.Windows.Tray") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80 });
        _w.AddHook(Message);
        Send(0);
        app.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Indicator)) Send(1); };
        Theme.Changed += () => Send(1);
        _release = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
        _release.Tick += (_, _) => { if (!StillHeld()) { _release.Stop(); _app.TalkUp(); } };
        app.SettingsChanged += Shortcuts;
        Shortcuts();
    }

    NOTIFYICONDATA Data()
    {
        var tip = $"Freefall: {_app.StatusText}\n{Disclosure.TrayTitle(_app.S.PrivateMode, _app.PrivateAppName, _app.Recipients, _app.IsBusy || _app.LiveOn)}";
        return new() { cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _w.Handle, uID = 1, uFlags = 1 | 2 | 4 | 0x80, uCallbackMessage = Callback, hIcon = _icon = Icon(), szTip = tip.Length > 127 ? tip[..127] : tip, szInfo = "", szInfoTitle = "" };
    }

    void Send(uint m)
    {
        var d = Data();
        if (m == 1 && Shell_NotifyIconW(1, ref d)) return;
        Shell_NotifyIconW(0, ref d);
        d.uVersion = 4;
        Shell_NotifyIconW(4, ref d);
    }

    /// The drop, with a small dot when something needs a look.
    nint Icon()
    {
        var dot = _app.Status switch
        {
            Status.Listening or Status.Thinking or Status.Working => "#5E9BFF", Status.Waiting or Status.Paused => "#FFBB2E", Status.Error => "#FF5577", _ => _app.LiveOn ? "#38C98B" : _app.Link == Link.Problem ? "#FF5577" : "",
        };
        if (_icons.TryGetValue(dot, out var have)) return have;
        const int n = 32;
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(n / 28.0, n / 28.0));
            var g = (Geometry)Application.Current.Resources["DropShape"];
            d.DrawGeometry(null, new Pen(Brushes.White, 2.6) { LineJoin = PenLineJoin.Round }, g);
            d.DrawGeometry((Brush)Application.Current.Resources["DropFill"], null, g);
            if (dot.Length > 0) { d.DrawEllipse(Brushes.White, null, new(21.5, 6.5), 6.4, 6.4); d.DrawEllipse((Brush)new BrushConverter().ConvertFromString(dot)!, null, new(21.5, 6.5), 5, 5); }
        }
        var bmp = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bmp) } };
        using var ms = new System.IO.MemoryStream();
        png.Save(ms);
        return _icons[dot] = CreateIconFromResourceEx(ms.ToArray(), (int)ms.Length, true, 0x30000, n, n, 0);
    }

    public RectD? Where()
    {
        var i = new NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>(), hWnd = _w.Handle, uID = 1 };
        return Shell_NotifyIconGetRect(ref i, out var r) == 0 && r.Right > r.Left ? r.ToRectD() : null;
    }

    nint Message(nint h, int m, nint w, nint l, ref bool done)
    {
        if (m == Callback)
        {
            switch ((int)l & 0xFFFF)
            {
                case 0x400 or 0x401: Clicked?.Invoke(); break;  // click, or Enter on the icon
                case 0x7B: MenuWanted?.Invoke(); break;
            }
            done = true;
        }
        else if (m == 0x0312) { Hotkey((int)w); done = true; }
        else if ((uint)m == _taskbarCreated) Send(0); // Explorer restarted
        else if ((uint)m == ShowMessage) _app.ShowFlyout();
        else if (m == 0x001A) Application.Current.Dispatcher.BeginInvoke(() => { if (_app.S.Theme == "System") Theme.Apply("System"); });
        return 0;
    }
    public nint Handle => _w.Handle;

    // Shortcuts

    const int Talk = 1, OpenPanel = 2, StopAll = 3;
    readonly DispatcherTimer _release;
    (uint Mods, uint Vk) _talk;
    /// Shortcuts another program already owns.
    public static readonly HashSet<string> Taken = [];

    public static (uint Mods, uint Vk)? Parse(string s)
    {
        uint mods = 0, vk = 0;
        foreach (var p in s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (p.ToLowerInvariant())
            {
                case "ctrl": mods |= 2; break;
                case "alt": mods |= 1; break;
                case "shift": mods |= 4; break;
                case "win": mods |= 8; break;
                default:
                    if (p.Length == 1 && char.IsAsciiLetterOrDigit(p[0])) vk = char.ToUpperInvariant(p[0]);
                    else if (Keys.TryVk(p.ToLowerInvariant(), out var v)) vk = v;
                    else return null;
                    break;
            }
        return vk == 0 ? null : (mods, vk);
    }

    void Shortcuts()
    {
        Taken.Clear();
        foreach (var (id, keys) in ((int, string)[])[(Talk, _app.S.TalkKeys), (OpenPanel, _app.S.OpenKeys), (StopAll, _app.S.StopKeys)])
        {
            Win32.UnregisterHotKey(_w.Handle, id);
            if (keys.Length == 0) continue;
            if (Parse(keys) is not { } k || !Win32.RegisterHotKey(_w.Handle, id, k.Mods | 0x4000, k.Vk)) { Taken.Add(keys); Log.Write($"shortcut {keys} is used by another program"); continue; }
            if (id == Talk) _talk = k;
        }
    }

    void Hotkey(int id)
    {
        switch (id)
        {
            case Talk: _app.TalkDown(); if (_app.Talking) _release.Start(); break;
            case OpenPanel: Keyed?.Invoke(); break;
            case StopAll: _app.StopAll(); break;
        }
    }
    bool StillHeld()
    {
        static bool D(int vk) => Win32.GetAsyncKeyState(vk) < 0;
        return D((int)_talk.Vk) && ((_talk.Mods & 2) == 0 || D(0x11)) && ((_talk.Mods & 1) == 0 || D(0x12)) && ((_talk.Mods & 4) == 0 || D(0x10)) && ((_talk.Mods & 8) == 0 || D(0x5B) || D(0x5C));
    }

    public void Dispose()
    {
        var d = Data();
        Shell_NotifyIconW(2, ref d);
        foreach (var i in (int[])[Talk, OpenPanel, StopAll]) Win32.UnregisterHotKey(_w.Handle, i);
        _w.Dispose();
    }
}
