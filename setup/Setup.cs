// Setup and uninstall for Raptra. One file, compiled with the C# compiler that is part of Windows.
// It installs for the current user only and never asks for administrator rights.
//   RaptraSetup.exe               the window
//   RaptraSetup.exe /S            no window
//   /D=<folder>                     where to (last argument, no quotes)
//   /FILESONLY                      only copy the files: no shortcuts, no entry in Installed apps
//   /UPDATE                         Raptra started it: wait until it has ended, replace it, start it again
// Raptra had another name before version 1.0. An installation from then is replaced: Raptra goes into a folder of its own,
// then the old program, its shortcuts and its entry in Installed apps go. Settings and keys: Raptra takes them at its first start.
//   Uninstall.exe [/S]              is this same program without the files inside
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Raptra Setup")]
[assembly: AssemblyProduct("Raptra")]
[assembly: AssemblyCopyright("Raptra contributors, MIT License")]
[assembly: AssemblyVersion("1.3.1.0")]
[assembly: AssemblyFileVersion("1.3.1.0")]

static class Setup
{
    public const string Name = "Raptra", Version = "1.3.1", Marker = "raptra-files.txt";
    const string Uninstalls = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\", AppKey = Uninstalls + "Raptra", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // The name before version 1.0.
    const string OldName = "Freefall for Windows", OldKey = Uninstalls + "FreefallForWindows", OldMarker = "freefall-files.txt";

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool CredDeleteW(string target, int type, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool CredEnumerateW(string filter, int flags, out uint count, out IntPtr all);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);

    public static bool HasFiles { get { return Assembly.GetExecutingAssembly().GetManifestResourceInfo("files.zip") != null; } }
    public static string DefaultFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Raptra"); } }
    static string StartMenu(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), name + ".lnk"); }
    /// "Send to" in the menu of the right mouse button.
    static string SendTo { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "My phone (Raptra).lnk"); } }
    static string Desktop(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk"); }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var quiet = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        var filesOnly = args.Any(a => a.Equals("/FILESONLY", StringComparison.OrdinalIgnoreCase));
        var update = args.Any(a => a.Equals("/UPDATE", StringComparison.OrdinalIgnoreCase));
        var at = Array.FindIndex(args, a => a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase));
        var folder = at < 0 ? null : Path.GetFullPath(string.Join(" ", args.Skip(at)).Substring(3).Trim('"', ' '));
        try
        {
            if (HasFiles)
            {
                // With /FILESONLY only the folder it was told counts, never what is installed on this PC.
                var old = folder != null && File.Exists(Path.Combine(folder, OldMarker)) ? folder : filesOnly ? null : InstalledAs(OldKey, OldMarker);
                if (old != null && Same(old, folder)) folder = Beside(old);
                folder = folder ?? Installed() ?? (old != null ? Beside(old) : DefaultFolder);
                if (!quiet) { Application.Run(new SetupWindow(folder, old, update, filesOnly)); return 0; }
                Install(folder, old, false, filesOnly, null);
                return 0;
            }
            return Uninstall(args, quiet);
        }
        catch (Exception e)
        {
            if (quiet) Console.Error.WriteLine(e.Message); else MessageBox.Show(e.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    /// Where an earlier setup put it.
    public static string Installed() { return InstalledAs(AppKey, Marker); }
    static string InstalledAs(string key, string marker)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key))
        {
            var p = k == null ? null : k.GetValue("InstallLocation") as string;
            return !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, marker)) ? p : null;
        }
    }
    static bool Same(string a, string b) { return a != null && b != null && Path.GetFullPath(a).TrimEnd('\\').Equals(Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
    /// Where Raptra goes when the old program was in `old`: the usual place, or next to it when the user had picked one.
    static string Beside(string old)
    {
        var home = Path.GetDirectoryName(Path.GetFullPath(old).TrimEnd('\\'));
        return home == null ? DefaultFolder : Path.Combine(home, Name);
    }

    public static List<Process> Running(string folder)
    {
        var o = new List<Process>();
        var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.MainModule.FileName.StartsWith(root, StringComparison.OrdinalIgnoreCase) && p.Id != Process.GetCurrentProcess().Id) o.Add(p); }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
        }
        return o;
    }

    public static void Close(string folder)
    {
        foreach (var p in Running(folder)) try { p.Kill(); p.WaitForExit(5000); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
    }

    /// Virus scanners read a program file for minutes after it ran (McAfee does), so others may go on reading while it is
    /// replaced. A file that is really locked gets up to 15 s to become free.
    static void Extract(ZipArchiveEntry e, string to)
    {
        for (var tries = 0; ; tries++)
            try
            {
                using (var from = e.Open())
                using (var f = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) from.CopyTo(f);
                File.SetLastWriteTime(to, e.LastWriteTime.DateTime);
                return;
            }
            catch (Exception x)
            {
                if (!(x is IOException || x is UnauthorizedAccessException) || x is DirectoryNotFoundException || x is PathTooLongException || tries >= 60) throw;
                System.Threading.Thread.Sleep(250);
            }
    }

    /// `old`: the folder of the program from before the new name, or null.
    public static void Install(string folder, string old, bool desktop, bool filesOnly, Action<double> progress)
    {
        var marker = Path.Combine(folder, Marker);
        // Only an empty folder or an earlier Raptra: nobody else's files are ever replaced.
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any() && !File.Exists(marker))
            throw new InvalidOperationException("That folder already has other files in it. Pick an empty folder.");
        if (Running(folder).Count > 0 || old != null && Running(old).Count > 0) throw new InvalidOperationException((old != null ? "The old version" : Name) + " is running. Quit it from the icon by the clock, then try again.");
        Directory.CreateDirectory(folder);
        var had = File.Exists(marker) ? File.ReadAllLines(marker).ToList() : new List<string>();
        var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        var now = new List<string>();
        long total = 0, done = 0;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("files.zip"))
        using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
        {
            total = zip.Entries.Sum(e => e.Length);
            // Written first, so a stopped setup can be run again or removed.
            File.WriteAllLines(marker, zip.Entries.Where(e => e.Name.Length > 0).Select(e => e.FullName.Replace('/', '\\')).Union(had));
            foreach (var e in zip.Entries)
            {
                var to = Path.GetFullPath(Path.Combine(folder, e.FullName));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("This setup file is damaged. Download it again.");
                if (e.Name.Length == 0) { Directory.CreateDirectory(to); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                Extract(e, to);
                now.Add(e.FullName.Replace('/', '\\'));
                done += e.Length;
                if (progress != null) progress(total == 0 ? 1 : (double)done / total);
            }
        }
        // What the last version had and this one does not.
        foreach (var gone in had.Except(now, StringComparer.OrdinalIgnoreCase)) Delete(root, gone);
        File.WriteAllLines(marker, now);
        var exe = Path.Combine(folder, "Raptra.exe");
        // Windows checks new files on first use. Better here than when Raptra is first opened.
        if (progress != null) progress(2);
        try { using (var p = Process.Start(new ProcessStartInfo(exe, "--warm") { UseShellExecute = false, WorkingDirectory = folder })) if (!p.WaitForExit(45000)) p.Kill(); }
        catch (System.ComponentModel.Win32Exception)
        {
            // Something on this PC does not let it start: then nobody loses the program that works.
            if (old != null) throw new InvalidOperationException("Windows did not let Raptra start, so the old program was left as it is. Check your virus scanner, then run this again.");
        }
        catch (InvalidOperationException) { }
        // Raptra is there and starts: now the old program can go.
        if (old != null && !Same(old, folder)) RemoveFiles(old, OldMarker);
        if (filesOnly) return;

        Shortcut(StartMenu(Name), exe, folder);
        Shortcut(SendTo, exe, folder, "--to-phone");
        if (desktop || old != null && File.Exists(Desktop(OldName))) Shortcut(Desktop(Name), exe, folder);
        if (old != null)
        {
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (run != null && run.GetValue(OldName) != null) { run.SetValue(Name, "\"" + exe + "\" --tray"); run.DeleteValue(OldName, false); }
            foreach (var l in new[] { StartMenu(OldName), Desktop(OldName) }) try { File.Delete(l); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Registry.CurrentUser.DeleteSubKeyTree(OldKey, false);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
        {
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", Name);
            k.SetValue("DisplayIcon", exe);
            k.SetValue("InstallLocation", folder);
            k.SetValue("UninstallString", "\"" + Path.Combine(folder, "Uninstall.exe") + "\"");
            k.SetValue("QuietUninstallString", "\"" + Path.Combine(folder, "Uninstall.exe") + "\" /S");
            k.SetValue("EstimatedSize", (int)(total / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    static void Shortcut(string file, string exe, string folder, string with = "")
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic l = shell.CreateShortcut(file);
        l.TargetPath = exe;
        l.Arguments = with;
        l.WorkingDirectory = folder;
        l.Description = "Sees. Dives. Strikes.";
        l.Save();
    }

    static void Delete(string root, string relative)
    {
        var f = Path.GetFullPath(Path.Combine(root, relative));
        if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// Only what setup put there.
    static void RemoveFiles(string folder, string marker)
    {
        var list = Path.Combine(folder, marker);
        if (!File.Exists(list)) return;
        var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        foreach (var f in File.ReadAllLines(list)) Delete(root, f);
        Delete(root, marker);
        foreach (var d in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).ToList()) Empty(d);
        Empty(folder);
    }

    static int Uninstall(string[] args, bool quiet)
    {
        var from = args.FirstOrDefault(a => a.StartsWith("/FROM=", StringComparison.OrdinalIgnoreCase));
        if (from == null)
        {
            // Runs from a copy, because a program cannot remove its own file.
            var here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var copy = Path.Combine(Path.GetTempPath(), "Uninstall-Raptra-" + Process.GetCurrentProcess().Id + ".exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, copy, true);
            var p = Process.Start(new ProcessStartInfo(copy, "\"/FROM=" + here + "\"" + (quiet ? " /S" : "") + (args.Contains("/FILESONLY") ? " /FILESONLY" : "")) { UseShellExecute = false });
            if (quiet) { return 0; }
            return p == null ? 1 : 0;
        }
        var folder = Path.GetFullPath(from.Substring(6));
        var marker = Path.Combine(folder, Marker);
        if (!File.Exists(marker)) throw new InvalidOperationException("Raptra was not found in " + folder + ".");
        var data = false;
        if (!quiet)
        {
            using (var w = new RemoveWindow()) { if (w.ShowDialog() != DialogResult.OK) return 0; data = w.Data; }
        }
        else Thread.Sleep(700); // the program that started this copy has to end first
        Close(folder);
        RemoveFiles(folder, Marker);
        if (!args.Contains("/FILESONLY"))
        {
            foreach (var l in new[] { StartMenu(Name), Desktop(Name), SendTo }) try { File.Delete(l); } catch (IOException) { }
            Registry.CurrentUser.DeleteSubKeyTree(AppKey, false);
            // The voice profile that the speech helper made for itself (OwnProfile in RaptraSpeech.cs).
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Speech\RecoProfiles\Tokens\{6B1D3C52-7E0A-4F6E-9B57-524150545241}", false);
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (run != null) run.DeleteValue(Name, false);
            if (data) RemoveData();
        }
        if (!quiet) using (var w = new GoneWindow(data)) w.ShowDialog();
        return 0;
    }

    static void Empty(string d) { try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    static void RemoveData()
    {
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Raptra");
        foreach (var f in new[] { "settings.json", "history.json", "memory.json", "memory.jsonl", "memory.copy.jsonl", "memory.damaged.jsonl", "alarms.json", "workflows.json", "unfinished.json", "running.txt", "moved.json", "raptra.log", "raptra.log.1" }) try { File.Delete(Path.Combine(d, f)); } catch (IOException) { }
        Empty(d);
        // Saved keys and the secrets of connected phones.
        uint n; IntPtr all;
        if (!CredEnumerateW("Raptra:*", 0, out n, out all)) return;
        var names = new List<string>();
        for (var i = 0; i < n; i++) names.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(Marshal.ReadIntPtr(all, i * IntPtr.Size), 8)));
        CredFree(all);
        foreach (var k in names) CredDeleteW(k, 1, 0);
    }
}

/// The look of Raptra: dark, with two opposite corners cut off.
static class Look
{
    public static readonly Color Obsidian = Hex(0x0a0c0f), Steel = Hex(0x14181d), Raised = Hex(0x1d232a), Edge = Hex(0x2c343d), Bone = Hex(0xf2f5ec), Shade = Hex(0xb9c0b2), Soft = Hex(0xa3aca0), Volt = Hex(0xc8ff2e), Bad = Hex(0xff4d5e);
    static Color Hex(int c) { return Color.FromArgb(c >> 16 & 255, c >> 8 & 255, c & 255); }
    static readonly string Family = FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";
    public static Font Font(float size, bool strong) { return new Font(Family, size, strong ? FontStyle.Bold : FontStyle.Regular); }

    public static GraphicsPath Cut(RectangleF r, float c)
    {
        var p = new GraphicsPath();
        p.AddPolygon(new[] { new PointF(r.X, r.Y), new PointF(r.Right - c, r.Y), new PointF(r.Right, r.Y + c), new PointF(r.Right, r.Bottom), new PointF(r.X + c, r.Bottom), new PointF(r.X, r.Bottom - c) });
        return p;
    }

    static readonly float[][] Wing = { new float[] { 0, 15, 30, 22, 45, 35, 50, 32.5f, 55, 35, 70, 22, 100, 15, 88, 36, 70, 42, 54.5f, 50.5f, 59, 62, 56, 80, 50, 98, 44, 80, 41, 62, 45.5f, 50.5f, 30, 42, 12, 36 }, new float[] { 17, 49.5f, 25, 60, 37.5f, 63, 40, 79, 27, 68 }, new float[] { 83, 49.5f, 75, 60, 62.5f, 63, 60, 79, 73, 68 } },
        Far = { new float[] { 50, 32.5f, 55, 35, 70, 22, 100, 15, 88, 36, 70, 42, 54.5f, 50.5f, 59, 62, 56, 80, 50, 98 }, new float[] { 83, 49.5f, 75, 60, 62.5f, 63, 60, 79, 73, 68 } },
        Eyes = { new float[] { 14.5f, 40, 30, 46, 41.5f, 52, 38, 58.5f, 25.5f, 56 }, new float[] { 85.5f, 40, 70, 46, 58.5f, 52, 62, 58.5f, 74.5f, 56 } };
    static readonly float[][] LetterR = { new float[] { 0, 0, 60, 0, 78, 18, 78, 44, 64, 58.5f, 80, 100, 55.5f, 100, 41.5f, 64, 31, 64, 22, 73, 22, 100, 0, 100 }, new float[] { 22, 20, 22, 44, 50, 44, 56, 38, 56, 26, 50, 20 } },
        LetterA = { new float[] { 32, 0, 56, 0, 88, 100, 64.5f, 100, 44, 33, 23.5f, 100, 0, 100 } },
        LetterP = { new float[] { 0, 0, 60, 0, 78, 18, 78, 46, 60, 64, 31, 64, 22, 73, 22, 100, 0, 100 }, new float[] { 22, 20, 22, 44, 50, 44, 56, 38, 56, 26, 50, 20 } },
        LetterT = { new float[] { 0, 0, 82, 0, 75, 20, 52, 20, 52, 91, 41, 100, 30, 91, 30, 20, 7, 20 } };

    static void Fill(Graphics g, Color c, float x, float y, float k, float[][] shapes)
    {
        using (var p = new GraphicsPath())
        using (var b = new SolidBrush(c))
        {
            foreach (var s in shapes)
            {
                var o = new PointF[s.Length / 2];
                for (var i = 0; i < o.Length; i++) o[i] = new PointF(x + s[2 * i] * k, y + s[2 * i + 1] * k);
                p.AddPolygon(o);
            }
            g.FillPath(b, p);
        }
    }
    public static void Raptor(Graphics g, float x, float y, float size, Color eye)
    {
        var k = size / 100;
        Fill(g, Bone, x, y, k, Wing);
        Fill(g, Shade, x, y, k, Far);
        using (var p = new GraphicsPath())
        {
            foreach (var s in Eyes) { var o = new PointF[s.Length / 2]; for (var i = 0; i < o.Length; i++) o[i] = new PointF(x + s[2 * i] * k, y + s[2 * i + 1] * k); p.AddPolygon(o); }
            for (var i = 3; i > 0; i--) using (var w = new Pen(Color.FromArgb(26, eye), i * 5 * k) { LineJoin = LineJoin.Round }) g.DrawPath(w, p);
        }
        Fill(g, eye, x, y, k, Eyes);
    }
    /// The name as the logo has it. 533 wide where it is 100 high.
    public static void Wordmark(Graphics g, float x, float y, float height)
    {
        var k = height / 100;
        var all = new[] { LetterR, LetterA, LetterP, LetterT, LetterR, LetterA };
        var at = new float[] { 0, 85, 184, 269, 360, 445 };
        for (var i = 0; i < all.Length; i++) Fill(g, Bone, x + at[i] * k, y, k, all[i]);
    }
}

/// A button with two corners cut off.
sealed class CutButton : Button
{
    readonly bool _main;
    bool _over;
    public CutButton(bool main)
    {
        _main = main;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { _over = true; Invalidate(); };
        MouseLeave += delegate { _over = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var k = Height / 40f;
        using (var p = Look.Cut(new RectangleF(1, 1, Width - 3, Height - 3), 10 * k))
        using (var b = new SolidBrush(!Enabled ? Look.Steel : _main ? _over ? Color.FromArgb(218, 255, 112) : Look.Volt : _over ? Look.Edge : Look.Raised))
        using (var line = new Pen(Focused ? Look.Bone : _main ? b.Color : Look.Edge, Focused ? 2 * k : k))
        {
            g.FillPath(b, p);
            g.DrawPath(line, p);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Look.Soft : _main ? Look.Obsidian : Look.Bone, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
    protected override bool ShowFocusCues { get { return false; } }
}

/// Close and minimise, up in the corner.
sealed class Corner : Button
{
    readonly bool _close;
    bool _over;
    public Corner(bool close)
    {
        _close = close;
        TabStop = false;
        AccessibleName = close ? "Close" : "Minimize";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { _over = true; Invalidate(); };
        MouseLeave += delegate { _over = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_over ? _close ? Look.Bad : Look.Raised : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = Width / 2f, y = Height / 2f, r = Height * 0.17f;
        using (var p = new Pen(_over ? Look.Bone : Look.Soft, Height / 22f))
            if (_close) { g.DrawLine(p, x - r, y - r, x + r, y + r); g.DrawLine(p, x - r, y + r, x + r, y - r); }
            else g.DrawLine(p, x - r, y, x + r, y);
    }
}

/// On or off, as a slanted switch.
sealed class Switch : CheckBox
{
    public Switch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Height / 26f, y = 4 * k;
        using (var p = Look.Cut(new RectangleF(1, y, 38 * k, 18 * k), 5 * k))
        using (var b = new SolidBrush(Checked ? Look.Volt : Look.Steel))
        using (var line = new Pen(Focused ? Look.Bone : Checked ? Look.Volt : Look.Soft, Focused ? 2 * k : 1.2f * k)) { g.FillPath(b, p); g.DrawPath(line, p); }
        var x = (Checked ? 20 : 5) * k;
        using (var b = new SolidBrush(Checked ? Look.Obsidian : Look.Soft)) g.FillPolygon(b, new[] { new PointF(x + 4 * k, y + 4 * k), new PointF(x + 15 * k, y + 4 * k), new PointF(x + 11 * k, y + 14 * k), new PointF(x, y + 14 * k) });
        TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(50 * k), 0, Width - (int)(50 * k), Height), Look.Bone, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// How far it is: feathers that light up one after the other.
sealed class Feathers : Control
{
    double _share;
    public double Share { set { _share = value; Invalidate(); } }
    public Feathers()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.ProgressBar;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const int all = 36;
        float w = (Width - Height * 0.6f) / all, slant = Height * 0.6f;
        for (var i = 0; i < all; i++)
        {
            var x = i * w;
            var lit = Math.Max(0, Math.Min(1, _share * all - i));
            using (var b = new SolidBrush(Color.FromArgb((int)(Look.Raised.R + (Look.Volt.R - Look.Raised.R) * lit), (int)(Look.Raised.G + (Look.Volt.G - Look.Raised.G) * lit), (int)(Look.Raised.B + (Look.Volt.B - Look.Raised.B) * lit))))
                g.FillPolygon(b, new[] { new PointF(x + slant, 0), new PointF(x + slant + w * 0.6f, 0), new PointF(x + w * 0.6f, Height), new PointF(x, Height) });
        }
    }
}

/// What all windows here share: the raptor on the left, the words on the right.
abstract class Page : Form
{
    const int Side = 214, Corners = 26;
    protected float K;
    protected Color Eye = Look.Volt;
    protected Page(string title, int w, int h)
    {
        using (var g = CreateGraphics()) K = g.DpiX / 96f;
        AutoScaleMode = AutoScaleMode.None;
        Text = title;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(S(w), S(h));
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Look.Obsidian;
        ForeColor = Look.Bone;
        Font = Look.Font(10, false);
        DoubleBuffered = true;
        using (var p = Look.Cut(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), S(Corners))) Region = new Region(p);
        var close = new Corner(true) { Bounds = new Rectangle(S(w - 74), S(8), S(36), S(32)) };
        close.Click += delegate { Close(); };
        var less = new Corner(false) { Bounds = new Rectangle(S(w - 112), S(8), S(36), S(32)) };
        less.Click += delegate { WindowState = FormWindowState.Minimized; };
        Controls.Add(close);
        Controls.Add(less);
    }
    protected int S(double v) { return (int)Math.Round(v * K); }
    protected int Left0 { get { return Side + 34; } }
    protected Label Words(string text, int y, int w, int h, float size, bool strong, Color c)
    {
        var l = new Label { Text = text, Bounds = new Rectangle(S(Left0), S(y), S(w), S(h)), Font = Look.Font(size, strong), ForeColor = c, BackColor = BackColor, UseMnemonic = false };
        Controls.Add(l);
        return l;
    }
    protected Button Push(string text, int x, int y, int w, bool main)
    {
        var b = new CutButton(main) { Text = text, Bounds = new Rectangle(S(x), S(y), S(w), S(40)), Font = Look.Font(10.5f, true) };
        Controls.Add(b);
        return b;
    }
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ClassStyle |= 0x20000; p.Style |= 0x20000; return p; } } // a shadow, and minimising from the taskbar
    /// It has no title bar, so it is moved by any empty place.
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x84 && (int)m.Result == 1) m.Result = (IntPtr)2;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Obsidian);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Look.Steel)) g.FillRectangle(b, 0, 0, S(Side), ClientSize.Height);
        using (var p = new Pen(Look.Edge, K)) { g.DrawLine(p, S(Side), 0, S(Side), ClientSize.Height); using (var o = Look.Cut(new RectangleF(0.5f, 0.5f, ClientSize.Width - 1.5f, ClientSize.Height - 1.5f), S(Corners))) g.DrawPath(p, o); }
        using (var p = new Pen(Eye, 4 * K)) { g.DrawLine(p, ClientSize.Width - S(Corners), 0, ClientSize.Width, S(Corners)); g.DrawLine(p, 0, ClientSize.Height - S(Corners), S(Corners), ClientSize.Height); }
        var y = ClientSize.Height / 2f - 112 * K;
        Look.Raptor(g, S(42), y, S(130), Eye);
        Look.Wordmark(g, S(42), y + 150 * K, 24.4f * K);
        using (var f = Look.Font(9.5f, true)) TextRenderer.DrawText(g, "Sees. Dives. Strikes.", f, new Point(S(39), (int)(y + 186 * K)), Look.Volt);
    }
}

sealed class SetupWindow : Page
{
    readonly Label _title, _note, _where;
    readonly TextBox _folder;
    readonly Button _go, _change;
    readonly CheckBox _desktop;
    readonly Feathers _bar;
    bool _done, _busy;
    readonly bool _alone, _filesOnly;
    readonly string _old;

    /// `alone`: it goes through without a click, because the user said so in the app already.
    /// `old`: where the program from before the new name is.
    public SetupWindow(string folder, string old, bool alone, bool filesOnly) : base("Raptra setup", 700, 420)
    {
        _alone = alone; _filesOnly = filesOnly; _old = old;
        var update = old == null && Setup.Installed() != null;
        _title = Words(old != null ? "New name, new wings" : update ? "Update Raptra" : "Land it on this PC", 74, 420, 40, 20, true, Look.Bone);
        _note = Words(old != null ? "Freefall for Windows is Raptra now. It takes the old one’s place and keeps your settings, history, saved keys and phones."
            : "For you only, about 280 MB, without administrator rights. Everything it needs is inside.", 120, 412, 66, 10.5f, false, Look.Soft);
        _where = Words("GOES TO", 196, 200, 18, 8.5f, true, Look.Soft);
        _folder = new TextBox { Text = folder, Bounds = new Rectangle(S(Left0), S(222), S(300), S(26)), ReadOnly = true, BackColor = Look.Steel, ForeColor = Look.Bone, BorderStyle = BorderStyle.FixedSingle, Font = Look.Font(10, false), AccessibleName = "Folder" };
        Controls.Add(_folder);
        _change = Push("Change…", Left0 + 312, 213, 100, false);
        _change.Click += delegate
        {
            using (var d = new FolderBrowserDialog { Description = "Where should Raptra go?" })
                if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = Path.Combine(d.SelectedPath, Setup.Name);
        };
        _desktop = new Switch { Text = "Also put an icon on the desktop", Bounds = new Rectangle(S(Left0), S(268), S(400), S(26)), Font = Look.Font(10, false) };
        Controls.Add(_desktop);
        _bar = new Feathers { Bounds = new Rectangle(S(Left0), S(224), S(412), S(26)), Visible = false, AccessibleName = "Progress" };
        Controls.Add(_bar);
        _go = Push(old != null ? "Take over" : update ? "Update" : "Install", Left0 + 262, 340, 150, true);
        _go.Click += delegate { if (_done) Open(); else Go(); };
        AcceptButton = _go;
        ActiveControl = _go;
        FormClosing += delegate(object s, FormClosingEventArgs e) { if (_busy) e.Cancel = true; };
        if (!alone) return;
        _title.Text = old != null ? "Becoming Raptra…" : "Updating Raptra…";
        _note.Text = "Waiting until it has closed.";
        _go.Visible = _folder.Visible = _where.Visible = _change.Visible = _desktop.Visible = false;
        var tries = 0;
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        t.Tick += delegate { if (Runs() && ++tries < 100) return; t.Stop(); Go(); };
        Shown += delegate { t.Start(); };
    }

    bool Runs() { return Setup.Running(_folder.Text).Count > 0 || _old != null && Setup.Running(_old).Count > 0; }

    void Go()
    {
        var folder = _folder.Text;
        if (Runs())
        {
            using (var w = new AskWindow("It is still running", "Close " + (_old != null ? "the old version" : "Raptra") + " and go on?", "Close it"))
                if (w.ShowDialog(this) != DialogResult.OK)
                {
                    if (_alone) { _note.Text = "It is still running. Close it, then press the button."; _go.Text = "Go on"; _go.Visible = true; }
                    return;
                }
            Setup.Close(folder);
            if (_old != null) Setup.Close(_old);
        }
        _busy = true;
        _go.Enabled = _folder.Visible = _where.Visible = _change.Visible = _desktop.Visible = false;
        _go.Visible = false; // nothing to press
        _bar.Share = 0;
        _bar.Visible = true;
        _title.Text = _old != null ? "Becoming Raptra…" : _alone ? "Updating Raptra…" : "Landing…";
        _note.Text = "This takes about half a minute.";
        var desktop = _desktop.Checked;
        var t = new Thread(delegate()
        {
            Exception wrong = null;
            try { Setup.Install(folder, _old, desktop, _filesOnly, delegate(double p) { BeginInvoke((Action)delegate { if (p > 1) { _note.Text = "Getting it ready for the first start…"; p = 1; } _bar.Share = p; }); }); }
            catch (Exception e) { wrong = e; }
            BeginInvoke((Action)delegate { Finished(wrong); });
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    void Finished(Exception wrong)
    {
        _busy = false;
        _go.Enabled = _go.Visible = true;
        _bar.Visible = false;
        Eye = wrong != null ? Look.Bad : Look.Volt;
        Invalidate();
        if (wrong != null)
        {
            _title.Text = "That did not work";
            _note.Text = wrong.Message;
            _folder.Visible = _where.Visible = _change.Visible = _desktop.Visible = true;
            _go.Text = "Try again";
            return;
        }
        _done = true;
        _title.Text = "Raptra is ready";
        _note.Text = "It is in the Start menu, and by the clock while it runs.";
        _go.Text = "Open Raptra";
        if (_alone) { if (_filesOnly) Close(); else Open(); }
    }

    void Open()
    {
        // Through the shell, so it starts as you and not as a part of setup.
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.Combine(_folder.Text, "Raptra.exe") + "\"") { UseShellExecute = false });
        Close();
    }
}

/// One question, or one thing to know.
class AskWindow : Page
{
    public AskWindow(string title, string note, string yes, bool no = true) : base("Raptra setup", 640, 300)
    {
        Words(title, 66, 360, 38, 17, true, Look.Bone);
        Words(note, 108, 356, 66, 10.5f, false, Look.Soft);
        var y = Push(yes, Left0 + 220, 224, 130, true);
        y.DialogResult = DialogResult.OK;
        AcceptButton = y;
        ActiveControl = y;
        if (!no) return;
        var n = Push("Cancel", Left0 + 104, 224, 106, false);
        n.DialogResult = DialogResult.Cancel;
        CancelButton = n;
    }
}

sealed class RemoveWindow : AskWindow
{
    readonly CheckBox _data;
    public bool Data { get { return _data.Checked; } }
    public RemoveWindow() : base("Remove Raptra?", "The program goes. The rest is up to you.", "Remove")
    {
        Text = "Remove Raptra";
        _data = new Switch { Text = "Also remove settings, history, memory and keys", Bounds = new Rectangle(S(Left0), S(172), S(370), S(26)), Font = Look.Font(10, false) };
        Controls.Add(_data);
    }
}

sealed class GoneWindow : AskWindow
{
    public GoneWindow(bool data) : base("Raptra was removed", data ? "Settings, history, memory and saved keys are gone too." : "Your settings, history, memory and saved keys were kept.", "Close", false) { Text = "Remove Raptra"; }
}
