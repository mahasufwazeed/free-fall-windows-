p = 'src/Speech/RaptraSpeech.cs'; s = open(p, encoding='utf-8', newline='').read(); nl = '\r\n' if '\r\n' in s else '\n'; s = s.replace('\r\n', '\n')
def r(a, b):
    global s
    assert s.count(a) == 1, (s.count(a), a); s = s.replace(a, b)
r('    static RecognizerInfo Pick(string culture)\n', '''    static readonly HashSet<string> Steadied = new HashSet<string>();
    /// It must hear tomorrow what it hears today. Windows learns from what it hears, and what it is told about that counts only
    /// from the next start on: on a fresh PC the first session still learned, and "click save" went from 99% to 77%.
    internal static void Steady(RecognizerInfo info)
    {
        lock (Steadied)
        {
            if (!Steadied.Add(info.Id)) return;
            using (var e = new SpeechRecognitionEngine(info))
                foreach (var learns in new[] { "AdaptationOn", "PersistedBackgroundAdaptation" })
                    try { if (Convert.ToInt32(e.QueryRecognizerSetting(learns)) != 0) e.UpdateRecognizerSetting(learns, 0); }
                    catch (Exception x) { if (!(x is KeyNotFoundException || x is ArgumentException || x is InvalidOperationException)) throw; }
        }
    }

    static RecognizerInfo Pick(string culture)
''')
r('        using (var e = new SpeechRecognitionEngine(info))\n        {\n            e.LoadGrammar(new DictationGrammar', '        Steady(info);\n        using (var e = new SpeechRecognitionEngine(info))\n        {\n            e.LoadGrammar(new DictationGrammar')
r('        _e = new SpeechRecognitionEngine(info);\n', '        RaptraSpeech.Steady(info);\n        _e = new SpeechRecognitionEngine(info);\n')
open(p, 'w', encoding='utf-8', newline='').write(s.replace('\n', nl))
