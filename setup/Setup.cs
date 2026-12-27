// Setup and uninstall for Freefall for Windows. One file, compiled with the C# compiler that is part of Windows.
// It installs for the current user only and never asks for administrator rights.
//   FreefallSetup.exe               the window
//   FreefallSetup.exe /S            no window
//   /D=<folder>                     where to (last argument, no quotes)
//   /FILESONLY                      only copy the files: no shortcuts, no entry in Installed apps
//   /UPDATE                         Freefall started it: wait until it has ended, replace it, start it again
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

[assembly: AssemblyTitle("Freefall for Windows Setup")]
[assembly: AssemblyProduct("Freefall for Windows")]
[assembly: AssemblyCopyright("Freefall contributors, MIT License")]
[assembly: AssemblyVersion("0.13.0.0")]
[assembly: AssemblyFileVersion("0.13.0.0")]

static class Setup
{
    public const string Name = "Freefall for Windows", Version = "0.13.0", Marker = "freefall-files.txt";
    const string AppKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FreefallForWindows";

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool CredDeleteW(string target, int type, int flags);
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);

    public static bool HasFiles { get { return Assembly.GetExecutingAssembly().GetManifestResourceInfo("files.zip") != null; } }
    public static string DefaultFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Freefall for Windows"); } }
    static string StartMenu { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); } }
    static string Desktop { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); } }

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
                if (!quiet) { Application.Run(new SetupWindow(folder ?? Installed() ?? DefaultFolder, update, filesOnly)); return 0; }
                Install(folder ?? Installed() ?? DefaultFolder, false, filesOnly, null);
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
    public static string Installed()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
        {
            var p = k == null ? null : k.GetValue("InstallLocation") as string;
            return !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, Marker)) ? p : null;
        }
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

    public static void Install(string folder, bool desktop, bool filesOnly, Action<double> progress)
    {
        var marker = Path.Combine(folder, Marker);
        // Only an empty folder or an earlier Freefall: nobody else's files are ever replaced.
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any() && !File.Exists(marker))
            throw new InvalidOperationException("That folder already has other files in it. Pick an empty folder.");
        if (Running(folder).Count > 0) throw new InvalidOperationException("Freefall is running. Quit it from the icon by the clock, then try again.");
        Directory.CreateDirectory(folder);
        var old = File.Exists(marker) ? File.ReadAllLines(marker).ToList() : new List<string>();
        var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        var now = new List<string>();
        long total = 0, done = 0;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("files.zip"))
        using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
        {
            total = zip.Entries.Sum(e => e.Length);
            // Written first, so a stopped setup can be run again or removed.
            File.WriteAllLines(marker, zip.Entries.Where(e => e.Name.Length > 0).Select(e => e.FullName.Replace('/', '\\')).Union(old));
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
        foreach (var gone in old.Except(now, StringComparer.OrdinalIgnoreCase)) Delete(root, gone);
        File.WriteAllLines(marker, now);
        var exe = Path.Combine(folder, "Freefall.exe");
        // Windows checks new files on first use. Better here than when Freefall is first opened.
        if (progress != null) progress(2);
        try { using (var p = Process.Start(new ProcessStartInfo(exe, "--warm") { UseShellExecute = false, WorkingDirectory = folder })) if (!p.WaitForExit(45000)) p.Kill(); }
        catch (System.ComponentModel.Win32Exception) { }
        catch (InvalidOperationException) { }
        if (filesOnly) return;

        Shortcut(StartMenu, exe, folder);
        if (desktop) Shortcut(Desktop, exe, folder);
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
        {
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "Freefall contributors");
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

    static void Shortcut(string file, string exe, string folder)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic l = shell.CreateShortcut(file);
        l.TargetPath = exe;
        l.WorkingDirectory = folder;
        l.Description = "Talk. It clicks.";
        l.Save();
    }

    static void Delete(string root, string relative)
    {
        var f = Path.GetFullPath(Path.Combine(root, relative));
        if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static int Uninstall(string[] args, bool quiet)
    {
        var from = args.FirstOrDefault(a => a.StartsWith("/FROM=", StringComparison.OrdinalIgnoreCase));
        if (from == null)
        {
            // Runs from a copy, because a program cannot remove its own file.
            var here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var copy = Path.Combine(Path.GetTempPath(), "Uninstall-Freefall-" + Process.GetCurrentProcess().Id + ".exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, copy, true);
            var p = Process.Start(new ProcessStartInfo(copy, "\"/FROM=" + here + "\"" + (quiet ? " /S" : "") + (args.Contains("/FILESONLY") ? " /FILESONLY" : "")) { UseShellExecute = false });
            if (quiet) { return 0; }
            return p == null ? 1 : 0;
        }
        var folder = Path.GetFullPath(from.Substring(6));
        var marker = Path.Combine(folder, Marker);
        if (!File.Exists(marker)) throw new InvalidOperationException("Freefall was not found in " + folder + ".");
        var data = false;
        if (!quiet)
        {
            using (var w = new RemoveWindow()) { if (w.ShowDialog() != DialogResult.OK) return 0; data = w.Data; }
        }
        else Thread.Sleep(700); // the program that started this copy has to end first
        Close(folder);
        var root = folder.TrimEnd('\\') + "\\";
        // Only what setup put there.
        foreach (var f in File.ReadAllLines(marker)) Delete(root, f);
        File.Delete(marker);
        foreach (var d in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).ToList()) Empty(d);
        Empty(folder);
        if (!args.Contains("/FILESONLY"))
        {
            foreach (var l in new[] { StartMenu, Desktop }) try { File.Delete(l); } catch (IOException) { }
            Registry.CurrentUser.DeleteSubKeyTree(AppKey, false);
            using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) if (run != null) run.DeleteValue("Freefall for Windows", false);
            if (data) RemoveData();
        }
        if (!quiet) MessageBox.Show("Freefall was removed." + (data ? "" : "\n\nYour settings, history and saved keys were kept."), Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 0;
    }

    static void Empty(string d) { try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    static void RemoveData()
    {
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Freefall");
        foreach (var f in new[] { "settings.json", "history.json", "memory.json", "freefall.log", "freefall.log.1" }) try { File.Delete(Path.Combine(d, f)); } catch (IOException) { }
        Empty(d);
        foreach (var k in new[] { "OPENROUTER_API_KEY", "OPENAI_API_KEY", "ANTHROPIC_API_KEY", "GEMINI_API_KEY", "DEEPSEEK_API_KEY" }) CredDeleteW("Freefall:" + k, 1, 0);
    }
}

/// Buttons and colours shared by both windows.
abstract class Page : Form
{
    public static readonly Color Orange = Color.FromArgb(217, 67, 27), Ink = Color.FromArgb(17, 19, 24), Soft = Color.FromArgb(74, 80, 92);
    protected float K;
    protected Page(int w, int h)
    {
        using (var g = CreateGraphics()) K = g.DpiX / 96f;
        AutoScaleMode = AutoScaleMode.None;
        Text = Setup.Name;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(S(w), S(h));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;
    }
    protected int S(double v) { return (int)Math.Round(v * K); }
    protected Label Words(string text, int x, int y, int w, int h, float size, bool bold, Color c)
    {
        var l = new Label { Text = text, Bounds = new Rectangle(S(x), S(y), S(w), S(h)), Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size), ForeColor = c, BackColor = Color.Transparent };
        Controls.Add(l);
        return l;
    }
    protected Button Push(string text, int x, int y, int w, bool primary)
    {
        var b = new Button { Text = text, Bounds = new Rectangle(S(x), S(y), S(w), S(34)), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Semibold", 9.5f), BackColor = primary ? Orange : Color.White, ForeColor = primary ? Color.White : Ink, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderColor = primary ? Orange : Color.FromArgb(205, 209, 216);
        Controls.Add(b);
        return b;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        var r = new Rectangle(0, 0, ClientSize.Width, S(92));
        using (var b = new LinearGradientBrush(r, Color.FromArgb(134, 174, 236), Color.FromArgb(246, 164, 128), 90f))
        {
            b.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(139, 178, 238), Color.FromArgb(203, 213, 235), Color.FromArgb(246, 200, 166), Color.FromArgb(245, 160, 124) }, Positions = new[] { 0f, .45f, .78f, 1f } };
            e.Graphics.FillRectangle(b, r);
        }
        using (var i = new Icon(Icon, 256, 256)) { e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic; using (var bmp = i.ToBitmap()) e.Graphics.DrawImage(bmp, S(26), S(22), S(48), S(48)); }
    }
}

sealed class SetupWindow : Page
{
    readonly Label _title, _note;
    readonly TextBox _folder;
    readonly Button _go, _change;
    readonly CheckBox _desktop;
    readonly ProgressBar _bar;
    bool _done, _busy;
    readonly bool _alone, _filesOnly;

    /// `alone`: it goes through without a click, because the user said so in Freefall already.
    public SetupWindow(string folder, bool alone, bool filesOnly) : base(500, 340)
    {
        _alone = alone; _filesOnly = filesOnly;
        var update = Setup.Installed() != null;
        _title = Words(update ? "Update Freefall" : "Install Freefall", 26, 110, 440, 34, 16, true, Ink);
        _note = Words("Talk. It clicks. Installs for you only, about 270 MB, without administrator rights. Everything it needs is included.", 28, 148, 444, 42, 9.5f, false, Soft);
        _folder = new TextBox { Text = folder, Bounds = new Rectangle(S(30), S(200), S(340), S(26)), ReadOnly = true, BackColor = Color.White, AccessibleName = "Folder" };
        Controls.Add(_folder);
        _change = Push("Change…", 380, 196, 92, false);
        _change.Click += delegate
        {
            using (var d = new FolderBrowserDialog { Description = "Where should Freefall go?" })
                if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = Path.Combine(d.SelectedPath, Setup.Name);
        };
        _desktop = new CheckBox { Text = "Also put an icon on the desktop", Bounds = new Rectangle(S(30), S(236), S(340), S(26)), ForeColor = Ink, BackColor = Color.White };
        Controls.Add(_desktop);
        _bar = new ProgressBar { Bounds = new Rectangle(S(30), S(206), S(442), S(8)), Maximum = 1000, Visible = false };
        Controls.Add(_bar);
        _go = Push(update ? "Update" : "Install", 342, 288, 130, true);
        _go.Click += delegate { if (_done) Open(); else Go(); };
        AcceptButton = _go;
        FormClosing += delegate(object s, FormClosingEventArgs e) { if (_busy) e.Cancel = true; };
        if (!alone) return;
        _title.Text = "Updating Freefall…";
        _note.Text = "Waiting until it has closed.";
        _go.Visible = _folder.Visible = _change.Visible = _desktop.Visible = false;
        var tries = 0;
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        t.Tick += delegate { if (Setup.Running(folder).Count > 0 && ++tries < 100) return; t.Stop(); Go(); };
        Shown += delegate { t.Start(); };
    }

    void Go()
    {
        var folder = _folder.Text;
        if (Setup.Running(folder).Count > 0)
        {
            if (MessageBox.Show(this, "Freefall is running. Close it and go on?", Setup.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            {
                if (_alone) { _note.Text = "Freefall is still running. Close it, then press Update."; _go.Visible = true; }
                return;
            }
            Setup.Close(folder);
        }
        _busy = true;
        _go.Enabled = _folder.Visible = _change.Visible = _desktop.Visible = false;
        if (_alone) _go.Visible = false; // nothing to press
        _bar.Visible = true;
        _title.Text = _alone ? "Updating Freefall…" : "Installing…";
        _note.Text = "This takes about half a minute.";
        var desktop = _desktop.Checked;
        var t = new Thread(delegate()
        {
            Exception wrong = null;
            try { Setup.Install(folder, desktop, _filesOnly, delegate(double p) { BeginInvoke((Action)delegate { if (p > 1) { _note.Text = "Getting it ready for the first start…"; p = 1; } _bar.Value = (int)(p * 1000); }); }); }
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
        if (wrong != null)
        {
            _title.Text = "That did not work";
            _note.Text = wrong.Message;
            _folder.Visible = _change.Visible = _desktop.Visible = true;
            _go.Text = "Try again";
            return;
        }
        _done = true;
        _title.Text = "Freefall is ready";
        _note.Text = "Find it in the Start menu as “Freefall for Windows”, and by the clock while it runs.";
        _go.Text = "Open Freefall";
        if (_alone) { if (_filesOnly) Close(); else Open(); }
    }

    void Open()
    {
        // Through the shell, so it starts as you and not as a part of setup.
        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.Combine(_folder.Text, "Freefall.exe") + "\"") { UseShellExecute = false });
        Close();
    }
}

sealed class RemoveWindow : Page
{
    readonly CheckBox _data;
    public bool Data { get { return _data.Checked; } }
    public RemoveWindow() : base(460, 270)
    {
        Words("Remove Freefall?", 26, 110, 400, 34, 16, true, Ink);
        _data = new CheckBox { Text = "Also remove my settings, history and saved keys", Bounds = new Rectangle(S(30), S(156), S(400), S(26)), ForeColor = Ink, BackColor = Color.White };
        Controls.Add(_data);
        var no = Push("Cancel", 206, 216, 100, false);
        var yes = Push("Remove", 316, 216, 116, true);
        no.DialogResult = DialogResult.Cancel;
        yes.DialogResult = DialogResult.OK;
        CancelButton = no;
    }
}
