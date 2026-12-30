using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// Numbers on everything that can be pressed. They stay until they are sent away, and follow what happens on the screen.
public sealed partial class AppState
{
    public bool NumbersOn { get; private set; }
    /// What the numbers on the screen stand for. Empty for a moment while the screen moves.
    public IReadOnlyList<Numbered.Tag> Numbers { get; private set; } = [];
    bool _numbering;
    long _numbersInput, _numbersMoved, _numbersRead, _numbersUsed;
    (nint, RectD, string) _numbersOver;
    /// Nobody asked for one in this time: they were forgotten.
    const long NumbersStay = 180_000;

    async System.Threading.Tasks.Task<string> Numbering(bool on)
    {
        if (!on) { var was = NumbersOn; HideNumbers(); return was ? "The numbers are gone" : "There are no numbers to hide"; }
        if (_session is not { Open: true } || S.PrivateMode) throw new LineException("open_failed: " + (S.PrivateMode ? "numbers are not shown in Private mode" : "the brain is not connected"));
        if (_locks.Display) throw new LineException("open_failed: the display is locked");
        NumbersOn = true;
        (_numbersUsed, _numbersInput, _numbersMoved, _numbersOver) = (Environment.TickCount64, Hooks.UserInput, 0, Over());
        await ReadNumbers();
        if (Numbers.Count > 0) return $"{Numbers.Count} numbers. Say or type one, such as “{Math.Min(12, Numbers.Count)}”";
        HideNumbers();
        throw new LineException("open_failed: this window does not say what can be pressed in it");
    }

    public void HideNumbers()
    {
        if (!NumbersOn) return;
        (NumbersOn, Numbers) = (false, []);
        Changed(nameof(Numbers));
    }

    /// The window in front, where it is, and what it is called: another page has another name.
    (nint, RectD, string) Over()
    {
        var h = _session?.Worked() ?? 0;
        return h != 0 && Win32.GetWindowRect(h, out var r) ? (h, r.ToRectD(), WindowList.All().FirstOrDefault(w => w.Hwnd == h)?.Title ?? "") : default;
    }

    async System.Threading.Tasks.Task ReadNumbers()
    {
        if (_numbering || _session is not { Open: true } s) return;
        _numbering = true;
        try
        {
            var tags = await s.Tags().WaitAsync(TimeSpan.FromSeconds(6));
            _numbersRead = Environment.TickCount64;
            if (!NumbersOn || Numbers.SequenceEqual(tags)) return;
            Numbers = tags;
            Changed(nameof(Numbers));
        }
        catch (TimeoutException) { _numbersRead = Environment.TickCount64; }
        finally { _numbering = false; }
    }

    void LookAtNumbers()
    {
        if (!NumbersOn) return;
        var now = Environment.TickCount64;
        if (S.PrivateMode || _locks.Display || _locked || _session is not { Open: true } || now - _numbersUsed > NumbersStay) { HideNumbers(); return; }
        if (Task is { Ended: null }) _numbersUsed = now;
        var over = Over();
        var input = Hooks.UserInput;
        if (over != _numbersOver)
        {
            // They would stand on something else.
            if (Numbers.Count > 0) { Numbers = []; Changed(nameof(Numbers)); }
            (_numbersOver, _numbersMoved) = (over, now);
        }
        else if (input != _numbersInput) _numbersMoved = now;
        _numbersInput = input;
        if (_numbersMoved > 0 ? now - _numbersMoved > 350 : now - _numbersRead > 1500) { _numbersMoved = 0; _ = ReadNumbers(); }
    }
}
