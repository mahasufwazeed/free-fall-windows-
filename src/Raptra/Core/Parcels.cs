using System.Buffers.Binary;
using System.Collections;
using System.IO;
using System.Text;

namespace Raptra.Core;

// Files between the PC and a phone. The same rules as in Parcel.kt on Android and parcel.js on the page:
//
//   {"t":"file","f":16 hex digits,"name","size","type"}   the one that has it offers it, again after every break
//   [4][f, 8 bytes][number, 4 bytes][up to 128 KB]        its pieces, over one relay, sealed like everything else
//   {"t":"filegot","f","to":n,"more":[...],"done"}        the other one has all pieces before n, and these beyond it
//   {"t":"fileno","f","why"}, {"t":"filestop","f"}        it is not wanted; it is not sent any more
//
// Nothing is acknowledged by a relay, so what is missing is sent again. How much is on the way at once follows the delay:
// a relay is shared with others, and an order must not wait behind a video.

public static class FilePiece
{
    public const byte Mark = 4;
    /// Measured on 2026-12-29: pieces of 32 KB travel at 100 to 160 KB a second, of 128 KB at 260 to 470, and none got lost.
    public const int Size = 128 * 1024, Head = 13;

    public static byte[] Pack(string f, int n, ReadOnlySpan<byte> data)
    {
        var b = new byte[Head + data.Length];
        b[0] = Mark;
        Convert.FromHexString(f).CopyTo(b, 1);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(9), n);
        data.CopyTo(b.AsSpan(Head));
        return b;
    }
    public static (string File, int N)? Read(byte[] b) => b.Length > Head && b[0] == Mark ? (Convert.ToHexStringLower(b, 1, 8), BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(9))) : null;
    public static bool Named(string f) => f.Length == 16 && f.All(char.IsAsciiHexDigitLower);
    public static int Count(long size) => (int)Math.Max(1, (size + Size - 1) / Size);
    public static int Length(long size, int n) => (int)Math.Min(Size, size - (long)n * Size);
}

/// What goes out: which piece next, and when one has to go again. Knows no network and no clock.
public sealed class Sending(long size)
{
    public const int Most = 24;
    const int Least = 2;
    readonly Dictionary<int, (long At, bool Again, int Behind)> _away = [];
    readonly SortedSet<int> _again = [];
    readonly BitArray _there = new(FilePiece.Count(size));
    int _next, _have;
    double _window = 2, _rtt, _quick = double.MaxValue;
    int _patience;
    bool _calm;
    long _calmed;

    public int Count { get; } = FilePiece.Count(size);
    public bool Done { get; private set; }
    public double Part => Done ? 1 : (double)_have / Count;
    /// Every piece is there, and only the word that it is whole is missing.
    public bool All => !Done && _have == Count;
    public int Window => (int)_window;
    public int Lost { get; private set; }
    /// Several in a row did not arrive: another relay may be better.
    public int Silent { get; private set; }

    /// The number of a piece that may go now, or null. Ask until there is none.
    public int? Next(long now)
    {
        if (Done) return null;
        // Nothing heard for long: the line is slow, or they are gone.
        var patience = (_rtt == 0 ? 20_000 : Math.Max(5000, _rtt * 4)) * (1 << _patience);
        if (_away.Count > 0 && now - _away.Values.Max(a => a.At) > patience)
        {
            foreach (var n in _away.Keys) _again.Add(n);
            Lost += _away.Count;
            _away.Clear();
            (_window, _calm) = (Least, true);
            Silent++;
            // On a slow line they are only late. Without more patience the same pieces would fill it again and again.
            _patience = Math.Min(_rtt == 0 ? 3 : 1, _patience + 1);
        }
        if (_away.Count >= (int)_window) return null;
        int go;
        var again = _again.Count > 0;
        if (again) { go = _again.Min; _again.Remove(go); }
        else { while (_next < Count && _there[_next]) _next++; if (_next >= Count) return null; go = _next++; }
        _away[go] = (now, again, 0);
        return go;
    }

    /// The other side has all before `to`, and these beyond it.
    public void Got(int to, IReadOnlyCollection<int> more, bool done, long now)
    {
        if (done) { Done = true; return; }
        to = Math.Clamp(to, 0, Count);
        var news = 0;
        void Has(int n)
        {
            if (n < 0 || n >= Count || _there[n]) return;
            _there[n] = true;
            _have++;
            _again.Remove(n);
            if (!_away.Remove(n, out var a)) return;
            news++;
            if (a.Again) return; // of which of the two is this the answer?
            var took = now - a.At;
            _patience = 0;
            _rtt = _rtt == 0 ? took : _rtt * 0.8 + took * 0.2;
            _quick = Math.Min(_quick, took);
        }
        for (var n = 0; n < to; n++) if (!_there[n]) Has(n);
        foreach (var n in more) Has(n);
        if (news == 0) return;
        Silent = 0;
        // Those that went earlier and are still missing while later ones are there: lost. They travel one behind the other.
        var last = more.Count > 0 ? more.Max() : to - 1;
        foreach (var n in _away.Keys.Where(n => n < last).ToList())
        {
            var a = _away[n];
            if (a.Behind + news < 3) { _away[n] = a with { Behind = a.Behind + news }; continue; }
            _away.Remove(n);
            _again.Add(n);
            Lost++;
            Slower(now, 0.7);
        }
        if (_rtt > _quick * 2 + 700) Slower(now, 0.8);
        else _window = Math.Min(Most, _window + (_calm ? news / _window : news));
    }
    void Slower(long now, double by)
    {
        _calm = true;
        if (now - _calmed < Math.Max(500, _rtt)) return; // once for what is on the way
        _calmed = now;
        _window = Math.Max(Least, _window * by);
    }

    /// A new line, or the other side began anew: what was on the way is gone.
    public void Anew()
    {
        foreach (var n in _away.Keys) _again.Add(n);
        _away.Clear();
        _window = 2;
        (_rtt, _quick, _calm) = (0, double.MaxValue, false);
    }
    /// The other side knows nothing of it any more.
    public void FromStart() { _there.SetAll(false); _again.Clear(); _away.Clear(); (_next, _have, Done) = (0, 0, false); Anew(); }
}

/// What comes in: a file that fills up, in whatever order its pieces come.
public sealed class Receiving : IDisposable
{
    readonly FileStream _to;
    readonly BitArray _there;
    readonly Lock _gate = new();
    int _first, _have;
    bool _closed;

    public string Path { get; }
    public string Name { get; }
    public string Type { get; }
    public long Size { get; }
    public int Count { get; }
    public long Heard { get; set; }
    public bool Done { get { lock (_gate) return _have == Count; } }
    public double Part { get { lock (_gate) return (double)_have / Count; } }

    public Receiving(string path, string name, string type, long size)
    {
        (Path, Name, Type, Size, Count) = (path, name, type, size, FilePiece.Count(size));
        _there = new(Count);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _to = new(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1);
        if (size == 0) (_have, _first) = (1, 1);
    }

    /// False: it does not fit, or it is there already.
    public bool Put(int n, ReadOnlySpan<byte> data)
    {
        lock (_gate)
        {
            if (_closed || n < 0 || n >= Count || _there[n] || data.Length != FilePiece.Length(Size, n)) return false;
            _to.Position = (long)n * FilePiece.Size;
            _to.Write(data);
            _there[n] = true;
            _have++;
            while (_first < Count && _there[_first]) _first++;
            return true;
        }
    }
    public (int To, List<int> More) Has()
    {
        lock (_gate)
        {
            var more = new List<int>();
            for (int n = _first + 1, seen = _first; n < Count && seen < _have && more.Count < 40; n++) if (_there[n]) { more.Add(n); seen++; }
            return (_first, more);
        }
    }
    /// All there: closes the file, so that it can be moved.
    public void Close() { lock (_gate) { if (_closed) return; _closed = true; _to.Flush(true); _to.Dispose(); } }
    public void Dispose()
    {
        lock (_gate) if (!_closed) { _closed = true; _to.Dispose(); }
        try { File.Delete(Path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// Names from somewhere else, and where files from a phone go.
public static class FileNames
{
    static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. Enumerable.Range(0, 10).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })];
    /// What may run something when it is opened. Windows then warns, as for anything from the internet.
    static readonly HashSet<string> Runs = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "msi", "msix", "appx", "appinstaller", "com", "scr", "pif", "cpl", "dll", "bat", "cmd", "ps1", "psm1", "vbs", "vbe", "js", "jse", "wsf", "wsh", "hta", "msc", "jar", "py", "pyw", "reg", "lnk", "url", "inf",
        "docm", "dotm", "xlsm", "xltm", "xlam", "xll", "pptm", "potm", "ppam", "ppsm", "sldm", "one", "chm", "iso", "img", "vhd", "vhdx", "zip", "rar", "7z", "cab", "tar", "gz", "bz2", "xz", "svg", "htm", "html", "mht", "mhtml", "xhtml",
        "app", "dmg", "pkg", "command", "sh", "workflow", "terminal", "scpt",
    };
    public static bool Dangerous(string name) => Runs.Contains(System.IO.Path.GetExtension(name).TrimStart('.'));

    /// A name Windows and macOS take, without a folder in it and without signs that make “gpj.exe” look like “exe.jpg”.
    public static string Clean(string? name, string otherwise = "file")
    {
        var s = (name ?? "").Normalize(NormalizationForm.FormC);
        s = s[(s.LastIndexOfAny(['/', '\\']) + 1)..];
        var b = new StringBuilder();
        foreach (var c in s)
            b.Append(char.IsControl(c) || c is '\u200E' or '\u200F' or '\u061C' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\uFEFF' ? "" : "<>:\"|?*".Contains(c) ? "_" : c.ToString());
        s = b.ToString().Trim(' ', '.', '\u00A0');
        if (s.Length == 0) s = otherwise;
        var (stem, end) = (System.IO.Path.GetFileNameWithoutExtension(s), System.IO.Path.GetExtension(s));
        if (end.Length > 20) (stem, end) = (s, "");
        if (Reserved.Contains(stem.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase)) stem = "_" + stem;
        if (stem.Length > 120) { stem = stem[..120]; if (char.IsHighSurrogate(stem[^1])) stem = stem[..^1]; }
        return stem.TrimEnd(' ', '.') + end;
    }
    /// The same name again gets a number, as in every browser. Nothing is ever replaced.
    public static string Free(string folder, string name)
    {
        var (stem, end) = (System.IO.Path.GetFileNameWithoutExtension(name), System.IO.Path.GetExtension(name));
        for (var i = 1; ; i++) { var p = System.IO.Path.Combine(folder, i == 1 ? name : $"{stem} ({i}){end}"); if (!File.Exists(p) && !Directory.Exists(p)) return p; }
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    /// Where the user's downloads are, also when they moved that folder to another disk.
    public static string Downloads()
    {
        if (OperatingSystem.IsWindows() && SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var p) == 0)
            try { if (System.Runtime.InteropServices.Marshal.PtrToStringUni(p) is { Length: > 0 } s) return s; } finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); }
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
    /// Files from a phone: a folder of their own in Downloads. A test, or a Raptra with its data elsewhere, never touches the user's.
    public static string FromPhone() => System.IO.Path.Combine(Environment.GetEnvironmentVariable("RAPTRA_DATA") is { Length: > 0 } own ? own : Downloads(), "Raptra");

    public static string Size(long bytes) => bytes < 1000 ? $"{bytes} bytes" : bytes < 1_000_000 ? $"{bytes / 1000.0:0} KB" : bytes < 1_000_000_000 ? $"{bytes / 1e6:0.#} MB" : $"{bytes / 1e9:0.##} GB";
}
