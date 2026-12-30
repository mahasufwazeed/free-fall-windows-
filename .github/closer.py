# Only for one look on GitHub's machine: what does each ear hear, and when is an answer listened for?
import re
def ed(p, *rs):
    s = open(p, encoding='utf-8', newline='').read()
    for a, b in rs:
        assert s.count(a) == 1, (p, s.count(a), a[:80]); s = s.replace(a, b)
    open(p, 'w', encoding='utf-8', newline='').write(s)
T = lambda x: 'Say("{\\"kind\\":\\"trace\\",\\"error\\":" + Q("TRACE " + ' + x + ') + "}");'
ed('src/Speech/RaptraSpeech.cs',
   ('            Calls.Add(h);', '            Calls.Add(h); ' + T('"caught " + h.Text + " " + h.Sure.ToString("0.00", CultureInfo.InvariantCulture) + " weakest " + h.Weakest.ToString("0.00", CultureInfo.InvariantCulture)')),
   ('foreach (var e in answers) { e.Caught += Caught; e.Open(); e.Start(null); }', 'foreach (var e in answers) { e.Caught += Caught; e.Open(); e.Start(null); } ' + T('"answers on, ears " + answers.Count')),
   ('        var best = Decide(all.Select(e => e.Wait(1500, span)).ToList());', '        var each = all.Select(e => e.Wait(1500, span)).ToList(); foreach (var h in each) ' + T('"ear: " + h.Text + " " + h.Sure.ToString("0.00", CultureInfo.InvariantCulture) + " weakest " + h.Weakest.ToString("0.00", CultureInfo.InvariantCulture) + " talk " + h.Talk + " span " + span.ToString("0.00", CultureInfo.InvariantCulture)') + '\n        var best = Decide(each);'))
ed('src/Raptra/Agent/Direct.cs',
   ('        if (mine == _talkNumber) Speech.OnScreen(names);', '        Log.Write($"TRACE names {names.Count} ({(mine == _talkNumber ? "used" : "too late")}): {string.Join(", ", names.Take(30))}"); if (mine == _talkNumber) Speech.OnScreen(names);'),
   ('        _answering = on;', '        _answering = on; Log.Write($"TRACE answering {on}");'))
ed('src/Raptra/Agent/AppState.cs',
   ('        On(() => Level = level);\n'.replace('\n', '\r\n') if '\r\n' in open('src/Raptra/Agent/AppState.cs', encoding='utf-8', newline='').read() else '        On(() => Level = level);\n',
    '        if (level > 0.02 && _answering) Log.Write($"TRACE sound while answering: along {_along}, live {LiveOn}, tones {_tones.Speaking}, own voice {Speech.Speaking}, assist {_assist}, player {_player.Speaking}"); On(() => Level = level);\n'))
