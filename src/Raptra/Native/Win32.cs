using System.Runtime.InteropServices;
using System.Text;

namespace Raptra.Native;

[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly Core.RectD ToRectD() => new(Left, Top, Width, Height);
}
[StructLayout(LayoutKind.Sequential)] public struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public POINT pt; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct MONITORINFOEX
{
    public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
}
[StructLayout(LayoutKind.Sequential)] public struct GUITHREADINFO { public int cbSize; public uint flags; public nint hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
[StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo; }
[StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo; }
[StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
[StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public INPUTUNION u; }
[StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public nint dwExtraInfo; }
[StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public nint dwExtraInfo; }

public delegate bool EnumWindowsProc(nint hwnd, nint lParam);
public delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint lParam);
public delegate nint HookProc(int code, nint wParam, nint lParam);

public static class Win32
{
    const string U = "user32.dll", K = "kernel32.dll", G = "gdi32.dll";
    [DllImport(U)] public static extern bool EnumWindows(EnumWindowsProc cb, nint l);
    [DllImport(U)] public static extern bool EnumChildWindows(nint h, EnumWindowsProc cb, nint l);
    [DllImport(U)] public static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc cb, nint l);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(nint m, ref MONITORINFOEX mi);
    [DllImport(U)] public static extern nint MonitorFromPoint(POINT p, uint flags);
    [DllImport(U)] public static extern nint MonitorFromWindow(nint h, uint flags);
    [DllImport(U)] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport(U)] public static extern bool IsWindowVisible(nint h);
    [DllImport(U)] public static extern bool IsWindow(nint h);
    [DllImport(U)] public static extern bool IsIconic(nint h);
    [DllImport(U)] public static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport(U, CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, StringBuilder s, int n);
    [DllImport(U, CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, StringBuilder s, int n);
    [DllImport(U)] public static extern nint GetWindowLongPtrW(nint h, int i);
    [DllImport(U)] public static extern nint SetWindowLongPtrW(nint h, int i, nint v);
    [DllImport(U)] public static extern bool GetWindowDisplayAffinity(nint h, out uint a);
    [DllImport(U)] public static extern bool SetWindowDisplayAffinity(nint h, uint a);
    [DllImport(U)] public static extern nint GetForegroundWindow();
    [DllImport(U)] public static extern bool SetForegroundWindow(nint h);
    [DllImport(U)] public static extern bool BringWindowToTop(nint h);
    [DllImport(U)] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport(U)] public static extern nint SetFocus(nint h);
    [DllImport(U)] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport(U)] public static extern nint WindowFromPoint(POINT p);
    [DllImport(U)] public static extern nint GetAncestor(nint h, uint flags);
    [DllImport(U)] public static extern bool IsChild(nint parent, nint h);
    [DllImport(U)] public static extern bool ScreenToClient(nint h, ref POINT p);
    [DllImport(U)] public static extern bool GetCursorPos(out POINT p);
    [DllImport(U, SetLastError = true)] public static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport(U)] public static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint flags, uint ms, out nint res);
    [DllImport(U)] public static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO g);
    [DllImport(U, SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport(U)] public static extern short GetAsyncKeyState(int vk);
    [DllImport(U)] public static extern nint GetKeyboardLayout(uint thread);
    [DllImport(U)] public static extern short VkKeyScanExW(char c, nint layout);
    [DllImport(U)] public static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport(U)] public static extern int GetSystemMetrics(int i);
    [DllImport(U)] public static extern nint GetMessageExtraInfo();
    [DllImport(U, SetLastError = true)] public static extern nint SetWindowsHookExW(int id, HookProc p, nint mod, uint thread);
    [DllImport(U)] public static extern bool UnhookWindowsHookEx(nint h);
    [DllImport(U)] public static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport(U)] public static extern int GetMessageW(out MSG m, nint h, uint a, uint b);
    [DllImport(U)] public static extern bool TranslateMessage(ref MSG m);
    [DllImport(U)] public static extern nint DispatchMessageW(ref MSG m);
    [DllImport(U)] public static extern bool PostThreadMessageW(uint thread, uint m, nint w, nint l);
    [DllImport(U)] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport(U, SetLastError = true)] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport(U)] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport(U, CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
    [DllImport(U)] public static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport(U)] public static extern nint GetClassLongPtrW(nint h, int i);
    /// Windows of this class are told about double clicks with a message of their own.
    public static bool WantsDoubleClicks(nint h) => (GetClassLongPtrW(h, -26) & 8) != 0;
    [DllImport(U)] public static extern bool PrintWindow(nint h, nint hdc, uint flags);
    [DllImport(U)] public static extern nint GetDC(nint h);
    [DllImport(U)] public static extern int ReleaseDC(nint h, nint dc);
    [DllImport(U)] public static extern bool DestroyIcon(nint h);
    [DllImport(U)] public static extern uint GetDpiForWindow(nint h);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint m, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int a, out RECT r, int n);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint h, int a, out uint v, int n);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);

    [DllImport(G)] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport(G)] public static extern bool DeleteDC(nint dc);
    [DllImport(G)] public static extern nint SelectObject(nint dc, nint o);
    [DllImport(G)] public static extern bool DeleteObject(nint o);
    [DllImport(G, SetLastError = true)] public static extern bool BitBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, uint rop);
    [DllImport(G)] public static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, int sw, int sh, uint rop);
    [DllImport(G)] public static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport(G)] public static extern bool SetBrushOrgEx(nint dc, int x, int y, nint prev);
    [DllImport(G)] public static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER bi, uint usage, out nint bits, nint sec, uint off);
    [DllImport(G)] public static extern bool GdiFlush();

    [DllImport(K)] public static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport(K)] public static extern bool CloseHandle(nint h);
    [DllImport(K)] public static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport(K)] public static extern bool GetProcessTimes(nint h, out long created, out long exited, out long kernel, out long user);
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(nint h, uint flags, StringBuilder s, ref uint n);
    [DllImport(K)] public static extern uint GetCurrentThreadId();
    [DllImport(K, CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? n);

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }

    public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    public const uint SRCCOPY = 0x00CC0020;

    public static string ClassName(nint h) { var s = new StringBuilder(256); GetClassNameW(h, s, 256); return s.ToString(); }
    public static string Title(nint h) { var s = new StringBuilder(512); GetWindowTextW(h, s, 512); return s.ToString(); }
    public static uint PidOf(nint h) { GetWindowThreadProcessId(h, out var pid); return pid; }

    /// Brings a window to the front even though another program has the foreground.
    public static bool Activate(nint h)
    {
        if (IsIconic(h)) ShowWindow(h, 9);
        if (SetForegroundWindow(h) && GetForegroundWindow() == h) return true;
        var front = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var me = GetCurrentThreadId();
        AttachThreadInput(me, front, true);
        BringWindowToTop(h);
        SetForegroundWindow(h);
        AttachThreadInput(me, front, false);
        for (var i = 0; i < 20 && GetForegroundWindow() != h; i++) Thread.Sleep(15);
        return GetForegroundWindow() == h;
    }
}
