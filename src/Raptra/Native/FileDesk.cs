using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

/// What Windows can do with a file that came from the phone: show it, print it, lay it on the clipboard, and turn a PDF into pictures.
public static unsafe class FileDesk
{
    /// `RAPTRA_PC=pretend`: a test opens and prints nothing.
    static readonly bool Still = Environment.GetEnvironmentVariable("RAPTRA_PC") == "pretend";

    public static void Open(string path) { if (!Still) Shell(path, null); }
    public static void Print(string path) { if (!Still) Shell(path, "print"); }
    static void Shell(string path, string? verb)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = verb ?? "" })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { throw new LineException(verb is null ? $"open_failed: Windows has no app that opens {Path.GetFileName(path)}" : $"open_failed: Windows cannot print {Path.GetFileName(path)} by itself. Open it and print it there"); }
    }

    /// The same as Copy in the Explorer, so whatever takes a file or a picture from there takes it from here.
    public static void Copy(IReadOnlyList<string> paths)
    {
        Exception? wrong = null;
        var t = new Thread(() =>
        {
            try
            {
                var all = new StringCollection();
                foreach (var p in paths) all.Add(p);
                var data = new System.Windows.DataObject();
                data.SetFileDropList(all);
                data.SetData("Preferred DropEffect", new MemoryStream([1, 0, 0, 0]));
                System.Windows.Clipboard.SetDataObject(data, true);
            }
            catch (Exception e) { wrong = e; }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(5000);
        if (wrong is not null) { Log.Write($"clipboard: {wrong.GetType().Name}"); throw new LineException("open_failed: another app is using the clipboard"); }
    }

    /// On a thread of the kind that the Explorer and the clipboard want.
    static T Asked<T>(Func<T> what, T otherwise, int ms = 5000)
    {
        var got = otherwise;
        var t = new Thread(() => { try { got = what(); } catch (Exception e) { Log.Write($"files: {e.GetType().Name}"); } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return t.Join(ms) ? got : otherwise;
    }

    /// What is selected in this window of the Explorer, or on the desktop. Nothing for any other window.
    public static List<string> Selected(nint window)
    {
        var name = Win32.ClassName(window);
        if (name is not ("CabinetWClass" or "Progman" or "WorkerW")) return [];
        var title = Win32.Title(window);
        return Asked(() =>
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            dynamic all = shell.Windows();
            var tabs = new List<(string Name, List<string> Files)>();
            void Look(dynamic w) { var files = new List<string>(); foreach (dynamic i in w.Document.SelectedItems()) if ((string)i.Path is { Length: > 0 } p && (File.Exists(p) || Directory.Exists(p))) files.Add(p); tabs.Add(((string)w.LocationName, files)); }
            if (name != "CabinetWClass") { int at = 0; Look(all.FindWindowSW(0, 0, 8, out at, 1)); }
            // Every tab says it is this window. The one in front gives the window its title.
            else for (var i = 0; i < (int)all.Count; i++) try { dynamic? w = all.Item(i); if (w is not null && (nint)(long)w.HWND == window) Look(w); } catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            var here = tabs.Where(t => t.Name.Length > 0 && title.StartsWith(t.Name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            return (here.Count > 0 ? here : tabs).Select(t => t.Files).FirstOrDefault(f => f.Count > 0) ?? [];
        }, []);
    }

    /// The folder that this window of the Explorer shows. Null: it is no such window, or shows something that is no folder.
    public static string? Folder(nint window)
    {
        if (Win32.ClassName(window) is not "CabinetWClass") return null;
        var title = Win32.Title(window);
        return Asked(() =>
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            dynamic all = shell.Windows();
            var tabs = new List<(string Name, string Path)>();
            for (var i = 0; i < (int)all.Count; i++) try { dynamic? w = all.Item(i); if (w is not null && (nint)(long)w.HWND == window) tabs.Add(((string)w.LocationName, (string)w.Document.Folder.Self.Path)); } catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            var here = tabs.Where(t => Directory.Exists(t.Path)).ToList();
            return here.Find(t => t.Name.Length > 0 && title.StartsWith(t.Name, StringComparison.CurrentCultureIgnoreCase)).Path ?? here.FirstOrDefault().Path;
        }, null);
    }

    /// What is on the clipboard, as files: those that were copied, a picture, or a text. New ones are put into `folder`.
    public static List<string> Copied(string folder) => Asked(() =>
    {
        if (System.Windows.Clipboard.ContainsFileDropList()) return [.. System.Windows.Clipboard.GetFileDropList().Cast<string>().Where(File.Exists)];
        Directory.CreateDirectory(folder);
        if (System.Windows.Clipboard.ContainsImage() && System.Windows.Clipboard.GetImage() is { } picture)
        {
            var file = Path.Combine(folder, $"Copied picture {DateTime.Now:yyyy-MM-dd HHmmss}.png");
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            // Some apps leave the part empty that says how solid a picture is. It would come out as nothing.
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.FormatConvertedBitmap(picture, System.Windows.Media.PixelFormats.Bgr32, null, 0)));
            using var f = File.Create(file);
            png.Save(f);
            return [file];
        }
        if (System.Windows.Clipboard.GetText() is { } text && text.Trim().Length > 0) { var file = Path.Combine(folder, "Copied text.txt"); File.WriteAllText(file, text); return [file]; }
        return new List<string>();
    }, []);

    // PDF, with what Windows itself has for it. Its classes are of a kind that .NET only takes with an extra library of 25 MB,
    // so they are called here as what they are: tables of functions. The numbers are those of Windows.Data.winmd.

    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out nint h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll")] static extern int RoActivateInstance(nint name, out nint it);
    [DllImport("combase.dll")] static extern int RoInitialize(int kind);
    [DllImport("shcore.dll", CharSet = CharSet.Unicode)] static extern int CreateRandomAccessStreamOnFile(string path, uint mode, in Guid iid, out nint stream);

    static readonly Guid Statics = new("433a0b5f-c007-4788-90f2-08143d922599"), Options = new("3c98056f-b7cf-4c29-9a04-52d90267f425"), Stream = new("905a0fe1-bc53-11df-8c49-001e4fc686da"), Later = new("00000036-0000-0000-c000-000000000046"), Jpeg = new("1a34f5c1-4a5a-46dc-b644-1f4567e7a676");

    static nint At(nint it, int n) => ((nint**)it)[0][n];
    static void Must(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    static void Free(nint it) { if (it != 0) Marshal.Release(it); }
    static nint Ask(nint it, Guid iid) { Must(Marshal.QueryInterface(it, in iid, out var o)); return o; }
    static T Named<T>(string name, Func<nint, T> with) { Must(WindowsCreateString(name, name.Length, out var h)); try { return with(h); } finally { WindowsDeleteString(h); } }

    /// Waits for something that Windows does on its own, and says whether it worked.
    static void Wait(nint operation, long until)
    {
        var info = Ask(operation, Later);
        try
        {
            while (true)
            {
                int status;
                Must(((delegate* unmanaged[Stdcall]<nint, int*, int>)At(info, 7))(info, &status));
                if (status == 1) return;
                if (status != 0) { int hr; ((delegate* unmanaged[Stdcall]<nint, int*, int>)At(info, 8))(info, &hr); Must(hr); throw new COMException("stopped"); }
                if (Environment.TickCount64 > until) { ((delegate* unmanaged[Stdcall]<nint, int>)At(info, 9))(info); throw new TimeoutException(); }
                Thread.Sleep(4);
            }
        }
        finally { Free(info); }
    }

    [DllImport("kernel32.dll")] static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern int TerminateProcess(nint process, uint code);
    static volatile bool _drew;
    /// Windows draws a PDF with the driver of the graphics card, and that of AMD (atidxx64.dll) falls over when a program ends after it.
    /// To be called last of all, when everything is saved: the program is over then, and no driver is asked any more.
    public static void EndIfDrawn(int code) { if (_drew) TerminateProcess(GetCurrentProcess(), (uint)code); }

    /// The first pages as JPEG files `to`-1.jpg and so on, `edge` high or wide. Pages: how many it has. Nothing: it cannot be read, or has a password.
    public static (List<string> Files, int Pages) Pages(string pdf, string to, int most, int edge, int seconds = 40)
    {
        var files = new List<string>();
        nint factory = 0, stream = 0, loading = 0, doc = 0;
        var pages = 0u;
        var until = Environment.TickCount64 + seconds * 1000;
        try
        {
            RoInitialize(1);
            _drew = true;
            factory = Named("Windows.Data.Pdf.PdfDocument", h => { Must(RoGetActivationFactory(h, in Statics, out var f)); return f; });
            Must(CreateRandomAccessStreamOnFile(pdf, 0, in Stream, out stream));
            Must(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)At(factory, 8))(factory, stream, &loading));
            Wait(loading, until);
            Must(((delegate* unmanaged[Stdcall]<nint, nint*, int>)At(loading, 8))(loading, &doc));
            Must(((delegate* unmanaged[Stdcall]<nint, uint*, int>)At(doc, 7))(doc, &pages));
            for (var i = 0u; i < Math.Min(pages, (uint)most); i++)
            {
                nint page = 0, how = 0, own = 0, into = 0, work = 0;
                var file = $"{to}-{i + 1}.jpg";
                try
                {
                    Must(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)At(doc, 6))(doc, i, &page));
                    (float W, float H) size;
                    Must(((delegate* unmanaged[Stdcall]<nint, void*, int>)At(page, 10))(page, &size));
                    own = Named("Windows.Data.Pdf.PdfPageRenderOptions", h => { Must(RoActivateInstance(h, out var o)); return o; });
                    how = Ask(own, Options);
                    var scale = edge / Math.Max(1f, Math.Max(size.W, size.H));
                    Must(((delegate* unmanaged[Stdcall]<nint, uint, int>)At(how, 9))(how, (uint)Math.Max(1, Math.Round(size.W * scale))));
                    Must(((delegate* unmanaged[Stdcall]<nint, uint, int>)At(how, 11))(how, (uint)Math.Max(1, Math.Round(size.H * scale))));
                    Must(((delegate* unmanaged[Stdcall]<nint, Guid, int>)At(how, 17))(how, Jpeg));
                    File.WriteAllBytes(file, []);
                    Must(CreateRandomAccessStreamOnFile(file, 1, in Stream, out into));
                    Must(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)At(page, 7))(page, into, how, &work));
                    Wait(work, until);
                }
                finally { Free(work); Free(into); Free(how); Free(own); Free(page); }
                files.Add(file);
            }
        }
        catch (Exception e) when (e is COMException or TimeoutException or IOException or UnauthorizedAccessException or ArgumentException or NotImplementedException or InvalidCastException or DllNotFoundException) { Log.Write($"files: a PDF was not turned into pictures: {e.GetType().Name} {e.HResult:x8}, after {files.Count} of {pages} pages"); }
        finally { Free(doc); Free(loading); Free(stream); Free(factory); }
        return (files, (int)pages);
    }
}
