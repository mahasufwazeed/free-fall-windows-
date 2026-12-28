using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

/// The PC itself: sound, brightness, windows, media keys, power. Straight through Windows' own calls, so there is
/// nothing to find on the screen and nothing to miss. Never asks: whoever calls `Run` has asked already.
public static class SystemControl
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out nint list); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(in Guid iid, int context, nint p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint n); [PreserveSig] int UnregisterControlChangeNotify(nint n); [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, nint ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, nint ctx); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(int c, float db, nint ctx); [PreserveSig] int SetChannelVolumeLevelScalar(int c, float v, nint ctx); [PreserveSig] int GetChannelVolumeLevel(int c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int c, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, nint ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
    }
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string cls, string? title);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint h);
    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);

    /// `RAPTRA_POWER=pretend`: tests never lock the PC or shut it down.
    static readonly bool Pretend = Environment.GetEnvironmentVariable("RAPTRA_POWER") == "pretend";
    /// `RAPTRA_PC=pretend`: nor do tests in which somebody talks change anything of the PC they run on. What is misheard there would.
    static readonly bool Still = Environment.GetEnvironmentVariable("RAPTRA_PC") == "pretend";
    static readonly string? ShotsTo = Environment.GetEnvironmentVariable("RAPTRA_SCREENSHOTS");
    static LineException No(string why) => new("open_failed: " + why);

    // Sound

    static T Sound<T>(Func<IAudioEndpointVolume, T> with)
    {
        if (((IMMDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out var d) != 0) throw No("this PC has no speakers or headphones connected");
        var iid = typeof(IAudioEndpointVolume).GUID;
        if (d.Activate(iid, 23, 0, out var o) != 0) throw No("Windows did not give access to the sound");
        try { return with((IAudioEndpointVolume)o); } finally { Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(d); }
    }
    public static int Volume => Sound(v => { v.GetMasterVolumeLevelScalar(out var x); return (int)Math.Round(x * 100); });
    public static bool Muted => Sound(v => { v.GetMute(out var m); return m; });
    static string SetVolume(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        return Sound(v =>
        {
            v.SetMute(percent == 0, 0);
            v.SetMasterVolumeLevelScalar(percent / 100f, 0);
            v.GetMasterVolumeLevelScalar(out var now);
            return Math.Abs(now * 100 - percent) < 2 ? $"Volume {percent}%" : throw No("the volume did not change");
        });
    }
    static string Mute(bool on) => Sound(v => { v.SetMute(on, 0); v.GetMute(out var now); return now == on ? on ? "Sound off" : "Sound on" : throw No("the sound did not change"); });

    // Brightness: the built-in screen, through its driver. Windows' scripting objects for this fail after the first change.

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct LIGHT { public byte Policy, Ac, Dc; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, nint sec, uint how, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern unsafe bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, void* give, int giveSize, void* get, int getSize, out int got, nint o);
    static unsafe T? Panel<T>(Func<Microsoft.Win32.SafeHandles.SafeFileHandle, T?> with) where T : struct
    {
        using var h = CreateFileW(@"\\.\LCD", 0xC0000000, 3, 0, 3, 0, 0);
        return h.IsInvalid ? null : with(h);
    }
    static unsafe LIGHT? Light(Microsoft.Win32.SafeHandles.SafeFileHandle h) { LIGHT l; return DeviceIoControl(h, 0x230498, null, 0, &l, sizeof(LIGHT), out _, 0) ? l : null; }
    static bool OnMains => GetSystemPowerStatus(out var p) && p.Ac == 1;
    public static int? BrightnessNow() => Panel(h => Light(h) is { } l ? (int?)(OnMains ? l.Ac : l.Dc) : null);
    static unsafe string Brightness(int? to, int step) => $"Brightness {Panel(h =>
    {
        if (Light(h) is not { } now) return (int?)null;
        var want = (byte)Math.Clamp(to ?? (OnMains ? now.Ac : now.Dc) + step, 0, 100);
        var l = new LIGHT { Policy = 3, Ac = want, Dc = want };
        return DeviceIoControl(h, 0x23049C, &l, sizeof(LIGHT), null, 0, out _, 0) ? want : null;
    }) ?? throw No("Windows cannot set the brightness of this screen")}%";

    // Media: the command goes to Windows, which hands it to whatever plays

    public static void Media(int command, nint window = 0)
    {
        if (window == 0) window = FindWindowW("Shell_TrayWnd", null);
        Win32.SendMessageTimeoutW(window, 0x0319, window, command << 16, 2, 500, out _);
    }

    // Windows

    static string Window(nint h, Do what)
    {
        if (h == 0 || !Win32.IsWindow(h)) throw No("no window is open in front");
        var name = Processes.Name(WindowList.OwnerOf(h).Pid);
        bool Until(Func<bool> done) { for (var i = 0; i < 40; i++) { if (done()) return true; Thread.Sleep(15); } return false; }
        LineException Stuck() => No($"{name} did not react. Windows does not let Raptra move apps that run as administrator");
        switch (what)
        {
            case Do.Minimise: ShowWindowAsync(h, 6); return Until(() => Win32.IsIconic(h)) ? $"{name} minimised" : throw Stuck();
            case Do.Maximise: ShowWindowAsync(h, 3); return Until(() => IsZoomed(h)) ? $"{name} maximised" : throw Stuck();
            case Do.Restore: ShowWindowAsync(h, 9); return Until(() => !IsZoomed(h) && !Win32.IsIconic(h)) ? $"{name} restored" : throw Stuck();
            case Do.CloseWindow:
                if (!Win32.PostMessageW(h, 0x0010, 0, 0)) throw Stuck();
                // An app with unsaved work asks about it now: then it stays open, and that is right.
                return Until(() => !Win32.IsWindow(h) || !Win32.IsWindowVisible(h)) ? $"{name} closed" : $"{name} was asked to close and is still open. It may be asking about unsaved work";
        }
        if (IsZoomed(h) || Win32.IsIconic(h)) { ShowWindowAsync(h, 9); Until(() => !IsZoomed(h) && !Win32.IsIconic(h)); }
        Win32.GetWindowRect(h, out var r);
        var work = Displays.At(r.Left + r.Width / 2.0, r.Top + r.Height / 2.0).Work;
        // Windows 10 and 11 count an invisible edge around a window: leave it outside.
        var (l, t, rr, b) = Win32.DwmGetWindowAttribute(h, 9, out RECT seen, Marshal.SizeOf<RECT>()) == 0 ? (seen.Left - r.Left, seen.Top - r.Top, r.Right - seen.Right, r.Bottom - seen.Bottom) : (0, 0, 0, 0);
        int x = (int)work.X + (what == Do.SnapRight ? (int)work.W / 2 : 0), w = (int)work.W / 2;
        Win32.SetWindowPos(h, 0, x - l, (int)work.Y - t, w + l + rr, (int)work.H + t + b, 0x0014 | 0x4000);
        return Until(() => Win32.GetWindowRect(h, out var n) && Math.Abs(n.Left + l - x) < 4) ? $"{name} on the {(what == Do.SnapRight ? "right" : "left")}" : throw Stuck();
    }

    /// Asks an app's windows to close, as the X in their corner does.
    public static string CloseApp(string app)
    {
        var all = WindowsOf(app);
        if (all.Count == 0) throw No($"{app} is not open");
        foreach (var w in all) Win32.PostMessageW(w, 0x0010, 0, 0);
        for (var i = 0; i < 80; i++) { if (all.All(w => !Win32.IsWindow(w) || !Win32.IsWindowVisible(w))) return $"{app} closed"; Thread.Sleep(25); }
        return $"{app} was asked to close and is still open. It may be asking about unsaved work";
    }
    static string Norm(string s) => string.Concat(s.ToLowerInvariant().Where(char.IsLetterOrDigit));
    static List<nint> WindowsOf(string app)
    {
        var want = Norm(app);
        return want.Length == 0 ? [] : [.. WindowList.All().Where(w => !w.Tool && w.Title.Length > 0 && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self && (Norm(Processes.Name(w.Pid)) == want || Norm(Processes.Exe(w.Pid)) == want)).Select(w => w.Hwnd)];
    }
    /// The full name of an open app: "chrome" is "Google Chrome". Null when nothing of that name is open.
    public static string? RunningApp(string name)
    {
        var want = Norm(name);
        if (want.Length < 2) return null;
        var names = WindowList.All().Where(w => !w.Tool && w.Title.Length > 0 && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self).Select(w => (Name: Processes.Name(w.Pid), Exe: Processes.Exe(w.Pid))).Distinct().ToList();
        var hit = names.FirstOrDefault(n => Norm(n.Name) == want || Norm(n.Exe) == want);
        return hit.Name ?? names.FirstOrDefault(n => n.Name.ToLowerInvariant().Split(' ').Any(w => Norm(w) == want)).Name;
    }

    // Everything together

    /// Does it and says what is true now, in a few words. `front`: the window the user works in.
    public static string Run(Quick q, nint front)
    {
        if (Still && q.What is not (Do.Battery or Do.Time or Do.Date or Do.Network or Do.Sum)) { Log.Write($"pretended: {q.What}"); return q.Said; }
        switch (q.What)
        {
            case Do.Volume: return SetVolume(q.N);
            case Do.Louder: return SetVolume(Volume + 10);
            case Do.Quieter: return SetVolume(Volume - 10);
            case Do.Mute: return Mute(true);
            case Do.Unmute: return Mute(false);
            case Do.Brightness: return Brightness(q.N, 0);
            case Do.Brighter: return Brightness(null, 15);
            case Do.Darker: return Brightness(null, -15);
            case Do.Play: Media(46); return "Play";
            case Do.Pause: Media(47); return "Pause";
            case Do.NextTrack: Media(11); return "Next track";
            case Do.PreviousTrack: Media(12); return "Previous track";
            case Do.Minimise or Do.Maximise or Do.Restore or Do.CloseWindow or Do.SnapLeft or Do.SnapRight: return Window(front, q.What);
            case Do.Desktop: Win32.PostMessageW(FindWindowW("Shell_TrayWnd", null), 0x0111, 419, 0); return "Desktop";
            case Do.Screenshot: return $"Saved as {Path.GetFileName(Capturer.Save(ShotsTo ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots")))} in Pictures > Screenshots";
            case Do.Lock: return Power("Locked", () => LockWorkStation());
            case Do.Sleep: return Power("Going to sleep", () => SetSuspendState(false, false, false));
            case Do.ShutDown: return Power("Shutting down", () => Shutdown("/s"));
            case Do.Restart: return Power("Restarting", () => Shutdown("/r"));
            case Do.SignOut: return Power("Signing out", () => Shutdown("/l"));
            case Do.Battery: return Battery();
            case Do.Time: return $"It is {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)}";
            case Do.Date: return $"Today is {DateTime.Now.ToString("dddd d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}";
            case Do.Network: return Network();
            case Do.Sum: return q.Text;
            case Do.Settings: Opener.Shell("ms-settings:" + Quick.Pages[q.Text]); return $"{char.ToUpperInvariant(q.Text[0])}{q.Text[1..]} settings";
        }
        throw No("that is not a system command");
    }

    static string Power(string said, Func<bool> act)
    {
        Log.Write($"power: {said.ToLowerInvariant()}{(Pretend ? " (pretended)" : "")}");
        return Pretend || act() ? said : throw No("Windows did not allow it");
    }
    static bool Shutdown(string how)
    {
        // At once and without force: with a delay Windows would close apps by force, and unsaved work would be lost.
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how == "/l" ? [how] : [how, "/t", "0"]) { UseShellExecute = false, CreateNoWindow = true });
        return p is not null;
    }
    static string Battery()
    {
        if (!GetSystemPowerStatus(out var p) || p.Percent > 100 || (p.Flag & 128) != 0) return "This PC has no battery";
        var left = p.Ac != 1 && p.Left > 0 ? $", about {(p.Left >= 3600 ? $"{p.Left / 3600} h " : "")}{p.Left % 3600 / 60} min left" : "";
        return $"Battery {p.Percent}%{(p.Ac == 1 ? p.Percent < 100 ? ", plugged in" : ", full" : left)}";
    }
    static string Network()
    {
        if (!NetworkInterface.GetIsNetworkAvailable()) return "Not connected";
        var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
        return up.Count == 0 ? "Not connected to the internet" : up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) ? "Connected over Wi-Fi" : "Connected by cable";
    }
}
