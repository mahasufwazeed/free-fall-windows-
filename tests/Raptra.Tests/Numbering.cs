using Raptra.Core;

namespace Raptra.Tests;

/// Numbers on everything: what is meant, what gets a number, and where the labels go. Without a screen.
static class Numbers
{
    public static void Run(Action<string, bool, object?> check)
    {
        var plain = Around.Nothing;
        var on = Around.Nothing with { Numbers = true };
        Quick? Q(string s, Around? at = null) => Quick.Parse(s, at ?? plain) is [var q] ? q : null;

        foreach (var s in (string[])["show numbers", "Show the numbers", "show me numbers", "numbers", "number everything", "put numbers on everything", "display numbers on the screen", "எண்களைக் காட்டு", "நம்பர் காட்டு"])
            check($"numbers appear: “{s}”", Q(s) is { What: Do.Numbers }, Q(s)?.What);
        foreach (var s in (string[])["hide numbers", "Hide the numbers", "no numbers", "numbers off", "take away the numbers", "எண்களை மறை"])
            check($"numbers go: “{s}”", Q(s) is { What: Do.NoNumbers }, Q(s)?.What);
        foreach (var s in (string[])["show me the numbers from the last quarter", "number of files in Downloads", "phone numbers", "add up the numbers in this table"])
            check($"about something else: “{s}”", Q(s, on) is not { What: Do.Numbers or Do.NoNumbers or Do.Number }, Q(s, on)?.What);

        void Presses(string s, int n, string how = "") => check($"“{s}” is number {n}{(how == "" ? "" : $", {how}")}", Q(s, on) is { What: Do.Number } q && q.N == n && q.Text == how, Q(s, on));
        Presses("12", 12); Presses("twelve", 12); Presses("click 12", 12); Presses("Click on number 12.", 12); Presses("number seven", 7); Presses("press forty-two", 42); Presses("tap 3", 3);
        Presses("double click 12", 12, "double"); Presses("double-click twelve", 12, "double"); Presses("right click 5", 5, "right"); Presses("right-click number five", 5, "right");
        Presses("112", 112); Presses("one hundred and twelve", 112); Presses("one twelve", 112); Presses("a hundred", 100); Presses("two hundred five", 205); Presses("one two", 12);
        foreach (var s in (string[])["0", "zero", "1000", "click save", "twelve apples"]) check($"no number: “{s}”", Q(s, on) is not { What: Do.Number }, Q(s, on));
        foreach (var s in (string[])["12", "click 12", "twelve"]) check($"without numbers on the screen “{s}” is not one", Q(s) is not { What: Do.Number }, Q(s));
        check("“click 12 and then 13” is two", Quick.Parse("click 12 and then click 13", on) is [{ What: Do.Number, N: 12 }, { What: Do.Number, N: 13 }], Quick.Parse("click 12 and then click 13", on)?.Count);
        check("every number is understood as it is said", Enumerable.Range(1, Numbered.Most).All(n => Numbered.Count(Numbered.Words(n)) == n && Numbered.Count($"{n}") == n), Enumerable.Range(1, Numbered.Most).FirstOrDefault(n => Numbered.Count(Numbered.Words(n)) != n));

        // What gets a number
        (RectD, string, string) B(double x, double y, double w, double h, string role = "button", string name = "") => (new(x, y, w, h), role, name);
        string Order(params (RectD, string, string)[] all) => string.Join(" ", Numbered.Of(all).Select(t => $"{t.Tag.N}={t.I}"));
        check("in reading order, though a line is not quite level", Order(B(200, 13, 40, 20), B(10, 60, 40, 20), B(10, 10, 40, 24)) == "1=2 2=0 3=1", Order(B(200, 13, 40, 20), B(10, 60, 40, 20), B(10, 10, 40, 24)));
        check("a link and the button in it are one thing", Order(B(10, 10, 100, 30, "link", "Send"), B(11, 11, 98, 28, "button", "Send")) == "1=1", Order(B(10, 10, 100, 30, "link", "Send"), B(11, 11, 98, 28, "button", "Send")));
        check("a small button in a row keeps its own", Order(B(0, 0, 400, 40, "row", "Anna"), B(360, 8, 24, 24, "button", "Delete")) .Split(' ').Length == 2, null);
        check("never more than fit", Numbered.Of([.. Enumerable.Range(0, 400).Select(i => B(i % 20 * 50, i / 20 * 30, 40, 20))]).Count == Numbered.Most, null);

        // Where the labels go
        var screen = new RectD(0, 0, 800, 600);
        var crowd = Numbered.Of([.. Enumerable.Range(0, 60).Select(i => B(i % 12 * 34, i / 12 * 30, 30, 26))]).Select(t => t.Tag).ToList();
        var labels = Numbered.Labels(crowd, n => (n < 10 ? 16 : 23, 16), screen);
        check("sixty small buttons: no label covers another", labels.Count == 60 && !Enumerable.Range(0, 60).Any(i => Enumerable.Range(0, i).Any(k => labels[i].Intersect(labels[k]) is not null)), null);
        check("each label touches what it is for", Enumerable.Range(0, 60).All(i => labels[i].Intersect(crowd[i].Rect) is not null), Enumerable.Range(0, 60).FirstOrDefault(i => labels[i].Intersect(crowd[i].Rect) is null));
        Numbered.Tag Named(int n, string name) => new(n, new(0, 0, 40, 20), "button", name);
        check("the example is never the one that deletes", Numbered.Example([Named(1, "Close"), Named(2, "Save"), Named(3, "Delete account")]) == 2, Numbered.Example([Named(1, "Close"), Named(2, "Save"), Named(3, "Delete account")]));
        check("the example is 12 where there are many", Numbered.Example([.. Enumerable.Range(1, 40).Select(n => Named(n, "Row " + n))]) == 12, null);
        check("only risky ones: still an example", Numbered.Example([Named(1, "Delete account")]) == 1, null);
        check("no label leaves the screen", Numbered.Labels([new(1, new(795, 595, 5, 5), "button", ""), new(2, new(-10, -10, 20, 20), "button", "")], _ => (16, 16), screen).All(r => r.X >= 0 && r.Y >= 0 && r.Right <= 800 && r.Bottom <= 600), null);
    }
}
