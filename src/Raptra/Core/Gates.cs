namespace Raptra.Core;

/// What the system keeps closed until the user opens it, asked for one after the other at the first start. Only the system
/// can ask and only the user can answer: this keeps the order, and goes on by itself as soon as there is an answer.
public sealed class Gates(IReadOnlyList<Gates.Gate> all)
{
    /// `State`: 1 allowed, 0 not, -1 not asked yet. `Dialog`: the system asks with a button "Allow". Otherwise the user has to
    /// switch it on in the system's settings, and until then the state is 0.
    public sealed record Gate(string Name, bool Dialog, Func<int> State, Action Ask);

    readonly HashSet<int> _asked = [], _left = [];
    /// The one the user is asked for now, or -1: there is nothing more to ask.
    public int At { get; private set; } = -1;
    public bool Allowed(int i) => all[i].State() == 1;
    public bool Open => Enumerable.Range(0, all.Count).All(Allowed);
    /// Asked, and the answer was no or "later".
    public bool Left(int i) => _left.Contains(i) && !Allowed(i);

    /// Once a second, and after every click. True when what the page shows is not right any more.
    public bool Step()
    {
        var was = (At, _count);
        for (var i = 0; ; i++)
        {
            if (i == all.Count) { At = -1; break; }
            var now = all[i].State();
            if (now == 1 || _left.Contains(i)) continue;
            // The system asks this question once only. Whoever said no is not asked again and again.
            if (all[i].Dialog && now == 0) { _left.Add(i); continue; }
            At = i;
            if (_asked.Add(i)) all[i].Ask();
            break;
        }
        _count = Enumerable.Range(0, all.Count).Count(Allowed) * 100 + _left.Count;
        return was != (At, _count);
    }
    int _count = -1;

    /// "Later": this one stays closed, the next one is asked for.
    public void Later() { if (At >= 0) _left.Add(At); Step(); }
}
