using Raptra.Core;

namespace Raptra.Agent;

/// Keeps watch until what the user waits for has happened. What it sees with, and whom it tells, comes from outside, so that
/// it can be tried without a screen, a battery or a model. Everything runs on one thread.
public sealed class Watchman(Vigils all, Watchman.Eyes eyes)
{
    public sealed record Eyes
    {
        public required Func<int?> Battery { get; init; }
        /// The newest files in Downloads: the name, when it changed, and whether it is still being written.
        public required Func<List<(string Name, DateTime At, bool Unfinished)>> Loads { get; init; }
        public required Func<string, string?> Running { get; init; }
        /// Pictures of what is to be looked at. Null: not possible right now, and `why` for the user.
        public required Func<Vigil, System.Threading.Tasks.Task<(List<byte[]>? Pictures, string? Why)>> Look { get; init; }
        /// To the model. The answer comes back through `Saw`.
        public required Func<Vigil, List<byte[]>, bool> Ask { get; init; }
        /// It is over. `happened`: as the user wished, so what was to follow follows.
        public required Action<Vigil, string, bool> Over { get; init; }
        public required Action Changed { get; init; }
    }

    sealed class State { public DateTime Next; public byte[]? Was; public DateTime Asked; public bool Out; public int Gone, Wrong; public bool Sure; }
    readonly Dictionary<string, State> _states = [];
    DateTime _second;
    /// The model is slow, or the brain went away with the question.
    static readonly TimeSpan Answer = TimeSpan.FromSeconds(90);
    /// After as many looks that failed one after the other nobody keeps watch any more, and the user has to know.
    const int Tries = 6;

    public void Tick(DateTime now)
    {
        if (all.All.Count == 0 || now - _second < TimeSpan.FromSeconds(1) && now >= _second) return;
        _second = now;
        foreach (var v in all.All.ToList())
        {
            var s = Of(v);
            if (now >= v.Until) { End(v, $"I kept watch until now, and it has not happened: {v.What}", false); continue; }
            if (s.Out) { if (now - s.Asked > Answer) { s.Out = false; Failed(v, s, "The model did not answer", now); } continue; }
            if (now < s.Next) continue;
            switch (v.Kind)
            {
                case "battery": Battery(v, s, now); break;
                case "download": Loads(v, s, now); break;
                case "closes": Closes(v, s, now); break;
                default: _ = LookAsync(v, s, now); break;
            }
        }
    }
    State Of(Vigil v) => _states.TryGetValue(v.Id, out var s) ? s : _states[v.Id] = new() { Next = DateTime.MinValue };

    void Battery(Vigil v, State s, DateTime now)
    {
        s.Next = now.AddSeconds(20);
        if (eyes.Battery() is not { } n) return;
        See(v, $"{n} percent", now);
        if (v.Up ? n >= v.Level : n <= v.Level) End(v, n >= 100 ? "The battery is full" : $"The battery is at {n} percent", true);
    }

    void Loads(Vigil v, State s, DateTime now)
    {
        s.Next = now.AddSeconds(4);
        var files = eyes.Loads();
        var open = files.Count(f => f.Unfinished);
        if (open > 0) { s.Gone = 0; See(v, open == 1 ? "still loading" : $"{open} files still loading", now); return; }
        // A browser renames the file at the end: between the two there is neither.
        if (++s.Gone < 2) return;
        var done = files.Where(f => !f.Unfinished && f.At >= v.Since.AddMinutes(-1)).OrderByDescending(f => f.At).Select(f => f.Name).FirstOrDefault();
        End(v, done is null ? "The download has ended, but there is no new file. It may have been cancelled" : $"The download is finished: {done}", done is not null);
    }

    void Closes(Vigil v, State s, DateTime now)
    {
        s.Next = now.AddSeconds(3);
        if (eyes.Running(v.App) is not null) { s.Gone = 0; return; }
        if (++s.Gone >= 2) End(v, $"{v.App} has closed", true);
    }

    async System.Threading.Tasks.Task LookAsync(Vigil v, State s, DateTime now)
    {
        (s.Out, s.Asked) = (true, now);
        s.Next = now + Vigils.Pause(now - v.Since);
        var (pictures, why) = await eyes.Look(v);
        if (!all.All.Contains(v)) return;
        if (pictures is null) { s.Out = false; if (why is not null) See(v, why, now); return; }
        // The very same screen has the very same answer. Only a yes that has to be sure is asked for twice.
        var sum = System.Security.Cryptography.SHA256.HashData(pictures.SelectMany(p => p).ToArray());
        if (!s.Sure && s.Was is { } was && was.AsSpan().SequenceEqual(sum)) { s.Out = false; return; }
        s.Was = sum;
        v.Looks++;
        if (!eyes.Ask(v, pictures)) { s.Out = false; s.Was = null; }
    }

    /// The model's answer to a look.
    public void Saw(string id, string word, string text, string? error, DateTime now)
    {
        if (all.All.Find(v => v.Id == id) is not { } v || !_states.TryGetValue(id, out var s) || !s.Out) return;
        s.Out = false;
        if (error is not null) { Failed(v, s, error, now); return; }
        s.Wrong = 0;
        switch (word)
        {
            // Something follows on this: one more look, a moment later, before it is done.
            case "yes" when v.Then.Length > 0 && !s.Sure: (s.Sure, s.Next) = (true, now.AddSeconds(3)); See(v, text, now); break;
            case "yes": End(v, text.Length > 0 ? text : v.What, true); break;
            case "never": End(v, text.Length > 0 ? text : $"This will not happen any more: {v.What}", false); break;
            default: s.Sure = false; See(v, text, now); break;
        }
    }

    void Failed(Vigil v, State s, string why, DateTime now)
    {
        s.Was = null; // the same picture has to be asked for again
        s.Next = now.AddSeconds(Math.Min(300, 20 * Math.Pow(2, s.Wrong)));
        if (++s.Wrong >= Tries) End(v, $"I cannot keep watch any longer. {why}", false);
    }
    void See(Vigil v, string text, DateTime now)
    {
        var news = v.Seen != text;
        (v.Seen, v.At) = (text, now);
        if (news) eyes.Changed();
    }
    void End(Vigil v, string text, bool happened)
    {
        _states.Remove(v.Id);
        all.Remove(v.Id);
        eyes.Over(v, text, happened);
        eyes.Changed();
    }
    /// The user does not want it any more.
    public bool Forget(string id) { _states.Remove(id); if (!all.Remove(id)) return false; eyes.Changed(); return true; }
}
