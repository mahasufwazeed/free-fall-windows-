using System.Runtime.InteropServices;
using System.Text.Json;

namespace Raptra.Native;

/// The functions of libraptra.dylib (Swift/*.swift), which speaks to macOS. Texts come back as JSON, made there and freed here.
static unsafe partial class Lib
{
    const string Name = "raptra";

    [LibraryImport(Name, EntryPoint = "raptra_free")] public static partial void Free(nint p);

    static string? Take(nint p)
    {
        if (p == 0) return null;
        try { return Marshal.PtrToStringUTF8(p); } finally { Free(p); }
    }
    static JsonElement? Json(nint p)
    {
        if (Take(p) is not { } s) return null;
        using var d = JsonDocument.Parse(s, new() { MaxDepth = 128 });
        return d.RootElement.Clone();
    }
    static byte[]? Bytes(nint p, int n)
    {
        if (p == 0) return null;
        try { return new ReadOnlySpan<byte>((void*)p, n).ToArray(); } finally { Free(p); }
    }

    /// The first pages of a PDF as JPEG files `to`-1.jpg and so on. Returns how many were written.
    [LibraryImport(Name, EntryPoint = "raptra_pdf", StringMarshalling = StringMarshalling.Utf8)] public static partial int Pdf(string path, string to, int most, int edge, out int pages);
    /// Files on the clipboard, as the Finder puts them there. One path a line.
    [LibraryImport(Name, EntryPoint = "raptra_copy_files", StringMarshalling = StringMarshalling.Utf8)] public static partial int CopyFiles(string paths);

    // Displays, windows, apps

    [LibraryImport(Name, EntryPoint = "raptra_displays")] private static partial nint displays();
    public static JsonElement? Displays() => Json(displays());
    [LibraryImport(Name, EntryPoint = "raptra_windows")] private static partial nint windows();
    public static JsonElement? Windows() => Json(windows());
    [LibraryImport(Name, EntryPoint = "raptra_front")] public static partial int Front();
    /// The pid of the app a window belongs to, 0 when it is gone.
    [LibraryImport(Name, EntryPoint = "raptra_window_pid")] public static partial int WindowPid(uint window);
    [LibraryImport(Name, EntryPoint = "raptra_activate")] public static partial int Activate(int pid, uint window);
    public enum Move { Minimise, Restore, Close, Frame, Minimised, Zoomed }
    [LibraryImport(Name, EntryPoint = "raptra_window_do")] public static partial int WindowDo(int pid, uint window, Move what, double x, double y, double w, double h);
    [LibraryImport(Name, EntryPoint = "raptra_process")] private static partial nint process(int pid);
    public static JsonElement? Process(int pid) => Json(process(pid));
    [LibraryImport(Name, EntryPoint = "raptra_started")] public static partial long Started(int pid);
    [LibraryImport(Name, EntryPoint = "raptra_cursor")] public static partial void Cursor(out double x, out double y);

    // What the user has to allow

    public enum Right { Accessibility, Screen, Microphone, Speech }
    /// 1 allowed, 0 not, -1 not asked yet. `ask`: macOS shows its question, at most once.
    [LibraryImport(Name, EntryPoint = "raptra_allowed")] public static partial int Allowed(Right what, int ask);

    // Controls

    [LibraryImport(Name, EntryPoint = "raptra_ax_window")] private static partial nint axWindow(int pid, uint window, out long batch);
    [LibraryImport(Name, EntryPoint = "raptra_ax_focused")] private static partial nint axFocused(int pid, out long batch);
    [LibraryImport(Name, EntryPoint = "raptra_ax_at")] private static partial nint axAt(int pid, double x, double y, out long batch);
    [LibraryImport(Name, EntryPoint = "raptra_ax_parent")] private static partial nint axParent(long node, out long batch);
    [LibraryImport(Name, EntryPoint = "raptra_ax_again")] private static partial nint axAgain(long node, int whole, out long batch);
    public static (JsonElement, long)? AxWindow(int pid, uint window) => Json(axWindow(pid, window, out var b)) is { } e ? (e, b) : null;
    public static (JsonElement, long)? AxFocused(int pid) => Json(axFocused(pid, out var b)) is { } e ? (e, b) : null;
    public static (JsonElement, long)? AxAt(int pid, double x, double y) => Json(axAt(pid, x, y, out var b)) is { } e ? (e, b) : null;
    public static (JsonElement, long)? AxParent(long node) => Json(axParent(node, out var b)) is { } e ? (e, b) : null;
    public static (JsonElement, long)? AxAgain(long node, bool whole) => Json(axAgain(node, whole ? 1 : 0, out var b)) is { } e ? (e, b) : null;
    [LibraryImport(Name, EntryPoint = "raptra_ax_free")] public static partial void AxFree(long batch);
    [LibraryImport(Name, EntryPoint = "raptra_ax_secrets")] private static partial nint axSecrets(int pid, uint window);
    public static JsonElement? AxSecrets(int pid, uint window) => Json(axSecrets(pid, window));
    [LibraryImport(Name, EntryPoint = "raptra_ax_own")] public static partial int AxOwn();
    /// These answer with macOS' own error, 0 when it worked.
    [LibraryImport(Name, EntryPoint = "raptra_ax_do", StringMarshalling = StringMarshalling.Utf8)] public static partial int AxDo(long node, string action);
    [LibraryImport(Name, EntryPoint = "raptra_ax_set", StringMarshalling = StringMarshalling.Utf8)] public static partial int AxSet(long node, string attribute, int on);
    [LibraryImport(Name, EntryPoint = "raptra_ax_write", StringMarshalling = StringMarshalling.Utf8)] public static partial int AxWrite(long node, string text);
    [LibraryImport(Name, EntryPoint = "raptra_ax_text")] private static partial nint axText(long node);
    public static string? AxText(long node) => Take(axText(node));
    /// Some program has asked for the keyboard to be kept secret, as every password field does.
    [LibraryImport(Name, EntryPoint = "raptra_secure")] public static partial int Secure();
    /// Browsers and apps built like one describe their page only after this.
    [LibraryImport(Name, EntryPoint = "raptra_ax_wake")] public static partial void AxWake(int pid);

    // Mouse and keyboard. pid 0: the real ones. Otherwise only that app gets it, and the pointer stays where it is.

    public enum Hand { Move, Down, Up, Drag }
    [LibraryImport(Name, EntryPoint = "raptra_mouse")] public static partial int Mouse(Hand what, double x, double y, int button, int clicks, ulong flags, int pid, uint window, long tag);
    [LibraryImport(Name, EntryPoint = "raptra_wheel")] public static partial int Wheel(double x, double y, int dy, int dx, int pid, uint window, long tag);
    [LibraryImport(Name, EntryPoint = "raptra_key")] public static partial int Key(ushort code, int down, ulong flags, int pid, long tag);
    [LibraryImport(Name, EntryPoint = "raptra_text")] public static partial int Text(char* s, int n, int pid, long tag);
    [LibraryImport(Name, EntryPoint = "raptra_flags")] public static partial ulong Flags();
    /// The key that writes this letter on the keyboard in use, -1 when none does. 0x10000 is added when it needs Shift.
    [LibraryImport(Name, EntryPoint = "raptra_layout")] public static partial int Layout(ushort letter);

    /// kind: 1 key down, 2 key up, 3 modifiers, 4 button down, 5 button up, 6 moved, 7 wheel. Returns 1 to keep it from every app.
    [LibraryImport(Name, EntryPoint = "raptra_hooks")] public static partial int Hooks(delegate* unmanaged<int, long, uint, ulong, int> seen);

    // Pictures. BGRA, the top row first, one pixel for each point of the display.

    /// `only`: nothing but these windows. `why`: 1 not allowed, 2 the display is off or gone, 3 something else.
    [LibraryImport(Name, EntryPoint = "raptra_shot")] public static partial nint Shot(uint display, uint* only, int n, double x, double y, int w, int h, out int why);
    [LibraryImport(Name, EntryPoint = "raptra_scale")] public static partial nint Scale(nint bits, int w, int h, int row, int nw, int nh);
    [LibraryImport(Name, EntryPoint = "raptra_pack")] private static partial nint pack(nint bits, int w, int h, int row, int quality, out int n);
    /// JPEG, or PNG when the quality is 0.
    public static byte[] Pack(nint bits, int w, int h, int row, int quality) => Bytes(pack(bits, w, h, row, quality, out var n), n) ?? throw new CaptureException("macOS could not pack the picture");
    [LibraryImport(Name, EntryPoint = "raptra_grey")] public static partial int Grey(byte* jpeg, int n, int x, int y, int size, byte* to);
    [LibraryImport(Name, EntryPoint = "raptra_icon", StringMarshalling = StringMarshalling.Utf8)] private static partial nint icon(string path, int edge, out int n);
    public static byte[]? Icon(string path, int edge) => Bytes(icon(path, edge, out var n), n);

    // Sound and speech

    [LibraryImport(Name, EntryPoint = "raptra_mics")] private static partial nint mics();
    public static JsonElement? Mics() => Json(mics());
    [LibraryImport(Name, EntryPoint = "raptra_mic", StringMarshalling = StringMarshalling.Utf8)] public static partial int Mic(string device, delegate* unmanaged<short*, int, void> heard);
    [LibraryImport(Name, EntryPoint = "raptra_mic_stop")] public static partial void MicStop();
    [LibraryImport(Name, EntryPoint = "raptra_play")] public static partial int Play(byte* pcm, int bytes);
    [LibraryImport(Name, EntryPoint = "raptra_play_stop")] public static partial void PlayStop();
    [LibraryImport(Name, EntryPoint = "raptra_say", StringMarshalling = StringMarshalling.Utf8)] public static partial int Say(string text, string voice, double rate, string tongue, delegate* unmanaged<void> done);
    [LibraryImport(Name, EntryPoint = "raptra_say_stop")] public static partial void SayStop();
    [LibraryImport(Name, EntryPoint = "raptra_voices")] private static partial nint voices();
    public static JsonElement? Voices() => Json(voices());
    /// Writes down a recording of 24 kHz. The answer comes once: number, text, how sure, what went wrong.
    [LibraryImport(Name, EntryPoint = "raptra_listen", StringMarshalling = StringMarshalling.Utf8)] public static partial void Listen(byte* pcm, int bytes, string tongue, int number, delegate* unmanaged<int, nint, double, nint, void> heard);

    // The Mac itself

    [LibraryImport(Name, EntryPoint = "raptra_key_save", StringMarshalling = StringMarshalling.Utf8)] public static partial int KeySave(string vault, string name, string value);
    [LibraryImport(Name, EntryPoint = "raptra_key_read", StringMarshalling = StringMarshalling.Utf8)] private static partial nint keyRead(string vault, string name);
    public static string? KeyRead(string vault, string name) => Take(keyRead(vault, name));
    [LibraryImport(Name, EntryPoint = "raptra_key_delete", StringMarshalling = StringMarshalling.Utf8)] public static partial int KeyDelete(string vault, string name);
    [LibraryImport(Name, EntryPoint = "raptra_key_names", StringMarshalling = StringMarshalling.Utf8)] private static partial nint keyNames(string vault);
    public static JsonElement? KeyNames(string vault) => Json(keyNames(vault));
    [LibraryImport(Name, EntryPoint = "raptra_apps")] private static partial nint apps();
    public static JsonElement? Apps() => Json(apps());
    [LibraryImport(Name, EntryPoint = "raptra_open", StringMarshalling = StringMarshalling.Utf8)] public static partial int Open(string what);
    [LibraryImport(Name, EntryPoint = "raptra_handles", StringMarshalling = StringMarshalling.Utf8)] public static partial int Handles(string scheme);
    [LibraryImport(Name, EntryPoint = "raptra_media")] public static partial void Media(int key);
    [LibraryImport(Name, EntryPoint = "raptra_volume")] public static partial int Volume(int set);
    [LibraryImport(Name, EntryPoint = "raptra_mute")] public static partial int Mute(int set);
    [LibraryImport(Name, EntryPoint = "raptra_brightness")] public static partial int Brightness(int set);
    [LibraryImport(Name, EntryPoint = "raptra_lock")] public static partial int Lock();
    [LibraryImport(Name, EntryPoint = "raptra_awake")] public static partial void Awake(int display, int system);
    [LibraryImport(Name, EntryPoint = "raptra_login")] public static partial int Login(int set);
    /// 1 the Mac was locked, 2 it was unlocked, 3 it woke up, 4 the keyboard layout changed.
    [LibraryImport(Name, EntryPoint = "raptra_watch")] public static partial void Watch(delegate* unmanaged<int, void> seen);
    /// Of one of Raptra's own windows: 0 a normal one, 1 floats above others, 2 above everything and clicks go through it, 3 covers the display.
    [LibraryImport(Name, EntryPoint = "raptra_own")] public static partial uint Own(nint window, int kind);
    /// The mark on the event that is handled right now: the agent marks its own.
    [LibraryImport(Name, EntryPoint = "raptra_event_tag")] public static partial long EventTag();
    /// No icon in the Dock while no window is open (0), or like any app (1).
    [LibraryImport(Name, EntryPoint = "raptra_dock")] public static partial void Dock(int shown);
}
