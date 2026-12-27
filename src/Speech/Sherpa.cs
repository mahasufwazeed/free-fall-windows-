// Two small models that hear English on this PC, run by sherpa-onnx (Apache 2.0): one waits for "Hey Freefall", the
// other writes down whole sentences. They lie in the folder "hear" next to this program. Without that folder, or on a PC
// that cannot run them, everything is left to the recogniser of Windows, as before.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class Sherpa
{
    const string Dll = "sherpa-onnx-c-api.dll";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string path, IntPtr zero, uint flags);
    [DllImport(Dll, EntryPoint = "SherpaOnnxCreateKeywordSpotter", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr NewSpotter(IntPtr conf);
    [DllImport(Dll, EntryPoint = "SherpaOnnxCreateKeywordStreamWithKeywords", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr NewStream(IntPtr spotter, byte[] words);
    [DllImport(Dll, EntryPoint = "SherpaOnnxOnlineStreamAcceptWaveform", CallingConvention = CallingConvention.Cdecl)] public static extern void Feed(IntPtr stream, int rate, float[] x, int n);
    [DllImport(Dll, EntryPoint = "SherpaOnnxIsKeywordStreamReady", CallingConvention = CallingConvention.Cdecl)] public static extern int Ready(IntPtr spotter, IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDecodeKeywordStream", CallingConvention = CallingConvention.Cdecl)] public static extern void Decode(IntPtr spotter, IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxGetKeywordResultAsJson", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr Found(IntPtr spotter, IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxFreeKeywordResultJson", CallingConvention = CallingConvention.Cdecl)] public static extern void FreeFound(IntPtr json);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDestroyOnlineStream", CallingConvention = CallingConvention.Cdecl)] public static extern void EndStream(IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxCreateOfflineRecognizer", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr NewWriter(IntPtr conf);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDestroyOfflineRecognizer", CallingConvention = CallingConvention.Cdecl)] public static extern void EndWriter(IntPtr writer);
    [DllImport(Dll, EntryPoint = "SherpaOnnxCreateOfflineStream", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr NewSentence(IntPtr writer);
    [DllImport(Dll, EntryPoint = "SherpaOnnxAcceptWaveformOffline", CallingConvention = CallingConvention.Cdecl)] public static extern void FeedSentence(IntPtr stream, int rate, float[] x, int n);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDecodeOfflineStream", CallingConvention = CallingConvention.Cdecl)] public static extern void DecodeSentence(IntPtr writer, IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxGetOfflineStreamResult", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr Written(IntPtr stream);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDestroyOfflineRecognizerResult", CallingConvention = CallingConvention.Cdecl)] public static extern void FreeWritten(IntPtr result);
    [DllImport(Dll, EntryPoint = "SherpaOnnxDestroyOfflineStream", CallingConvention = CallingConvention.Cdecl)] public static extern void EndSentence(IntPtr stream);

    static readonly string Home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hear");
    static readonly object Gate = new object();
    static bool tried, there;
    /// The library is loaded once, by its full path: Windows has an onnxruntime.dll of its own, of another version.
    public static bool There
    {
        get
        {
            lock (Gate)
            {
                if (tried) return there;
                tried = true;
                // The library ends the whole program when a file is missing, so it is not asked to look.
                var all = new[] { "onnxruntime.dll", Dll, "name-encoder.onnx", "name-decoder.onnx", "name-joiner.onnx", "name-tokens.txt", "name-words.txt", "sentence.onnx", "sentence-tokens.txt" };
                if (!Environment.Is64BitProcess || all.Any(f => !File.Exists(Path.Combine(Home, f)))) return false;
                // Files by their bare names: a user's folder may be written in Tamil, and the library opens some of them the old way.
                Directory.SetCurrentDirectory(Home);
                return there = LoadLibraryExW(Path.Combine(Home, "onnxruntime.dll"), IntPtr.Zero, 8) != IntPtr.Zero && LoadLibraryExW(Path.Combine(Home, Dll), IntPtr.Zero, 8) != IntPtr.Zero;
            }
        }
    }
    public static string Words { get { return File.ReadAllText(Path.Combine(Home, "name-words.txt"), Encoding.UTF8).Replace("\r", "").Trim(); } }

    /// The settings of the library as it lays them out in memory (version 2.0.4), everything else zero.
    public static IntPtr Conf(int size, params object[] fields)
    {
        var p = Marshal.AllocHGlobal(size);
        for (var i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
        for (var i = 0; i < fields.Length; i += 2)
        {
            var at = (int)fields[i];
            var v = fields[i + 1];
            if (v is string) { var b = Encoding.UTF8.GetBytes((string)v + "\0"); var s = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, s, b.Length); Marshal.WriteIntPtr(p, at, s); }
            else if (v is float) Marshal.Copy(BitConverter.GetBytes((float)v), 0, IntPtr.Add(p, at), 4);
            else Marshal.WriteInt32(p, at, (int)v);
        }
        return p;
    }
    public static string Utf8(IntPtr p)
    {
        if (p == IntPtr.Zero) return "";
        var n = 0;
        while (Marshal.ReadByte(p, n) != 0) n++;
        var b = new byte[n];
        Marshal.Copy(p, b, 0, n);
        return Encoding.UTF8.GetString(b);
    }
}

/// From the 24 kHz of the microphone to the 16 kHz of the models: two samples out of three, without what lies above 8 kHz.
sealed class Down
{
    const int Taps = 48;
    static readonly float[][] Way = { Filter(0), Filter(0.5) };
    readonly float[] _last = new float[Taps];
    int _phase;
    static float[] Filter(double shift)
    {
        var h = new double[Taps];
        for (var i = 0; i < Taps; i++) { var t = i - (Taps / 2 - 1) - shift; const double cut = 0.62; h[i] = (t == 0 ? cut : Math.Sin(Math.PI * cut * t) / (Math.PI * t)) * (0.54 + 0.46 * Math.Cos(2 * Math.PI * t / Taps)); }
        var sum = h.Sum();
        return h.Select(v => (float)(v / sum)).ToArray();
    }
    /// The next piece of a stream. Half a millisecond late.
    public float[] Next(byte[] pcm)
    {
        var n = pcm.Length / 2;
        var x = new float[Taps + n];
        _last.CopyTo(x, 0);
        for (var i = 0; i < n; i++) x[Taps + i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
        var o = new List<float>(n * 2 / 3 + 2);
        // In halves of a sample: 0, 1.5, 3 ...
        for (; _phase / 2 < n; _phase += 3)
        {
            var h = Way[_phase % 2];
            var at = _phase / 2 + 1;
            var v = 0f;
            for (var k = 0; k < Taps; k++) v += x[at + k] * h[k];
            o.Add(v);
        }
        _phase -= n * 2;
        Array.Copy(x, n, _last, 0, Taps);
        return o.ToArray();
    }
    public static float[] All(byte[] pcm) { return new Down().Next(pcm); }
}

/// Waits for "Hey Freefall". Two ears take turns: the model lets go of what it has heard every 1.6 seconds of silence,
/// and a name that begins just then is lost to one of them (one in six, measured), but not to the other.
sealed class Caller
{
    const int Rate = 16000, PerSecond = 48000;
    static IntPtr spotter;
    static byte[] words;
    static readonly object Gate = new object();
    /// Loads the model, once. False: this PC cannot, and the recogniser of Windows listens alone.
    public static bool Load()
    {
        lock (Gate)
        {
            if (spotter != IntPtr.Zero) return true;
            if (!Sherpa.There) return false;
            var all = Sherpa.Words + "\n";
            spotter = Sherpa.NewSpotter(Sherpa.Conf(192, 0, 16000, 4, 80, 8, "name-encoder.onnx", 16, "name-decoder.onnx", 24, "name-joiner.onnx", 56, "name-tokens.txt", 64, 1, 72, "cpu", 152, 12, 156, 1, 160, 2f, 164, 0.15f,
                176, all, 184, Encoding.UTF8.GetByteCount(all)));
            words = Encoding.UTF8.GetBytes(all + "\0");
            return spotter != IntPtr.Zero;
        }
    }

    /// One listening of the model, and how much of the sound it was given.
    sealed class Listening
    {
        readonly IntPtr _s = Sherpa.NewStream(spotter, words);
        readonly Down _down = new Down();
        long _fed;
        public Listening(byte[] first) { Feed(first); }
        public void Feed(byte[] pcm) { if (pcm.Length == 0) return; var x = _down.Next(pcm); _fed += x.Length; Sherpa.Feed(_s, Rate, x, x.Length); }
        public void End() { Sherpa.EndStream(_s); }
        /// How long ago the name was over, when it was heard just now, else null.
        public double? Hears()
        {
            double? late = null;
            while (late == null && Sherpa.Ready(spotter, _s) != 0)
            {
                Sherpa.Decode(spotter, _s);
                var j = Sherpa.Found(spotter, _s);
                var found = Sherpa.Utf8(j);
                Sherpa.FreeFound(j);
                if (!Name.IsMatch(found)) continue;
                double last;
                if (!double.TryParse(Times.Match(found).Groups[1].Value.Split(',').Last(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out last)) last = 0;
                // It counts from where it last let go, which is a multiple of 1.6 s ago.
                var since = (_fed / (double)Rate - last) % 1.6;
                late = since > 0.2 && since < 1 ? since - 0.1 : 0.36;
            }
            return late;
        }
    }

    readonly List<byte[]> _before = new List<byte[]>();
    long _kept;
    Listening _first, _second;
    long _age, _silent = long.MaxValue / 2;
    static readonly Regex Times = new Regex("\"timestamps\": ?\\[([^\\]]*)\\]"), Name = new Regex("\"keyword\": ?\"([^\"]+)\"");

    byte[] Back(double seconds) { var n = (int)(seconds * PerSecond) / 2 * 2; var all = _before.SelectMany(b => b).ToArray(); return all.Length <= n ? all : all.Skip(all.Length - n).ToArray(); }
    static void End(ref Listening s) { if (s != null) s.End(); s = null; }

    /// How many seconds ago the name was over, when it was heard just now, else null. `loud`: something can be heard at all.
    public double? Add(byte[] pcm, bool loud)
    {
        _silent = loud ? 0 : _silent + pcm.Length;
        // Nothing to hear for a while: nothing to do either. A quiet room costs next to nothing.
        if (_silent > PerSecond * 3 / 2) { End(ref _first); End(ref _second); Keep(pcm); return null; }
        if (_first == null) { _first = new Listening(Back(0.4)); _age = 0; }
        _first.Feed(pcm);
        // The second one begins anew all the time, with a little of what came before.
        _age += pcm.Length;
        if (_age >= PerSecond * 8 / 5) { End(ref _second); _second = new Listening(Back(1.3)); _age = 0; }
        if (_second != null) _second.Feed(pcm);
        Keep(pcm);
        var late = _first.Hears() ?? (_second == null ? null : _second.Hears());
        if (late != null) Clear();
        return late;
    }
    public void Clear() { End(ref _first); End(ref _second); _before.Clear(); _kept = _age = 0; _silent = long.MaxValue / 2; }
    void Keep(byte[] pcm) { _before.Add(pcm); _kept += pcm.Length; while (_before.Count > 1 && _kept - _before[0].Length > PerSecond * 14 / 10) { _kept -= _before[0].Length; _before.RemoveAt(0); } }
}

/// Writes down a sentence in English. A tenth of a second for a few seconds of talk, so it can also write along.
static class Writer
{
    static IntPtr writer;
    static bool tried;
    static readonly object Gate = new object();
    public static bool Load()
    {
        lock (Gate)
        {
            if (tried) return writer != IntPtr.Zero;
            tried = true;
            if (Sherpa.There) writer = Sherpa.NewWriter(Sherpa.Conf(640, 0, 16000, 4, 80, 40, "sentence.onnx", 104, "sentence-tokens.txt", 112, 2, 120, "cpu", 544, "greedy_search"));
            return writer != IntPtr.Zero;
        }
    }
    public static bool Loaded { get { return writer != IntPtr.Zero; } }

    public static string Write(byte[] pcm)
    {
        if (!Load() || pcm.Length < 4800) return "";
        lock (Gate)
        {
            // A little silence on both sides: words at the very edge are lost otherwise.
            var said = Down.All(pcm);
            var x = new float[1600 + said.Length + 4800];
            said.CopyTo(x, 1600);
            var s = Sherpa.NewSentence(writer);
            try
            {
                Sherpa.FeedSentence(s, 16000, x, x.Length);
                Sherpa.DecodeSentence(writer, s);
                var r = Sherpa.Written(s);
                var t = r == IntPtr.Zero ? "" : Sherpa.Utf8(Marshal.ReadIntPtr(r));
                if (r != IntPtr.Zero) Sherpa.FreeWritten(r);
                return Clean(t);
            }
            finally { Sherpa.EndSentence(s); }
        }
    }
    /// Without marks for what it did not know, doubled spaces, and a comma in front that belonged to the name.
    static string Clean(string t)
    {
        t = Regex.Replace(t.Replace("<unk>", "").Trim(), @"\s+", " ").TrimStart(',', '.', '?', '!', ' ');
        return t.Length == 0 || t.All(c => !char.IsLetterOrDigit(c)) ? "" : char.ToUpperInvariant(t[0]) + t.Substring(1);
    }
}

/// Which words of a text are English, by the spelling checker of Windows. The sentence model writes English whatever it
/// hears: Tamil becomes "Hurom Thereande Jimil Cartel", and that must not be taken for a request.
static class Spelling
{
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory { void Languages(out IntPtr all); int Supports([MarshalAs(UnmanagedType.LPWStr)] string tag); IChecker Create([MarshalAs(UnmanagedType.LPWStr)] string tag); }
    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChecker { void Tag(out IntPtr tag); IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text); }
    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IErrors { [PreserveSig] int Next(out IError e); }
    [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IError { uint Start(); uint Length(); }

    static IChecker checker;
    static bool tried;
    static readonly object Gate = new object();
    /// How much of the text is no English word, 0 to 1. Without a checker 0: then nothing is known against it.
    public static double Strange(string text)
    {
        var words = Regex.Matches(text, "[A-Za-z']+").Count;
        if (words == 0) return 0;
        lock (Gate)
        {
            try
            {
                if (!tried)
                {
                    tried = true;
                    var f = (IFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
                    foreach (var tag in new[] { "en-US", "en-GB" }) if (checker == null && f.Supports(tag) != 0) checker = f.Create(tag);
                }
                if (checker == null) return 0;
                var wrong = 0;
                IError e;
                var all = checker.Check(text);
                while (all.Next(out e) == 0 && e != null) { if (e.Length() > 2) wrong++; }
                return Math.Min(1, wrong / (double)words);
            }
            catch (Exception x) { if (!(x is COMException || x is InvalidCastException || x is TypeLoadException)) throw; return 0; }
        }
    }
}
