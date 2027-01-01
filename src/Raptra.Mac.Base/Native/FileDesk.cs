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

    static string Said(string path, params string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, Environment = { ["LANG"] = "en_US.UTF-8" } });
            if (p is null) return "";
            var all = p.StandardOutput.ReadToEndAsync();
            // macOS may ask the user first whether Raptra may talk to the Finder.
            if (!p.WaitForExit(20_000)) { p.Kill(); return ""; }
            return p.ExitCode == 0 ? all.Result : "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return ""; }
    }
    static List<string> Lines(string said) => [.. said.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith('/') && (File.Exists(l) || Directory.Exists(l))).Select(l => l.TrimEnd('/'))];

    /// What is selected in the Finder. Nothing for the window of any other app.
    public static List<string> Selected(nint window) => !Processes.Name(WindowList.OwnerOf(window).Pid).Equals("Finder", StringComparison.OrdinalIgnoreCase) ? []
        : Lines(Said("/usr/bin/osascript", "-e", "set o to \"\"", "-e", "tell application \"Finder\" to set s to selection as alias list", "-e", "repeat with f in s", "-e", "set o to o & POSIX path of f & linefeed", "-e", "end repeat", "-e", "o"));

    /// The folder that is open in front in the Finder. Null: another app is in front, or no folder is open.
    public static string? Folder(nint window) => !Processes.Name(WindowList.OwnerOf(window).Pid).Equals("Finder", StringComparison.OrdinalIgnoreCase) ? null
        : Lines(Said("/usr/bin/osascript", "-e", "tell application \"Finder\" to POSIX path of (target of front window as alias)")).Find(Directory.Exists);

    /// What is on the clipboard, as files: those that were copied, or a text. New ones are put into `folder`.
    public static List<string> Copied(string folder)
    {
        if (Lines(Said("/usr/bin/osascript", "-e", "POSIX path of (the clipboard as «class furl»)")) is { Count: > 0 } files) return files;
        var text = Said("/usr/bin/pbpaste");
        if (text.Trim().Length == 0) return [];
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "Copied text.txt");
        File.WriteAllText(file, text);
        return [file];
    }

    /// The first pages as JPEG files `to`-1.jpg and so on, `edge` high or wide. Pages: how many it has. Nothing: it cannot be read, or has a password.
    public static (List<string> Files, int Pages) Pages(string pdf, string to, int most, int edge, int seconds = 40)
    {
        var made = Lib.Pdf(pdf, to, most, edge, out var pages);
        return ([.. Enumerable.Range(1, made).Select(i => $"{to}-{i}.jpg")], pages);
    }
}
