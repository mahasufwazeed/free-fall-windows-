using System.Diagnostics;
using System.IO;
using Raptra.Core;

namespace Raptra.Native;

/// What macOS can do with a file that came from the phone: show it, print it, lay it on the clipboard, and turn a PDF into pictures.
public static class FileDesk
{
    static readonly bool Still = Environment.GetEnvironmentVariable("RAPTRA_PC") == "pretend";

    static bool Tool(string path, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true });
        return p is not null && p.WaitForExit(15_000) && p.ExitCode == 0;
    }
    public static void Open(string path) { if (!Still && !Tool("/usr/bin/open", path)) throw new LineException($"open_failed: this Mac has no app that opens {Path.GetFileName(path)}"); }
    public static void Print(string path) { if (!Still && !Tool("/usr/bin/lp", path)) throw new LineException($"open_failed: this Mac cannot print {Path.GetFileName(path)} by itself. Open it and print it there"); }
    public static void Copy(IReadOnlyList<string> paths) { if (Lib.CopyFiles(string.Join('\n', paths)) != 1) throw new LineException("open_failed: the clipboard did not take it"); }

    /// The first pages as JPEG files `to`-1.jpg and so on, `edge` high or wide. Pages: how many it has. Nothing: it cannot be read, or has a password.
    public static (List<string> Files, int Pages) Pages(string pdf, string to, int most, int edge, int seconds = 40)
    {
        var made = Lib.Pdf(pdf, to, most, edge, out var pages);
        return ([.. Enumerable.Range(1, made).Select(i => $"{to}-{i}.jpg")], pages);
    }
}
