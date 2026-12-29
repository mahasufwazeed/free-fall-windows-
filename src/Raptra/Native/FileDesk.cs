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
