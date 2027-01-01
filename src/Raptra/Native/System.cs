using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Raptra.Core;
using Microsoft.Win32;

namespace Raptra.Native;

/// Helpers end with the app, even if it crashes.
public static class ChildJob
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint a, string? n);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint j, int cls, ref LIMITS l, int n);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint j, nint p);
    [StructLayout(LayoutKind.Sequential)]
    struct LIMITS
    {
        public long PerProcess, PerJob; public uint Flags; public nuint Min, Max; public uint Active; public nint Affinity; public uint Priority, Scheduling;
        public ulong R1, R2, R3, R4, R5, R6; public nuint M1, M2, M3, M4;
    }
    static readonly nint Job = Make();
    static nint Make()
    {
        var j = CreateJobObjectW(0, null);
        var l = new LIMITS { Flags = 0x2000 }; // kill on close
        SetInformationJobObject(j, 9, ref l, Marshal.SizeOf<LIMITS>());
        return j;
    }
    public static void Add(Process p) { try { AssignProcessToJobObject(Job, p.Handle); } catch (InvalidOperationException) { } }
}

/// API keys live in Windows Credential Manager, never in a file or a log.
public static class KeyVault
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
    {
        public uint Flags, Type; public string TargetName; public string? Comment; public long LastWritten; public uint BlobSize; public nint Blob;
        public uint Persist, AttributeCount; public nint Attributes; public string? TargetAlias; public string UserName;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWriteW(ref CREDENTIAL c, uint flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredReadW(string t, uint type, uint flags, out nint c);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool CredDeleteW(string t, uint type, uint flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool CredEnumerateW(string filter, uint flags, out uint n, out nint all);
    [DllImport("advapi32.dll")] static extern void CredFree(nint c);
    /// `RAPTRA_VAULT` names another set of keys, so that tests never touch the user's own.
    public static readonly string Vault = Environment.GetEnvironmentVariable("RAPTRA_VAULT") is { Length: > 0 } v ? v : "Raptra";
    static string Target(string name, string? vault = null) => $"{vault ?? Vault}:{name}";

    public static bool Save(string name, string value, string? vault = null)
    {
        var b = Encoding.Unicode.GetBytes(value.Trim());
        var p = Marshal.AllocHGlobal(b.Length);
        try
        {
            Marshal.Copy(b, 0, p, b.Length);
            var c = new CREDENTIAL { Type = 1, TargetName = Target(name, vault), BlobSize = (uint)b.Length, Blob = p, Persist = 2, UserName = name };
            return CredWriteW(ref c, 0);
        }
        finally { Marshal.Copy(new byte[b.Length], 0, p, b.Length); Marshal.FreeHGlobal(p); Array.Clear(b); }
    }
    public static string? Read(string name, string? vault = null)
    {
        if (!CredReadW(Target(name, vault), 1, 0, out var p)) return null;
        try { var c = Marshal.PtrToStructure<CREDENTIAL>(p); return c.BlobSize == 0 ? null : Marshal.PtrToStringUni(c.Blob, (int)c.BlobSize / 2); }
        finally { CredFree(p); }
    }
    public static bool Has(string name) => Read(name) is { Length: > 0 };
    public static void Delete(string name, string? vault = null) => CredDeleteW(Target(name, vault), 1, 0);
    /// The names in a set of keys.
    public static List<string> Names(string vault)
    {
        var o = new List<string>();
        if (!CredEnumerateW(vault + ":*", 0, out var n, out var all)) return o;
        try { for (var i = 0; i < n; i++) if (Marshal.PtrToStructure<CREDENTIAL>(Marshal.ReadIntPtr(all, i * nint.Size)) is { Type: 1 } c) o.Add(c.TargetName[(vault.Length + 1)..]); }
        finally { CredFree(all); }
        return o;
    }
}

public static class Startup
{
    const string Name = "Raptra";
    /// A Raptra with a folder of its own is a test, or is carried around: it does not touch what starts with Windows.
    static readonly string Root = Environment.GetEnvironmentVariable("RAPTRA_DATA") is { Length: > 0 } ? @"Software\Raptra tests\" : @"Software\Microsoft\Windows\CurrentVersion\";
    /// Windows has a second list, of what the user switched off in the Task Manager or in Settings > Apps > Startup.
    static string Approved => Root + @"Explorer\StartupApproved\Run";
    /// The user switched it off there. A program must not go over that.
    public static bool Barred { get { using var k = Registry.CurrentUser.OpenSubKey(Approved); return k?.GetValue(Name) is byte[] { Length: > 0 } b && (b[0] & 1) != 0; } }
    public static bool On { get { using var k = Registry.CurrentUser.OpenSubKey(Root + "Run"); return k?.GetValue(Name) is string && !Barred; } }
    /// By a click in Raptra's own settings it is switched on again there, too; `asked`: otherwise not.
    public static void Set(bool on, bool asked = false)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Root + "Run");
        if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue(Name, false);
        if (on && asked && Barred) using (var a = Registry.CurrentUser.OpenSubKey(Approved, true)) a?.DeleteValue(Name, false);
    }
    /// For tests.
    internal static void Forget() => Registry.CurrentUser.DeleteSubKeyTree(@"Software\Raptra tests", false);
}

/// `open "Notepad"`: apps from the Start menu, the user's own folders, and web addresses. Nothing else.
public static class Opener
{
    static readonly Dictionary<string, Environment.SpecialFolder> Folders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["documents"] = Environment.SpecialFolder.MyDocuments, ["my documents"] = Environment.SpecialFolder.MyDocuments, ["desktop"] = Environment.SpecialFolder.DesktopDirectory,
        ["pictures"] = Environment.SpecialFolder.MyPictures, ["photos folder"] = Environment.SpecialFolder.MyPictures, ["music"] = Environment.SpecialFolder.MyMusic,
        ["videos"] = Environment.SpecialFolder.MyVideos, ["home"] = Environment.SpecialFolder.UserProfile,
    };
    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome", ["edge"] = "Microsoft Edge", ["explorer"] = "File Explorer", ["finder"] = "File Explorer", ["files"] = "File Explorer",
        ["vs code"] = "Visual Studio Code", ["vscode"] = "Visual Studio Code", ["code"] = "Visual Studio Code", ["system settings"] = "Settings", ["system preferences"] = "Settings",
        ["windows settings"] = "Settings", ["terminal"] = "Terminal", ["cmd"] = "Command Prompt", ["powershell"] = "Windows PowerShell", ["store"] = "Microsoft Store",
        ["calc"] = "Calculator", ["word"] = "Word", ["excel"] = "Excel", ["powerpoint"] = "PowerPoint", ["textedit"] = "Notepad", ["mail"] = "Outlook",
    };
    /// Short names people say for apps with longer ones.
    public static IEnumerable<string> Short => Aliases.Keys.Concat(Folders.Keys).Append("downloads");
    static List<(string Name, string Id)>? _apps;
    static DateTime _read;
    static readonly Lock Reading = new();

    /// Names and launch ids of everything in the Start menu's app list.
    public static List<(string Name, string Id)> Apps(double seconds = 300)
    {
        // Two readers at once get in each other's way in the shell, and one of them would end with nothing. The second one
        // waits and takes what the first one found.
        lock (Reading)
        {
            if (_apps is { Count: > 0 } && DateTime.UtcNow - _read < TimeSpan.FromSeconds(seconds)) return _apps;
            // Half a list is worse than one that is a little old.
            if (Read() is { Count: > 0 } all) (_apps, _read) = (all, DateTime.UtcNow);
            return _apps ?? [];
        }
    }
    static List<(string, string)>? Read()
    {
        List<(string, string)>? all = null;
        var t = new Thread(() =>
        {
            try
            {
                var o = new List<(string, string)>();
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items()) o.Add(((string)i.Name, (string)i.Path));
                Volatile.Write(ref all, o);
            }
            catch (Exception e) { Log.Write($"app list: {e.GetType().Name}: {e.Message}"); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        if (!t.Join(8000)) Log.Write("app list: Windows took too long");
        return Volatile.Read(ref all);
    }

    static string Norm(string s) => string.Concat(s.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ')).Trim();

    public static (string Name, string Id)? FindApp(string name)
    {
        var n = name.Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        if (n.EndsWith(" app", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        n = Aliases.GetValueOrDefault(n, n);
        var want = Norm(n);
        if (want.Length == 0) return null;
        var apps = Apps().Where(a => !a.Name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)).ToList();
        (string, string)? First(Func<string, bool> f) { var h = apps.Where(a => f(Norm(a.Name))).OrderBy(a => a.Name.Length).FirstOrDefault(); return h.Name is null ? null : h; }
        return First(a => a == want) ?? First(a => a.StartsWith(want + " ")) ?? First(a => a.EndsWith(" " + want)) ?? (want.Length >= 4 ? First(a => a.Contains(want)) : null);
    }

    /// What a direct "open X" means, by a name that leaves no doubt: an app, a folder, an open window, a well-known site
    /// or a web address. Null leaves it to the model.
    public static string? Known(string name)
    {
        var n = Norm(name);
        if (n.Length < 2) return null;
        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(?:[a-z0-9-]+\.)+[a-z]{2,}(?:/\S*)?$")) return "https://" + name;
        if (Folders.ContainsKey(n) || n == "downloads") return n;
        var want = Norm(Aliases.GetValueOrDefault(n, n));
        var apps = Apps().Where(a => !a.Name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)).Select(a => a.Name).OrderBy(a => a.Length).ToList();
        if (apps.FirstOrDefault(a => Norm(a) == want) is { } exact) return exact;
        if (Quick.Sites.TryGetValue(n, out var url)) return url;
        if (Titled(name, true) is not null || Titled(name, false) is not null) return name;
        return apps.FirstOrDefault(a => Norm(a).StartsWith(want + " ")) ?? apps.FirstOrDefault(a => Norm(a).EndsWith(" " + want));
    }

    static string? Folder(string name)
    {
        var n = name.Trim().TrimEnd('\\', '/');
        if (n.EndsWith(" folder", StringComparison.OrdinalIgnoreCase)) n = n[..^7];
        if (n.StartsWith("my ", StringComparison.OrdinalIgnoreCase) && !Folders.ContainsKey(n)) n = n[3..];
        if (n.Equals("downloads", StringComparison.OrdinalIgnoreCase)) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Folders.TryGetValue(n, out var f)) return Environment.GetFolderPath(f);
        var p = name.Trim();
        if (p.StartsWith("~/") || p.StartsWith(@"~\")) p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), p[2..]);
        // A local folder only: never a file, never a network path.
        return p.Length > 2 && p[1] == ':' && Path.IsPathFullyQualified(p) && Directory.Exists(p) ? p : null;
    }

    static Uri? Web(string s)
    {
        s = s.Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Host.Length > 0 && u.UserInfo.Length == 0 ? u : throw new LineException("open_invalid_url");
        return s.Contains("://") ? throw new LineException("open_invalid_url") : null;
    }

    public static string Kind(string name) => Web(name) is not null ? "url" : Folder(name) is not null ? "folder" : Titled(name, true) is not null || FindApp(name) is not null || Titled(name, false) is not null ? "app" : throw new LineException("open_not_found");

    /// The same for a phone: only what is an app, and by an id.
    public static List<AppEntry> List(double seconds = 300) => AppList.Of(Apps(seconds));
    public static AppEntry? ById(string id) => List().Find(a => a.Id == id);
    /// One app of that list. Null: it is not installed any more.
    public static (string Kind, string What)? OpenApp(string path)
    {
        if (List().Find(a => a.Path == path) is not { } app) return null;
        if (Running(app.Name) is { } h) Win32.Activate(h); else Start(app.Path);
        return ("app", app.Name);
    }
    static void Start(string path) => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $@"shell:AppsFolder\{path}" }, UseShellExecute = false })?.Dispose();

    /// Opens it, or brings a running copy to the front. Returns what it did.
    public static (string Kind, string What) Open(string name, Binding? only)
    {
        if (only is { } b)
        {
            var exe = Processes.Exe(b.Pid);
            var target = Norm(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name);
            if (target != Norm(exe) && target != Norm(Processes.Name(b.Pid))) throw new LineException("off_target_app");
            var w = WindowList.All().FirstOrDefault(w => w.Pid == b.Pid && w.Title.Length > 0) ?? throw new LineException("open_failed");
            Win32.Activate(w.Hwnd);
            return ("app", Processes.Name(b.Pid));
        }
        if (Web(name) is { } url) { Shell(url.AbsoluteUri); return ("url", url.Host); }
        if (Folder(name) is { } dir) { Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = false })?.Dispose(); return ("folder", Path.GetFileName(dir)); }
        if (Titled(name, true) is { } exact) { Win32.Activate(exact); return ("app", name.Trim()); }
        if (FindApp(name) is not { } app)
        {
            if (Titled(name, false) is not { } like) throw new LineException("open_not_found");
            Win32.Activate(like);
            return ("app", name.Trim());
        }
        if (Running(app.Name) is { } h) { Win32.Activate(h); return ("app", app.Name); }
        Start(app.Id);
        return ("app", app.Name);
    }

    /// An open window by its title: the whole title, or the document or app part of it ("Budget - Excel").
    static nint? Titled(string name, bool whole)
    {
        var want = Norm(name);
        if (want.Length < 3) return null;
        foreach (var w in WindowList.All())
            if (!w.Tool && w.OnScreen | Win32.IsIconic(w.Hwnd) && w.Title.Length > 0 && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self
                && (whole ? Norm(w.Title) == want : w.Title.Split([" - ", " – ", " — ", " | "], StringSplitOptions.None).Any(t => Norm(t) == want))) return w.Hwnd;
        return null;
    }

    static nint? Running(string app)
    {
        var want = Norm(app);
        foreach (var w in WindowList.All())
            if (!w.Tool && w.Title.Length > 0 && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self && w.Rect.W > 0
                && (Norm(Processes.Name(w.Pid)) == want || Norm(Processes.Exe(w.Pid)) == want)) return w.Hwnd;
        return null;
    }

    public static void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { throw new LineException("open_failed"); }
    }
}
