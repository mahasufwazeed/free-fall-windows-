using System.Text.Json.Serialization;

namespace Raptra.Core;

/// One turn of a Live conversation: what the user said, what came back, and what was done in between.
public sealed class Turn
{
    public string You { get; set; } = "";
    public string It { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// The steps themselves are kept with the conversation. Here they only say what came of this turn.
    [JsonIgnore] public List<StepRecord> Steps { get; } = [];
    [JsonIgnore] public bool Worked => Steps.Count == 0 || Steps[^1].Status == "done";
}

/// Puts the pieces of a Live conversation together. The words come letter by letter, some models repeat them from the
/// beginning, others correct them at the end, and what the user says may arrive after the model has begun to act on it.
public sealed class TalkBook
{
    public const int MaxTurns = 300, MaxYou = 600, MaxIt = 900;
    readonly List<Turn> _turns = [];
    /// Everything said before the piece that is arriving now, and that piece.
    string _before = "", _piece = "", _said = "", _saying = "";
    bool _open;

    public IReadOnlyList<Turn> Turns => _turns;
    /// A turn is complete: something new was said, or the conversation is over.
    public Action<Turn>? Over;

    public void User(string text, bool final = false)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var goesOn = _open && Grown(_piece, text) is not null;
        if (_turns.Count == 0 || (!goesOn && !(_open && final) && (_said.Length + _saying.Length > 0 || _turns[^1].Steps.Count > 0))) Begin();
        if (_open && final) _piece = text;
        else if (_open && Grown(_piece, text) is { } more) _piece = more;
        else (_before, _piece) = (Join(_before, _piece), text);
        _open = !final;
        _turns[^1].You = Cut(Join(_before, _piece), MaxYou);
    }

    /// `text` is all of this answer so far.
    public void Agent(string text, bool final)
    {
        text = text.Trim();
        if (_turns.Count == 0) Begin();
        if (text.Length > 0) _saying = Grown(_saying, text) ?? text;
        if (final) (_said, _saying) = (Join(_said, _saying), "");
        _turns[^1].It = Cut(Join(_said, _saying), MaxIt);
    }

    public void Step(StepRecord s) { if (_turns.Count == 0) Begin(); _turns[^1].Steps.Add(s); }
    public void End() { if (_turns.Count > 0) Over?.Invoke(_turns[^1]); Over = null; }

    void Begin()
    {
        if (_turns.Count > 0) Over?.Invoke(_turns[^1]);
        if (_turns.Count >= MaxTurns) _turns.RemoveAt(0);
        _turns.Add(new());
        (_before, _piece, _said, _saying, _open) = ("", "", "", "", false);
    }

    /// The same words with more at the end, also when the beginning fell away. Null: these are other words.
    static string? Grown(string was, string now)
    {
        if (was.Length == 0) return null;
        if (now.StartsWith(was, StringComparison.OrdinalIgnoreCase)) return now;
        if (was.StartsWith(now, StringComparison.OrdinalIgnoreCase)) return was;
        for (var n = Math.Min(was.Length, now.Length); n >= 20; n--)
            if (was.AsSpan(was.Length - n).SequenceEqual(now.AsSpan(0, n))) return was + now[n..];
        return null;
    }
    static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : $"{a} {b}";
    static string Cut(string s, int most) => s.Length <= most ? s : s[..(most - 1)] + "…";

    /// What the conversation is called in the history: the first thing that was asked for.
    public string? Title(int most = 60)
    {
        var t = _turns.FirstOrDefault(t => t.Steps.Count > 0 && t.You.Length > 0) ?? _turns.FirstOrDefault(t => Memory.Words(t.You).Skip(1).Any());
        return t is null ? null : Cut(t.You, most);
    }
}
